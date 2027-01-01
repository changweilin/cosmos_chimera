using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Audio;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Audio;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Presentation-only combat feedback for D0: floating MISS/damage/heal text, procedural SFX,
    /// dodge afterimages, cast shape pulses, and active ground field rings.
    /// </summary>
    /// <remarks>
    /// Pre: created on the main thread; <see cref="Dispose"/> called on teardown.
    /// Post: all runtime-created clips, materials and pooled GameObjects are destroyed on <see cref="Dispose"/>.
    /// Side effects: creates an <see cref="AudioSource"/>, procedural <see cref="AudioClip"/>s and pooled VFX primitives.
    /// </remarks>
    internal sealed partial class CombatFeedback : IDisposable
    {
        private struct FloatingText
        {
            public float3 WorldPos;
            public float3 LocalUp;
            public string Text;
            public Color Color;
            public float Age;
            public float Duration;
            public bool Large;
        }

        private sealed class PulseVfx
        {
            public GameObject Go;
            public MeshFilter Filter;
            public Renderer Renderer;
            public Material Material;
            public Vector3 BaseScale;
            public float Age;
            public float Duration;
            public Color Color;
            public bool Expand;
        }

        private sealed class FieldVfx
        {
            public GameObject Go;
            public Material Material;
        }

        private const int MaxFloatingTexts = 48;
        private const int MaxPulsePool = 24;
        private const int PrewarmedPulseSlots = 6;

        private readonly Transform _parent;
        private readonly AudioSource _audio;
        private readonly AudioClip _missClip;
        private readonly AudioClip _hitClip;
        private readonly AudioClip _healClip;
        private readonly AudioClip _overloadClip;
        private readonly AudioClip _castClip;
        private readonly AudioClip _shatterClip;
        private readonly AudioClip _electricClip;
        private readonly AudioClip _steamClip;
        private readonly Shader _vfxShader;
        private readonly Mesh _sphereMesh;
        private readonly Mesh _cylinderMesh;
        private readonly Mesh _cubeMesh;
        private readonly Mesh _capsuleMesh;
        private readonly MoveVfxPlayer _moveVfx;
        private readonly SfxTable _sfxTable;
        private readonly AudioMixerPipeline _audioPipeline;

        private readonly List<FloatingText> _texts = new List<FloatingText>(MaxFloatingTexts);
        private readonly List<PulseVfx> _pulses = new List<PulseVfx>(MaxPulsePool);
        private readonly List<FieldVfx> _fieldRings = new List<FieldVfx>(8);

        private GUIStyle _textStyle;
        private GUIStyle _largeStyle;
        private bool _disposed;

        /// <summary>Number of currently playing FBX move VFX instances.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        internal int ActiveMoveVfxCount => _moveVfx?.ActiveCount ?? 0;

        /// <summary>Accessibility toggle for white impact flash on Medium+ hits (combat-feel.md).</summary>
        /// <remarks>Pre: none. Post: defaults to true. Side effects: none.</remarks>
        public bool HitFlashEnabled { get; set; } = true;

        private float _sfxVolumeScale = 1f;

        /// <summary>User SFX bus volume multiplier in [0, 1] (P7-10).</summary>
        /// <remarks>Pre: none. Post: clamped to [0, 1]. Side effects: none.</remarks>
        public float SfxVolumeScale
        {
            get => _sfxVolumeScale;
            set => _sfxVolumeScale = Mathf.Clamp01(value);
        }

        /// <summary>Initializes audio clips, audio source, VFX shader lookup, and optional FBX move VFX player.</summary>
        /// <remarks>
        /// Pre: host != null on the main thread.
        /// Post: ready to emit feedback and draw floating texts.
        /// Side effects: adds an AudioSource component to <paramref name="host"/> and allocates AudioClips and optional VFX pool.
        /// </remarks>
        public CombatFeedback(
            GameObject host,
            MoveVfxTable moveVfx = null,
            SfxTable sfxTable = null,
            AudioMixerPipeline audioPipeline = null,
            OnDemandAssetLoader streamingLoader = null)
        {
            Contract.Requires(host != null, "host GameObject required");
            _parent = host.transform;
            _sfxTable = sfxTable;
            _audioPipeline = audioPipeline;
            _audio = host.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;
            _audio.volume = 0.45f;
            AudioMixerGroup sfxGroup = _audioPipeline != null ? _audioPipeline.GetMixerGroup(AudioBus.Sfx) : null;
            if (sfxGroup != null)
            {
                _audio.outputAudioMixerGroup = sfxGroup;
            }

            _missClip = BuildNoiseWhooshClip("SfxMiss", 0.16f, 950f, 380f);
            _hitClip = BuildToneClip("SfxHit", 0.12f, 160f, 65f, 0.55f);
            _healClip = BuildChimeClip("SfxHeal", 0.24f, 523.25f, 659.25f);
            _overloadClip = BuildChimeClip("SfxOverload", 0.36f, 392.0f, 587.33f);
            _castClip = BuildToneClip("SfxCast", 0.10f, 340f, 220f, 0.25f);
            _shatterClip = BuildNoiseWhooshClip("SfxShatter", 0.22f, 1800f, 420f);
            _electricClip = BuildChimeClip("SfxElectric", 0.22f, 920f, 1380f);
            _steamClip = BuildNoiseWhooshClip("SfxSteam", 0.28f, 1200f, 650f);

            _vfxShader = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Standard");
            // Cache Unity's built-in primitive meshes once so SpawnPulse never calls GameObject.CreatePrimitive
            // (nor allocates/destroys Colliders) during combat. Built-in meshes are engine-owned and must not be destroyed.
            _sphereMesh = ExtractPrimitiveMesh(PrimitiveType.Sphere);
            _cylinderMesh = ExtractPrimitiveMesh(PrimitiveType.Cylinder);
            _cubeMesh = ExtractPrimitiveMesh(PrimitiveType.Cube);
            _capsuleMesh = ExtractPrimitiveMesh(PrimitiveType.Capsule);
            for (int i = 0; i < PrewarmedPulseSlots; i++)
            {
                PulseVfx slot = CreatePulseSlot(PrimitiveType.Sphere, Color.clear);
                slot.Go.SetActive(false);
                _pulses.Add(slot);
            }
            _moveVfx = (moveVfx != null || streamingLoader != null)
                ? new MoveVfxPlayer(_parent, moveVfx, streamingLoader)
                : null;
        }

        private static Mesh ExtractPrimitiveMesh(PrimitiveType shape)
        {
            GameObject temp = GameObject.CreatePrimitive(shape);
            Mesh mesh = temp.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) UnityEngine.Object.Destroy(temp);
            else UnityEngine.Object.DestroyImmediate(temp);
            return mesh;
        }

        private Mesh PrimitiveMesh(PrimitiveType shape) => shape switch
        {
            PrimitiveType.Cylinder => _cylinderMesh,
            PrimitiveType.Cube => _cubeMesh,
            PrimitiveType.Capsule => _capsuleMesh,
            _ => _sphereMesh,
        };

        private PulseVfx CreatePulseSlot(PrimitiveType shape, Color color)
        {
            var go = new GameObject("CombatPulseVfx");
            go.transform.SetParent(_parent, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = PrimitiveMesh(shape);
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Material mat = CreateTranslucentMaterial(color);
            mr.sharedMaterial = mat;
            return new PulseVfx { Go = go, Filter = mf, Renderer = mr, Material = mat };
        }

        /// <summary>Records a MISS popup, dodge afterimage and miss SFX.</summary>
        /// <remarks>Pre: not disposed. Post: floating text and VFX queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowMiss(float3 worldPos, float3 forward, float3 localUp, float radiusM)
        {
            if (_disposed)
            {
                return;
            }

            AddText(worldPos + localUp * (radiusM + 0.6f), localUp, "MISS", new Color(0.55f, 0.92f, 1f, 1f), 0.95f, true);
            SpawnPulse(PrimitiveType.Capsule, worldPos + localUp * (radiusM * 0.5f), forward, localUp,
                new Vector3(radiusM * 1.1f, radiusM * 0.8f, radiusM * 1.1f),
                new Color(0.5f, 0.95f, 1f, 0.55f), 0.32f, expand: true);
            PlaySfx("sfx_hit_miss", worldPos, 0.55f, _missClip);
        }

        /// <summary>Records a glancing Graze popup, subtle pulse and miss SFX with no hitstop (GD-02).</summary>
        /// <remarks>Pre: not disposed; amount >= 0. Post: floating text and VFX queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowGraze(float3 worldPos, float3 forward, float3 localUp, float radiusM, int amount)
        {
            if (_disposed)
            {
                return;
            }

            string label = amount > 0 ? $"擦傷 -{amount}" : "擦傷";
            AddText(worldPos + localUp * (radiusM + 0.55f), localUp, label, new Color(0.72f, 0.86f, 0.92f, 1f), 0.82f, false);
            SpawnPulse(PrimitiveType.Sphere, worldPos + localUp * (radiusM * 0.5f), forward, localUp,
                new Vector3(radiusM * 0.9f, radiusM * 0.7f, radiusM * 0.9f),
                new Color(0.65f, 0.85f, 0.92f, 0.35f), 0.22f, expand: true);
            PlaySfx("sfx_hit_miss", worldPos, 0.42f, _missClip);
        }

        /// <summary>Records a readable AI counter-stance telegraph ring, popup and SFX (GD-02).</summary>
        /// <remarks>Pre: not disposed. Post: floating text and telegraph ring queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowCounterStance(float3 worldPos, float3 forward, float3 localUp, float radiusM)
        {
            if (_disposed)
            {
                return;
            }

            AddText(worldPos + localUp * (radiusM + 0.95f), localUp, "架招!", new Color(1f, 0.78f, 0.2f, 1f), 1.05f, true);
            SpawnPulse(PrimitiveType.Cylinder, worldPos + localUp * 0.12f, forward, localUp,
                new Vector3(radiusM * 2.4f, 0.08f, radiusM * 2.4f),
                new Color(1f, 0.72f, 0.15f, 0.65f), 0.45f, expand: true);
            PlaySfx("sfx_hit_light", worldPos, 0.6f, _missClip);
        }

        /// <summary>Records a damage popup, hit flash and impact SFX scaled by <paramref name="tier"/> (combat-feel.md#命中回饋分級).</summary>
        /// <remarks>
        /// Pre: not disposed; amount >= 0; tier is Light..Knockout.
        /// Post: feedback queued; Heavy/Knockout use large text, weakness hits use the weakness colour.
        /// Side effects: plays SFX and spawns pooled VFX.
        /// </remarks>
        public void ShowHit(float3 worldPos, float3 forward, float3 localUp, float radiusM, int amount, Color elementColor,
            HitTier tier, bool weakness, bool critical = false, Element? element = null)
        {
            if (_disposed)
            {
                return;
            }

            float3 textPos = worldPos + localUp * (radiusM + 0.5f);
            bool big = critical || tier >= HitTier.Heavy;
            if (amount > 0)
            {
                Color col = critical
                    ? new Color(1f, 0.92f, 0.25f, 1f)
                    : (weakness ? new Color(1f, 0.82f, 0.18f, 1f) : new Color(1f, 0.42f, 0.28f, 1f));
                string label = critical ? $"CRIT -{amount}!" : (big ? $"-{amount}!" : $"-{amount}");
                float fontScale = critical ? 1.25f : (big ? 1.05f : 0.85f);
                AddText(textPos, localUp, label, col, fontScale, big);
            }

            float scale = tier switch
            {
                HitTier.Knockout => 2.1f,
                HitTier.Heavy => 1.7f,
                HitTier.Medium => 1.3f,
                _ => 1f,
            };
            if (critical) scale *= 1.25f;
            SpawnPulse(PrimitiveType.Sphere, worldPos + localUp * (radiusM * 0.5f), forward, localUp,
                Vector3.one * math.max(0.6f, radiusM * 1.4f) * scale,
                new Color(elementColor.r, elementColor.g, elementColor.b, 0.55f), 0.22f, expand: true);
            if (critical)
            {
                // Gold starburst ring marks a landed critical hit distinctly from elemental weakness (D0-S1).
                SpawnPulse(PrimitiveType.Cylinder, worldPos + localUp * (radiusM * 0.55f), forward, localUp,
                    new Vector3(math.max(0.9f, radiusM * 1.8f) * scale, 0.08f, math.max(0.9f, radiusM * 1.8f) * scale),
                    new Color(1f, 0.90f, 0.22f, 0.72f), 0.26f, expand: true);
            }
            if (HitFlashEnabled && tier >= HitTier.Medium)
            {
                // White core flash: the "閃白" beat, read as impact rather than as the element tint.
                SpawnPulse(PrimitiveType.Sphere, worldPos + localUp * (radiusM * 0.5f), forward, localUp,
                    Vector3.one * math.max(0.4f, radiusM * 0.9f) * scale, new Color(1f, 1f, 1f, 0.8f),
                    tier >= HitTier.Heavy ? 0.1f : 0.08f, expand: false);
            }

            string hitSfxId = tier == HitTier.Knockout ? "sfx_hit_ko"
                : critical ? "sfx_hit_crit"
                : tier == HitTier.Heavy ? "sfx_hit_heavy"
                : tier == HitTier.Medium ? "sfx_hit_medium"
                : "sfx_hit_light";
            float hitVol = big ? 0.85f : tier == HitTier.Medium ? 0.65f : 0.5f;
            PlaySfx(hitSfxId, worldPos, hitVol, _hitClip);
            if (element.HasValue)
            {
                PlayElementSfx(element.Value, "impact", worldPos, hitVol * 0.9f, null);
            }
        }

        /// <summary>Boss crossed an HP phase line: shockwave ring and roar-like SFX (presentation only, combat-feel.md#BOSS-戰加強).</summary>
        /// <remarks>Pre: not disposed. Post: VFX queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowBossPhase(float3 worldPos, float3 forward, float3 localUp, float radiusM, Color elementColor)
        {
            if (_disposed)
            {
                return;
            }

            SpawnPulse(PrimitiveType.Cylinder, worldPos + localUp * 0.1f, forward, localUp,
                new Vector3(radiusM * 9f, 0.06f, radiusM * 9f), new Color(elementColor.r, elementColor.g, elementColor.b, 0.6f),
                0.6f, expand: true);
            SpawnPulse(PrimitiveType.Sphere, worldPos + localUp * (radiusM * 0.6f), forward, localUp,
                Vector3.one * radiusM * 3.2f, new Color(1f, 1f, 1f, 0.5f), 0.3f, expand: true);
            PlaySfx("sfx_boss_roar_phase66", worldPos, 0.85f, _overloadClip, SphericalAudioConfig.WideHazard);
        }

        /// <summary>Records a heal/support popup and chime SFX.</summary>
        /// <remarks>Pre: not disposed. Post: feedback queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowSupport(float3 worldPos, float3 forward, float3 localUp, float radiusM, int healedAmount)
        {
            if (_disposed)
            {
                return;
            }

            string text = healedAmount > 0 ? $"+{healedAmount}" : "BUFF";
            Color col = healedAmount > 0 ? new Color(0.35f, 0.96f, 0.52f, 1f) : new Color(0.95f, 0.9f, 0.45f, 1f);
            AddText(worldPos + localUp * (radiusM + 0.5f), localUp, text, col, 0.85f, false);
            SpawnPulse(PrimitiveType.Cylinder, worldPos + localUp * 0.1f, forward, localUp,
                new Vector3(radiusM * 2.2f, 0.08f, radiusM * 2.2f),
                new Color(col.r, col.g, col.b, 0.45f), 0.30f, expand: true);
            Play(_healClip, 0.45f);
        }

        /// <summary>Plays a move's authored FBX VFX when registered (else falls back to a cast shape pulse) and subtle cast SFX.</summary>
        /// <remarks>Pre: not disposed; move != null. Post: cast VFX queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowCast(float3 casterPos, float3 forward, float3 localUp, MoveDef move, Color elementColor,
            CreatureSizeClass? casterSize = null, bool isPlusMove = false)
        {
            if (_disposed || move == null)
            {
                return;
            }

            bool playedFbx = _moveVfx != null &&
                _moveVfx.TryPlay(move.Id, casterPos, forward, localUp, casterSize, isPlusMove);
            if (!playedFbx)
            {
                float rangeM = math.clamp(move.BaseRangeMm * 0.001f, 1.2f, 18f);
                Vector3 scale;
                float3 center;
                if (move.Shape == MoveShape.Line || move.Shape == MoveShape.Front)
                {
                    float len = math.min(rangeM, 10f);
                    scale = new Vector3(1.1f, 0.15f, len);
                    center = casterPos + forward * (len * 0.5f) + localUp * 0.35f;
                }
                else if (move.Shape == MoveShape.Burst || move.Shape == MoveShape.Field)
                {
                    float d = math.min(rangeM * 2f, 12f);
                    scale = new Vector3(d, 0.12f, d);
                    center = casterPos + localUp * 0.15f;
                }
                else
                {
                    float d = math.min(rangeM * 0.9f, 7f);
                    scale = new Vector3(d, 0.15f, d);
                    center = casterPos + forward * (d * 0.35f) + localUp * 0.3f;
                }

                SpawnPulse(PrimitiveType.Cube, center, forward, localUp, scale,
                    new Color(elementColor.r, elementColor.g, elementColor.b, 0.42f), 0.24f, expand: false);
            }

            PlayElementSfx(move.Element, "windup", casterPos, 0.55f, _castClip);
        }

        /// <summary>Records an overload activation banner, aura burst and power-up SFX.</summary>
        /// <remarks>Pre: not disposed. Post: overload feedback queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowOverload(float3 worldPos, float3 forward, float3 localUp, float radiusM, string label)
        {
            if (_disposed)
            {
                return;
            }

            AddText(worldPos + localUp * (radiusM + 1.0f), localUp, label, new Color(1f, 0.85f, 0.2f, 1f), 1.15f, true);
            SpawnPulse(PrimitiveType.Sphere, worldPos + localUp * (radiusM * 0.6f), forward, localUp,
                Vector3.one * math.max(1.5f, radiusM * 2.8f),
                new Color(1f, 0.82f, 0.18f, 0.6f), 0.45f, expand: true);
            Play(_overloadClip, 0.6f);
        }

        /// <summary>Records a normal or perfect block shield pulse, floating label and SFX (P2-14/P2-17).</summary>
        /// <remarks>Pre: not disposed. Post: block feedback queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowBlock(float3 worldPos, float3 forward, float3 localUp, float radiusM, bool perfect)
        {
            if (_disposed)
            {
                return;
            }

            Color col = perfect ? new Color(1f, 0.86f, 0.22f, 1f) : new Color(0.42f, 0.78f, 1f, 1f);
            AddText(worldPos + localUp * (radiusM + 0.7f), localUp, perfect ? "PARRY!" : "BLOCK", col,
                perfect ? 0.95f : 0.75f, perfect);
            SpawnPulse(PrimitiveType.Sphere, worldPos + localUp * (radiusM * 0.5f), forward, localUp,
                Vector3.one * math.max(0.8f, radiusM * (perfect ? 2.2f : 1.6f)),
                new Color(col.r, col.g, col.b, perfect ? 0.65f : 0.45f), perfect ? 0.28f : 0.18f, expand: perfect);
            PlaySfx(perfect ? "sfx_guard_perfect" : "sfx_guard_block", worldPos, perfect ? 0.65f : 0.45f, perfect ? _healClip : _castClip);
        }

        /// <summary>Records a guard-break shockwave and label when the stance gauge fills (combat.md#格擋).</summary>
        /// <remarks>Pre: not disposed. Post: guard-break feedback queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowGuardBreak(float3 worldPos, float3 forward, float3 localUp, float radiusM)
        {
            if (_disposed)
            {
                return;
            }

            AddText(worldPos + localUp * (radiusM + 0.8f), localUp, "BREAK!", new Color(1f, 0.3f, 0.25f, 1f), 1.0f, true);
            SpawnPulse(PrimitiveType.Cylinder, worldPos + localUp * 0.15f, forward, localUp,
                new Vector3(radiusM * 3.2f, 0.1f, radiusM * 3.2f), new Color(1f, 0.3f, 0.25f, 0.6f), 0.35f, expand: true);
            PlaySfx("sfx_guard_break", worldPos, 0.8f, _hitClip);
        }

        /// <summary>Records a perfect-dodge afterimage and label (combat.md#完美閃避).</summary>
        /// <remarks>Pre: not disposed. Post: dodge feedback queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowPerfectDodge(float3 worldPos, float3 forward, float3 localUp, float radiusM)
        {
            if (_disposed)
            {
                return;
            }

            AddText(worldPos + localUp * (radiusM + 0.7f), localUp, "DODGE!", new Color(0.45f, 1f, 0.88f, 1f), 0.95f, true);
            SpawnPulse(PrimitiveType.Capsule, worldPos + localUp * (radiusM * 0.5f), forward, localUp,
                new Vector3(radiusM * 1.4f, radiusM * 0.9f, radiusM * 1.4f), new Color(0.45f, 1f, 0.88f, 0.65f), 0.34f, expand: true);
            PlaySfx("sfx_dodge_roll", worldPos, 0.7f, _missClip);
        }

        /// <summary>Records a stagger burst and label when a unit's stagger gauge fills (combat.md#失衡與擊退).</summary>
        /// <remarks>Pre: not disposed. Post: stagger feedback queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowStagger(float3 worldPos, float3 forward, float3 localUp, float radiusM)
        {
            if (_disposed)
            {
                return;
            }

            AddText(worldPos + localUp * (radiusM + 0.8f), localUp, "STAGGER!", new Color(1f, 0.68f, 0.2f, 1f), 0.95f, true);
            SpawnPulse(PrimitiveType.Cylinder, worldPos + localUp * 0.15f, forward, localUp,
                new Vector3(radiusM * 2.8f, 0.08f, radiusM * 2.8f), new Color(1f, 0.68f, 0.2f, 0.55f), 0.3f, expand: true);
        }

        /// <summary>Records a PLA stealth backstrike label, impact ring, and heavy impact SFX.</summary>
        /// <remarks>Pre: not disposed. Post: backstrike feedback queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowBackstrike(float3 worldPos, float3 forward, float3 localUp, float radiusM)
        {
            if (_disposed)
            {
                return;
            }

            AddText(worldPos + localUp * (radiusM + 1.0f), localUp, "偷襲會心!", new Color(1f, 0.78f, 0.2f, 1f), 1.15f, true);
            SpawnPulse(PrimitiveType.Cylinder, worldPos + localUp * 0.15f, forward, localUp,
                new Vector3(radiusM * 3.4f, 0.1f, radiusM * 3.4f), new Color(1f, 0.62f, 0.18f, 0.65f), 0.36f, expand: true);
            PlaySfx("sfx_backstab_ambush", worldPos, 0.9f, _hitClip);
        }

        /// <summary>Records a Z-A Plus Move empowerment flare and power chime SFX.</summary>
        /// <remarks>Pre: not disposed. Post: Plus Move VFX queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowPlusMove(float3 casterPos, float3 forward, float3 localUp, float radiusM)
        {
            if (_disposed)
            {
                return;
            }

            AddText(casterPos + localUp * (radiusM + 0.9f), localUp, "PLUS+", new Color(0.84f, 0.62f, 1f, 1f), 0.9f, true);
            SpawnPulse(PrimitiveType.Sphere, casterPos + localUp * (radiusM * 0.6f), forward, localUp,
                Vector3.one * math.max(1.2f, radiusM * 2.4f), new Color(0.76f, 0.48f, 1f, 0.55f), 0.35f, expand: true);
            PlaySfx("sfx_plus_move_cast", casterPos, 0.65f, _overloadClip);
        }

        /// <summary>Records a PLA 3-stage alert state cue (? or !) above a wild creature or trainer.</summary>
        /// <remarks>Pre: not disposed. Post: alert cue queued. Side effects: plays subtle alert cue SFX.</remarks>
        public void ShowAlertCue(float3 worldPos, float3 localUp, float radiusM, AlertState state)
        {
            if (_disposed || state == AlertState.Unaware)
            {
                return;
            }

            bool alerted = state == AlertState.Alerted;
            Color col = alerted ? new Color(1f, 0.32f, 0.28f, 1f) : new Color(1f, 0.82f, 0.28f, 1f);
            AddText(worldPos + localUp * (radiusM + 0.9f), localUp, alerted ? "!" : "?", col, alerted ? 0.95f : 0.7f, alerted);
            PlaySfx(alerted ? "sfx_alert_detected" : "sfx_alert_suspicious", worldPos, alerted ? 0.5f : 0.3f, _castClip);
        }

        /// <summary>Records an elemental conduction spark and chain damage popup.</summary>
        /// <remarks>Pre: not disposed. Post: conduction feedback queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowConduction(float3 worldPos, float3 forward, float3 localUp, float radiusM, int damage)
        {
            if (_disposed)
            {
                return;
            }

            string text = damage > 0 ? $"-{damage} ⚡" : "⚡";
            Color col = new Color(0.95f, 0.92f, 0.32f, 1f);
            AddText(worldPos + localUp * (radiusM + 0.65f), localUp, text, col, 0.85f, damage > 0);
            SpawnPulse(PrimitiveType.Sphere, worldPos + localUp * (radiusM * 0.5f), forward, localUp,
                Vector3.one * math.max(0.9f, radiusM * 1.9f), new Color(col.r, col.g, col.b, 0.55f), 0.24f, expand: true);
            PlaySfx("sfx_react_conduct", worldPos, 0.6f, _electricClip);
        }

        /// <summary>Records an elemental status ailment trigger popup, pulse ring, and SFX.</summary>
        /// <remarks>Pre: not disposed. Post: floating text and pulse queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowAilmentTriggered(float3 worldPos, float3 localUp, float radiusM, Ailment ailment, bool isFrozen)
        {
            if (_disposed)
            {
                return;
            }

            string label = AilmentLabel(ailment, isFrozen);
            Color col = AilmentColor(ailment, isFrozen);
            float3 fwd = PlanetFrame.FromUp(math.lengthsq(localUp) > 1e-6f ? math.normalize(localUp) : new float3(0f, 1f, 0f)).North;
            AddText(worldPos + localUp * (radiusM + 0.8f), localUp, label, col, 0.95f, isFrozen);
            SpawnPulse(PrimitiveType.Cylinder, worldPos + localUp * 0.12f, fwd, localUp,
                new Vector3(math.max(1.2f, radiusM * 2.4f), 0.05f, math.max(1.2f, radiusM * 2.4f)),
                new Color(col.r, col.g, col.b, 0.55f), 0.32f, expand: true);
            string statusId = AilmentSfxId(ailment, isFrozen);
            PlaySfx(statusId, worldPos, 0.55f, isFrozen ? _shatterClip : ailment == Ailment.Shock ? _electricClip : _overloadClip);
        }

        /// <summary>Records a cross-element ailment reaction burst label, dual pulse rings, and synthesized SFX.</summary>
        /// <remarks>Pre: not disposed. Post: bold popup and dual pulse queued. Side effects: plays SFX and spawns pooled VFX.</remarks>
        public void ShowAilmentReaction(float3 worldPos, float3 forward, float3 localUp, float radiusM,
            AilmentReactionKind reaction, int amount)
        {
            if (_disposed || reaction == AilmentReactionKind.None)
            {
                return;
            }

            string name = ReactionLabel(reaction);
            string text = amount > 0 ? $"{name}! -{amount}" : $"{name}!";
            Color col = ReactionColor(reaction);
            AddText(worldPos + localUp * (radiusM + 1.05f), localUp, text, col, 1.15f, large: true);
            float ringScale = math.max(1.6f, radiusM * 2.8f);
            SpawnPulse(PrimitiveType.Cylinder, worldPos + localUp * 0.14f, forward, localUp,
                new Vector3(ringScale, 0.06f, ringScale), new Color(col.r, col.g, col.b, 0.65f), 0.38f, expand: true);
            SpawnPulse(PrimitiveType.Sphere, worldPos + localUp * (radiusM * 0.55f), forward, localUp,
                Vector3.one * math.max(1.1f, radiusM * 2.1f), new Color(col.r, col.g, col.b, 0.42f), 0.28f, expand: true);
            AudioClip clip = reaction == AilmentReactionKind.Shatter || reaction == AilmentReactionKind.HeavySlam
                ? _shatterClip
                : reaction == AilmentReactionKind.HighVoltageConduction ? _electricClip
                : reaction == AilmentReactionKind.MeltBurst || reaction == AilmentReactionKind.SteamExtinguish ? _steamClip
                : _overloadClip;
            PlaySfx(ReactionSfxId(reaction), worldPos, 0.65f, clip);
        }

        /// <summary>Advances floating text and pulse VFX timers, and updates active ground field rings.</summary>
        /// <remarks>
        /// Pre: not disposed; dt >= 0; activeFields non-null.
        /// Post: expired entries deactivated/removed; ground rings match <paramref name="activeFields"/>.
        /// Side effects: updates pooled GameObject transforms and material alpha.
        /// </remarks>
        public void Update(float dt, IReadOnlyList<ActiveFieldSnapshot> activeFields, PlanetConfig planet)
        {
            if (_disposed)
            {
                return;
            }

            for (int i = _texts.Count - 1; i >= 0; i--)
            {
                FloatingText t = _texts[i];
                t.Age += dt;
                if (t.Age >= t.Duration)
                {
                    _texts.RemoveAt(i);
                }
                else
                {
                    t.WorldPos += t.LocalUp * (1.25f * dt);
                    _texts[i] = t;
                }
            }

            for (int i = 0; i < _pulses.Count; i++)
            {
                PulseVfx p = _pulses[i];
                if (!p.Go.activeSelf)
                {
                    continue;
                }

                p.Age += dt;
                if (p.Age >= p.Duration)
                {
                    p.Go.SetActive(false);
                    continue;
                }

                float k = p.Age / p.Duration;
                float s = p.Expand ? Mathf.Lerp(0.65f, 1.45f, k) : Mathf.Lerp(1f, 0.85f, k);
                p.Go.transform.localScale = p.BaseScale * s;
                Color c = p.Color;
                c.a = p.Color.a * (1f - k);
                SetMaterialColor(p.Material, c);
            }

            _moveVfx?.Update(dt);
            UpdateShards(dt);
            SyncFields(activeFields, planet);
        }

        internal readonly struct FloatingTextSnapshot
        {
            internal readonly float3 WorldPos;
            internal readonly string Text;
            internal readonly Color Color;
            internal readonly float Alpha;
            internal readonly bool Large;

            internal FloatingTextSnapshot(float3 worldPos, string text, Color color, float alpha, bool large)
            {
                WorldPos = worldPos;
                Text = text;
                Color = color;
                Alpha = alpha;
                Large = large;
            }
        }

        internal int CopyFloatingTexts(List<FloatingTextSnapshot> target)
        {
            target.Clear();
            if (_disposed || _texts.Count == 0)
            {
                return 0;
            }

            for (int i = 0; i < _texts.Count; i++)
            {
                FloatingText t = _texts[i];
                float alpha = 1f - Mathf.Clamp01(t.Age / t.Duration);
                target.Add(new FloatingTextSnapshot(t.WorldPos, t.Text, t.Color, alpha, t.Large));
            }

            return target.Count;
        }

        /// <summary>Draws floating combat text projected onto the active camera.</summary>
        /// <remarks>Pre: called from OnGUI; cam may be null. Post: none. Side effects: draws GUI labels.</remarks>
        public void DrawFloatingTexts(Camera cam)
        {
            if (_disposed || cam == null || _texts.Count == 0)
            {
                return;
            }

            EnsureStyles();
            for (int i = 0; i < _texts.Count; i++)
            {
                FloatingText t = _texts[i];
                Vector3 screen = cam.WorldToScreenPoint((Vector3)t.WorldPos);
                if (screen.z <= 0f)
                {
                    continue;
                }

                float alpha = 1f - Mathf.Clamp01(t.Age / t.Duration);
                GUIStyle style = t.Large ? _largeStyle : _textStyle;
                float w = t.Large ? 160f : 110f;
                float h = t.Large ? 30f : 24f;
                var rect = new Rect(screen.x - w * 0.5f, Screen.height - screen.y - h * 0.5f, w, h);

                Color prev = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, alpha * 0.75f);
                GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), t.Text, style);
                GUI.color = new Color(t.Color.r, t.Color.g, t.Color.b, t.Color.a * alpha);
                GUI.Label(rect, t.Text, style);
                GUI.color = prev;
            }
        }

        /// <summary>Destroys all pooled GameObjects, materials and generated AudioClips.</summary>
        /// <remarks>Pre: main thread. Post: disposed; subsequent calls are no-ops. Side effects: Unity Object.Destroy calls.</remarks>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            for (int i = 0; i < _pulses.Count; i++)
            {
                if (_pulses[i].Go != null)
                {
                    UnityEngine.Object.Destroy(_pulses[i].Go);
                }

                if (_pulses[i].Material != null)
                {
                    UnityEngine.Object.Destroy(_pulses[i].Material);
                }
            }

            _pulses.Clear();
            for (int i = 0; i < _fieldRings.Count; i++)
            {
                if (_fieldRings[i].Go != null)
                {
                    UnityEngine.Object.Destroy(_fieldRings[i].Go);
                }

                if (_fieldRings[i].Material != null)
                {
                    UnityEngine.Object.Destroy(_fieldRings[i].Material);
                }
            }

            _fieldRings.Clear();
            DisposeWindupTelegraphs();
            _texts.Clear();
            _moveVfx?.Dispose();
            DisposeShards();

            DestroyClip(_missClip);
            DestroyClip(_hitClip);
            DestroyClip(_healClip);
            DestroyClip(_overloadClip);
            DestroyClip(_castClip);
            DestroyClip(_shatterClip);
            DestroyClip(_electricClip);
            DestroyClip(_steamClip);
        }

        private static string AilmentLabel(Ailment ailment, bool isFrozen)
        {
            if (isFrozen) return "凍結!";
            switch (ailment)
            {
                case Ailment.Burn: return "燃燒!";
                case Ailment.Frostbite: return "寒霜!";
                case Ailment.Shock: return "感電!";
                case Ailment.Soaked: return "潮濕!";
                case Ailment.Toxin: return "中毒!";
                case Ailment.Sunder: return "破甲!";
                case Ailment.Weighted: return "沉重!";
                case Ailment.Turbulent: return "亂流!";
                case Ailment.Dazzle: return "炫目!";
                case Ailment.Eclipse: return "蝕暗!";
                default: return ailment.ToString();
            }
        }

        private static Color AilmentColor(Ailment ailment, bool isFrozen)
        {
            if (isFrozen) return new Color(0.68f, 0.96f, 1f, 1f);
            switch (ailment)
            {
                case Ailment.Burn: return new Color(1f, 0.45f, 0.16f, 1f);
                case Ailment.Frostbite: return new Color(0.55f, 0.88f, 1f, 1f);
                case Ailment.Shock: return new Color(0.98f, 0.92f, 0.28f, 1f);
                case Ailment.Soaked: return new Color(0.26f, 0.72f, 1f, 1f);
                case Ailment.Toxin: return new Color(0.45f, 0.88f, 0.34f, 1f);
                case Ailment.Sunder: return new Color(0.84f, 0.86f, 0.92f, 1f);
                case Ailment.Weighted: return new Color(0.76f, 0.56f, 0.32f, 1f);
                case Ailment.Turbulent: return new Color(0.66f, 0.96f, 0.82f, 1f);
                case Ailment.Dazzle: return new Color(1f, 0.95f, 0.58f, 1f);
                case Ailment.Eclipse: return new Color(0.62f, 0.38f, 0.94f, 1f);
                default: return Color.white;
            }
        }

        private static string ReactionLabel(AilmentReactionKind reaction)
        {
            switch (reaction)
            {
                case AilmentReactionKind.SteamExtinguish: return "水火蒸發";
                case AilmentReactionKind.ToxicIgnition: return "毒爆";
                case AilmentReactionKind.HighVoltageConduction: return "高壓感電";
                case AilmentReactionKind.FlashFreeze: return "瞬凍";
                case AilmentReactionKind.Shatter: return "碎冰";
                case AilmentReactionKind.MeltBurst: return "融解爆發";
                case AilmentReactionKind.HeavySlam: return "風土重擊";
                case AilmentReactionKind.AirflowSpread: return "風助火勢";
                case AilmentReactionKind.LightShadowClash: return "光暗湮滅";
                default: return reaction.ToString();
            }
        }

        private static Color ReactionColor(AilmentReactionKind reaction)
        {
            switch (reaction)
            {
                case AilmentReactionKind.SteamExtinguish: return new Color(0.86f, 0.94f, 1f, 1f);
                case AilmentReactionKind.ToxicIgnition: return new Color(0.78f, 0.42f, 0.96f, 1f);
                case AilmentReactionKind.HighVoltageConduction: return new Color(0.98f, 0.92f, 0.25f, 1f);
                case AilmentReactionKind.FlashFreeze: return new Color(0.55f, 0.92f, 1f, 1f);
                case AilmentReactionKind.Shatter: return new Color(0.72f, 0.96f, 1f, 1f);
                case AilmentReactionKind.MeltBurst: return new Color(1f, 0.74f, 0.42f, 1f);
                case AilmentReactionKind.HeavySlam: return new Color(0.88f, 0.64f, 0.34f, 1f);
                case AilmentReactionKind.AirflowSpread: return new Color(1f, 0.56f, 0.2f, 1f);
                case AilmentReactionKind.LightShadowClash: return new Color(1f, 0.96f, 0.72f, 1f);
                default: return Color.white;
            }
        }

        private void AddText(float3 worldPos, float3 localUp, string text, Color color, float duration, bool large)
        {
            if (_texts.Count >= MaxFloatingTexts)
            {
                _texts.RemoveAt(0);
            }

            _texts.Add(new FloatingText
            {
                WorldPos = worldPos,
                LocalUp = localUp,
                Text = text,
                Color = color,
                Age = 0f,
                Duration = duration,
                Large = large,
            });
        }

        private void SpawnPulse(PrimitiveType shape, float3 worldPos, float3 forward, float3 localUp, Vector3 scale,
            Color color, float duration, bool expand)
        {
            PulseVfx slot = null;
            for (int i = 0; i < _pulses.Count; i++)
            {
                if (!_pulses[i].Go.activeSelf)
                {
                    slot = _pulses[i];
                    break;
                }
            }

            if (slot == null)
            {
                if (_pulses.Count >= MaxPulsePool)
                {
                    slot = _pulses[0];
                }
                else
                {
                    slot = CreatePulseSlot(shape, color);
                    _pulses.Add(slot);
                }
            }

            slot.Filter.sharedMesh = PrimitiveMesh(shape);
            Vector3 fwd = math.lengthsq(forward) > 1e-6f ? (Vector3)math.normalize(forward) : Vector3.forward;
            Vector3 up = math.lengthsq(localUp) > 1e-6f ? (Vector3)math.normalize(localUp) : Vector3.up;
            slot.Go.transform.SetPositionAndRotation((Vector3)worldPos, Quaternion.LookRotation(fwd, up));
            slot.BaseScale = scale;
            slot.Go.transform.localScale = scale;
            slot.Age = 0f;
            slot.Duration = duration;
            slot.Color = color;
            slot.Expand = expand;
            SetMaterialColor(slot.Material, color);
            slot.Go.SetActive(true);
        }

        private void SyncFields(IReadOnlyList<ActiveFieldSnapshot> activeFields, PlanetConfig planet)
        {
            if (activeFields == null)
            {
                return;
            }

            while (_fieldRings.Count < activeFields.Count)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = "CombatFieldRing";
                go.transform.SetParent(_parent, false);
                Collider col = go.GetComponent<Collider>();
                if (col != null)
                {
                    UnityEngine.Object.Destroy(col);
                }

                Material mat = CreateTranslucentMaterial(new Color(1f, 0.5f, 0.2f, 0.28f));
                go.GetComponent<Renderer>().sharedMaterial = mat;
                _fieldRings.Add(new FieldVfx { Go = go, Material = mat });
            }

            for (int i = 0; i < _fieldRings.Count; i++)
            {
                FieldVfx ring = _fieldRings[i];
                if (i >= activeFields.Count)
                {
                    if (ring.Go.activeSelf)
                    {
                        ring.Go.SetActive(false);
                    }

                    continue;
                }

                ActiveFieldSnapshot f = activeFields[i];
                float3 up = planet.ToDirection(f.Anchor);
                float3 fwd = PlanetFrame.FromUp(up).North;
                Color c = PlaceholderCreatureViewFactory.ColorOf(f.Element);
                float fade = f.DurationMs > 0 ? math.clamp((float)f.RemainingMs / f.DurationMs, 0.2f, 1f) : 1f;
                c.a = 0.26f * fade;
                SetMaterialColor(ring.Material, c);
                ring.Go.transform.SetPositionAndRotation((Vector3)(f.Anchor + up * 0.08f),
                    Quaternion.LookRotation((Vector3)fwd, (Vector3)up));
                float d = f.RadiusM * 2f;
                ring.Go.transform.localScale = new Vector3(d, 0.05f, d);
                if (!ring.Go.activeSelf)
                {
                    ring.Go.SetActive(true);
                }
            }
        }

        private Material CreateTranslucentMaterial(Color color)
        {
            var mat = _vfxShader != null ? new Material(_vfxShader) : new Material(Shader.Find("Standard"));
            // Configure URP Unlit / standard transparent surface mode cleanly without external asset dependencies.
            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
            }

            if (mat.HasProperty("_SrcBlend"))
            {
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            }

            if (mat.HasProperty("_ZWrite"))
            {
                mat.SetInt("_ZWrite", 0);
            }

            mat.renderQueue = 3000;
            SetMaterialColor(mat, color);
            return mat;
        }

        private static void SetMaterialColor(Material mat, Color color)
        {
            if (mat == null)
            {
                return;
            }

            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", color);
            }
            else if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", color);
            }
        }

        private void EnsureStyles()
        {
            if (_textStyle != null)
            {
                return;
            }

            _textStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
            };
            _largeStyle = new GUIStyle(_textStyle)
            {
                fontSize = 21,
            };
        }

        private void Play(AudioClip clip, float volumeScale)
        {
            if (_audio != null && clip != null && _sfxVolumeScale > 0.001f)
            {
                _audio.PlayOneShot(clip, volumeScale * _sfxVolumeScale);
            }
        }

        private void PlaySfx(string clipId, float3 worldPos, float volumeScale, AudioClip fallbackClip, SphericalAudioConfig? spatialConfig = null)
        {
            if (_audioPipeline != null)
            {
                if (_audioPipeline.PlaySpatialSfx(clipId, worldPos, volumeScale, spatialConfig, 0.04f, fallbackClip))
                {
                    return;
                }
            }

            AudioClip resolved = (_sfxTable != null && !string.IsNullOrEmpty(clipId)) ? _sfxTable.Find(clipId) : null;
            Play(resolved != null ? resolved : fallbackClip, volumeScale);
        }

        private void PlayElementSfx(Element element, string phase, float3 worldPos, float volumeScale, AudioClip fallbackClip)
        {
            AudioElement audioElem = ToAudioElement(element);
            string clipId = SfxTable.ElementClipId(audioElem, phase);
            PlaySfx(clipId, worldPos, volumeScale, fallbackClip);
        }

        private static AudioElement ToAudioElement(Element element)
        {
            return element switch
            {
                Element.Metal => AudioElement.Metal,
                Element.Wood => AudioElement.Wood,
                Element.Water => AudioElement.Water,
                Element.Fire => AudioElement.Fire,
                Element.Earth => AudioElement.Earth,
                Element.Ice => AudioElement.Ice,
                Element.Wind => AudioElement.Wind,
                Element.Thunder => AudioElement.Thunder,
                Element.Light => AudioElement.Light,
                Element.Shadow => AudioElement.Shadow,
                _ => AudioElement.Wood,
            };
        }

        private static string AilmentSfxId(Ailment ailment, bool isFrozen)
        {
            if (isFrozen) return "sfx_status_freeze";
            return ailment switch
            {
                Ailment.Burn => "sfx_status_burn",
                Ailment.Frostbite => "sfx_status_freeze",
                Ailment.Shock => "sfx_status_shock",
                Ailment.Soaked => "sfx_status_soak",
                Ailment.Toxin => "sfx_status_poison",
                Ailment.Sunder => "sfx_status_bleed",
                Ailment.Weighted => "sfx_status_petrify",
                Ailment.Turbulent => "sfx_status_gale_bind",
                Ailment.Dazzle => "sfx_status_blind",
                Ailment.Eclipse => "sfx_status_curse",
                _ => "sfx_status_burn",
            };
        }

        private static string ReactionSfxId(AilmentReactionKind reaction)
        {
            return reaction switch
            {
                AilmentReactionKind.SteamExtinguish => "sfx_react_steam",
                AilmentReactionKind.MeltBurst => "sfx_react_steam",
                AilmentReactionKind.HighVoltageConduction => "sfx_react_conduct",
                AilmentReactionKind.FlashFreeze => "sfx_react_freeze",
                AilmentReactionKind.Shatter => "sfx_react_shatter",
                AilmentReactionKind.HeavySlam => "sfx_react_shatter",
                AilmentReactionKind.AirflowSpread => "sfx_react_updraft",
                AilmentReactionKind.LightShadowClash => "sfx_react_shadow_pulse",
                AilmentReactionKind.ToxicIgnition => "sfx_react_shadow_pulse",
                _ => "sfx_react_steam",
            };
        }

        private static void DestroyClip(AudioClip clip)
        {
            if (clip != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(clip);
                else UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        private static AudioClip BuildNoiseWhooshClip(string name, float seconds, float startHz, float endHz)
        {
            const int rate = 22050;
            int samples = Mathf.Max(1, Mathf.RoundToInt(seconds * rate));
            var data = new float[samples];
            float phase = 0f;
            uint rng = 0x9E3779B9u;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float env = Mathf.Sin(t * Mathf.PI);
                float hz = Mathf.Lerp(startHz, endHz, t);
                phase += (2f * Mathf.PI * hz) / rate;
                rng = rng * 1664525u + 1013904223u;
                float noise = ((rng >> 16) / 32768f) - 1f;
                data[i] = (0.55f * Mathf.Sin(phase) + 0.45f * noise) * env * 0.4f;
            }

            AudioClip clip = AudioClip.Create(name, samples, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildToneClip(string name, float seconds, float startHz, float endHz, float gain)
        {
            const int rate = 22050;
            int samples = Mathf.Max(1, Mathf.RoundToInt(seconds * rate));
            var data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float env = (1f - t) * (1f - t);
                float hz = Mathf.Lerp(startHz, endHz, t);
                phase += (2f * Mathf.PI * hz) / rate;
                data[i] = Mathf.Sin(phase) * env * gain;
            }

            AudioClip clip = AudioClip.Create(name, samples, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildChimeClip(string name, float seconds, float hzA, float hzB)
        {
            const int rate = 22050;
            int samples = Mathf.Max(1, Mathf.RoundToInt(seconds * rate));
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float env = Mathf.Sin(Mathf.Min(1f, t * 4f) * Mathf.PI * 0.5f) * (1f - t);
                float hz = t < 0.45f ? hzA : hzB;
                float wave = Mathf.Sin(2f * Mathf.PI * hz * (i / (float)rate));
                data[i] = wave * env * 0.42f;
            }

            AudioClip clip = AudioClip.Create(name, samples, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
