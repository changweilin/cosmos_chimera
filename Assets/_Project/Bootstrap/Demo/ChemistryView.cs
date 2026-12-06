using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Presentation of BotW environmental chemistry (ice bridges on water, grass-fire thermal updrafts) and the
    /// PLA field trainer 28 m battle boundary ring. Never mutates rule state.
    /// </summary>
    /// <remarks>
    /// Pre: parent non-null; created on main thread.
    /// Post: pools up to MaxBridges / MaxUpdrafts without per-frame allocation; <see cref="Dispose"/> destroys all objects/materials.
    /// Side effects: allocates pooled GameObjects and materials.
    /// </remarks>
    internal sealed class ChemistryView : IDisposable
    {
        private const int MaxBridges = 16;
        private const int MaxUpdrafts = 16;

        private sealed class DiscSlot
        {
            public GameObject Go;
            public Material Mat;
        }

        private readonly Transform _root;
        private readonly Shader _unlitShader;
        private readonly List<DiscSlot> _iceBridges = new List<DiscSlot>(MaxBridges);
        private readonly List<DiscSlot> _updrafts = new List<DiscSlot>(MaxUpdrafts);
        private readonly DiscSlot _battleRing;
        private float _clock;
        private bool _disposed;

        /// <summary>Creates pooled visuals for chemistry and trainer battle rings under <paramref name="parent"/>.</summary>
        /// <remarks>Pre: parent non-null on main thread. Post: pooled root created, nothing shown. Side effects: GameObjects and Materials.</remarks>
        internal ChemistryView(Transform parent)
        {
            Contract.Requires(parent != null, "parent required");
            _root = new GameObject("ChemistryViews").transform;
            _root.SetParent(parent, false);
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _battleRing = CreateDisc("TrainerBattleRing", new Color(0.95f, 0.34f, 0.24f, 0.24f), withCollider: false);
        }

        /// <summary>Synchronizes ice bridges, grass-fire updraft columns, and the active trainer battle ring.</summary>
        /// <remarks>
        /// Pre: bridges, updrafts, groundAltitudeAt non-null; planet valid; nowMs &gt;= 0; dt &gt;= 0.
        /// Post: active items positioned using spherical local up (never Vector3.up); expired/inactive items hidden.
        /// Side effects: updates pooled transform/material states.
        /// </remarks>
        internal void Sync(
            IReadOnlyList<IceBridge> bridges,
            IReadOnlyList<UpdraftZone> updrafts,
            in BattleRing battleRing,
            in PlanetConfig planet,
            Func<float3, float> groundAltitudeAt,
            long nowMs,
            float dt)
        {
            Contract.Requires(bridges != null && updrafts != null && groundAltitudeAt != null,
                "bridges, updrafts, and groundAltitudeAt required");
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(nowMs >= 0 && dt >= 0f, "nowMs and dt must be non-negative");
            if (_disposed)
            {
                return;
            }

            _clock += dt;

            int bridgeCount = math.min(bridges.Count, MaxBridges);
            while (_iceBridges.Count < bridgeCount)
            {
                // Keep cylinder collider so SphericalCharacter.ProbeGround walks across frozen sea water.
                _iceBridges.Add(CreateDisc("IceBridge_" + _iceBridges.Count, new Color(0.68f, 0.92f, 1f, 0.88f), withCollider: true));
            }

            for (int i = 0; i < _iceBridges.Count; i++)
            {
                DiscSlot slot = _iceBridges[i];
                if (i >= bridgeCount)
                {
                    if (slot.Go.activeSelf)
                    {
                        slot.Go.SetActive(false);
                    }

                    continue;
                }

                IceBridge b = bridges[i];
                long remMs = math.max(0L, b.ExpiresAtMs - nowMs);
                float fade = remMs < 2000L ? math.clamp(remMs / 2000f, 0.2f, 1f) : 1f;
                float3 up = b.CenterDirection;
                float3 north = PlanetFrame.FromUp(up).North;
                // Top of cylinder (half-height 0.15f) sits flush at SeaLevelM.
                slot.Go.transform.SetPositionAndRotation(
                    (Vector3)planet.ToWorld(up, PlanetLook.SeaLevelM - 0.15f),
                    quaternion.LookRotationSafe(north, up));
                float d = b.RadiusM * 2f;
                slot.Go.transform.localScale = new Vector3(d, 0.15f, d);
                SetColor(slot.Mat, new Color(0.68f, 0.92f, 1f, 0.86f * fade));
                if (!slot.Go.activeSelf)
                {
                    slot.Go.SetActive(true);
                }
            }

            int updraftCount = math.min(updrafts.Count, MaxUpdrafts);
            while (_updrafts.Count < updraftCount)
            {
                _updrafts.Add(CreateDisc("UpdraftZone_" + _updrafts.Count, new Color(0.76f, 0.98f, 0.86f, 0.24f), withCollider: false));
            }

            for (int i = 0; i < _updrafts.Count; i++)
            {
                DiscSlot slot = _updrafts[i];
                if (i >= updraftCount)
                {
                    if (slot.Go.activeSelf)
                    {
                        slot.Go.SetActive(false);
                    }

                    continue;
                }

                UpdraftZone u = updrafts[i];
                float3 up = u.CenterDirection;
                float3 north = PlanetFrame.FromUp(up).North;
                float groundAlt = groundAltitudeAt(up);
                float pulse = 0.85f + 0.15f * math.sin(_clock * 6f + i);
                slot.Go.transform.SetPositionAndRotation(
                    (Vector3)planet.ToWorld(up, groundAlt + 2.4f),
                    quaternion.LookRotationSafe(north, up));
                float d = u.RadiusM * 1.4f;
                slot.Go.transform.localScale = new Vector3(d, 2.4f * pulse, d);
                long remMs = math.max(0L, u.ExpiresAtMs - nowMs);
                float fade = remMs < 1000L ? math.clamp(remMs / 1000f, 0.25f, 1f) : 1f;
                SetColor(slot.Mat, new Color(0.76f, 0.98f, 0.86f, 0.22f * fade));
                if (!slot.Go.activeSelf)
                {
                    slot.Go.SetActive(true);
                }
            }

            if (battleRing.IsActive)
            {
                float3 up = battleRing.CenterDirection;
                float3 north = PlanetFrame.FromUp(up).North;
                float groundAlt = groundAltitudeAt(up);
                _battleRing.Go.transform.SetPositionAndRotation(
                    (Vector3)planet.ToWorld(up, groundAlt + 0.08f),
                    quaternion.LookRotationSafe(north, up));
                float d = battleRing.RadiusM * 2f;
                _battleRing.Go.transform.localScale = new Vector3(d, 0.06f, d);
                if (!_battleRing.Go.activeSelf)
                {
                    _battleRing.Go.SetActive(true);
                }
            }
            else if (_battleRing.Go.activeSelf)
            {
                _battleRing.Go.SetActive(false);
            }
        }

        /// <summary>Destroys all pooled GameObjects and materials created by this view.</summary>
        /// <remarks>Pre: main thread. Post: disposed; subsequent calls are no-ops. Side effects: Unity Destroy calls.</remarks>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            DestroySlotList(_iceBridges);
            DestroySlotList(_updrafts);
            if (_battleRing.Go != null) Object.Destroy(_battleRing.Go);
            if (_battleRing.Mat != null) Object.Destroy(_battleRing.Mat);
            if (_root != null) Object.Destroy(_root.gameObject);
        }

        private DiscSlot CreateDisc(string name, Color color, bool withCollider)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(_root, false);
            if (!withCollider)
            {
                Collider col = go.GetComponent<Collider>();
                if (col != null)
                {
                    Object.Destroy(col);
                }
            }

            Material mat = _unlitShader != null ? new Material(_unlitShader) : new Material(Shader.Find("Standard"));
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
            SetColor(mat, color);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.SetActive(false);
            return new DiscSlot { Go = go, Mat = mat };
        }

        private static void SetColor(Material mat, Color color)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        }

        private static void DestroySlotList(List<DiscSlot> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Go != null) Object.Destroy(list[i].Go);
                if (list[i].Mat != null) Object.Destroy(list[i].Mat);
            }

            list.Clear();
        }
    }
}
