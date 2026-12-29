using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Presentation tuning for object rigidbodies (ADR-0009). Placeholder feel values, tuned by playtest.</summary>
    /// <remarks>Pre: build through <see cref="Default"/> or keep every value finite and &gt; 0. Post: plain data. Side effects: none.</remarks>
    public struct ObjectPhysicsTuning
    {
        /// <summary>Impulse (N·s) per point of move power; a 270 kg tree hit by power 60 leaves at ~3 m/s.</summary>
        /// <remarks>Pre: none. Post: plain data. Side effects: none.</remarks>
        public float ImpulsePerPowerNs;

        /// <summary>Upward share of the impulse direction (tangent part normalised to 1 first), so hits lift and topple.</summary>
        /// <remarks>Pre: none. Post: plain data. Side effects: none.</remarks>
        public float Lift;

        /// <summary>Objects heavier than this (kg) take damage but never move (destructibles.md#物理: halls, boulders).</summary>
        /// <remarks>Pre: none. Post: plain data. Side effects: none.</remarks>
        public float MaxMovableKg;

        /// <summary>At most this many woken objects simulate at once; the oldest is frozen in place beyond it (ADR-0009 後果).</summary>
        /// <remarks>Pre: none. Post: plain data. Side effects: none.</remarks>
        public int MaxAwake;

        /// <summary>At most this many debris pieces exist at once; the oldest disappears beyond it.</summary>
        /// <remarks>Pre: none. Post: plain data. Side effects: none.</remarks>
        public int MaxDebris;

        /// <summary>A debris piece disappears after resting this long (s).</summary>
        /// <remarks>Pre: none. Post: plain data. Side effects: none.</remarks>
        public float DebrisRestSeconds;

        /// <summary>A debris piece disappears this long after it spawned (s), resting or not.</summary>
        /// <remarks>Pre: none. Post: plain data. Side effects: none.</remarks>
        public float DebrisMaxSeconds;

        /// <summary>Placeholder values.</summary>
        /// <remarks>Pre: none. Post: <see cref="IsValid"/>. Side effects: none.</remarks>
        public static ObjectPhysicsTuning Default => new ObjectPhysicsTuning
        {
            ImpulsePerPowerNs = 15f,
            Lift = 0.35f,
            MaxMovableKg = 20000f,
            MaxAwake = 32,
            MaxDebris = 96,
            DebrisRestSeconds = 3f,
            DebrisMaxSeconds = 15f,
        };

        /// <summary>Whether every value is usable.</summary>
        /// <remarks>Pre: none. Post: true iff all floats finite and &gt; 0 (Lift &gt;= 0) and both caps &gt;= 1. Side effects: none.</remarks>
        public bool IsValid =>
            Positive(ImpulsePerPowerNs) && math.isfinite(Lift) && Lift >= 0f && Positive(MaxMovableKg) && MaxAwake >= 1 &&
            MaxDebris >= 1 && Positive(DebrisRestSeconds) && Positive(DebrisMaxSeconds);

        private static bool Positive(float v) => math.isfinite(v) && v > 0f;
    }

    /// <summary>How hard a move shoves a scene object. REQ: destructibles.md#物理.</summary>
    /// <remarks>Pure; presentation only (ADR-0009 §5: nothing here feeds the rule layer). Side effects: none.</remarks>
    public static class ObjectImpulse
    {
        /// <summary>Mass (kg) of <paramref name="volumeL"/> litres of <paramref name="composition"/> (weight-averaged density).</summary>
        /// <remarks>Pre: composition non-null; volumeL &gt;= 0. Post: &gt;= 0. Side effects: none.</remarks>
        public static float MassKg(Composition composition, int volumeL)
        {
            Contract.Requires(composition != null && volumeL >= 0, "composition non-null, volumeL >= 0");
            long weighted = 0;
            for (int i = 0; i < composition.Count; i++)
            {
                weighted += (long)composition.Part(i).DensityKgM3 * composition.Weight(i);
            }

            return (float)weighted / composition.TotalWeight * volumeL * 0.001f;
        }

        /// <summary>Impulse (N·s) a move of <paramref name="power"/> cast from <paramref name="source"/> gives the object at <paramref name="target"/>.</summary>
        /// <remarks>
        /// Pre: tuning.IsValid; source and target finite and off the planet centre; power &gt;= 0; gustPercent &gt;= 0
        ///      (100 = no gust, from EnvMaterials.GustImpulsePercent when the hit reacted Gust); massKg finite and &gt;= 0.
        /// Post: zero when massKg &gt; MaxMovableKg or power == 0. Otherwise |result| = power · ImpulsePerPowerNs ·
        ///       gustPercent / 100, along the tangent from source to target (the planet frame's north when they are
        ///       radially aligned) plus Lift times the target's local up, normalised. Mass does not scale the impulse:
        ///       the body's velocity change (impulse / mass) is what makes heavy objects move less.
        /// Side effects: none.
        /// </remarks>
        public static float3 Compute(in PlanetConfig planet, float3 source, float3 target, int power, int gustPercent,
            float massKg, in ObjectPhysicsTuning tuning)
        {
            Contract.Requires(tuning.IsValid, "tuning must be valid");
            Contract.Requires(math.all(math.isfinite(source)) && math.all(math.isfinite(target)), "positions must be finite");
            Contract.Requires(power >= 0 && gustPercent >= 0, "power and gustPercent must be >= 0");
            Contract.Requires(math.isfinite(massKg) && massKg >= 0f, "massKg must be finite and >= 0");
            if (massKg > tuning.MaxMovableKg || power == 0)
            {
                return float3.zero;
            }

            float3 up = planet.ToDirection(target);
            float3 rel = target - source;
            float3 tangent = rel - math.dot(rel, up) * up;
            tangent = math.lengthsq(tangent) > 1e-8f ? math.normalize(tangent) : PlanetFrame.FromUp(up).North;
            float3 dir = math.normalize(tangent + up * tuning.Lift);
            return dir * (power * tuning.ImpulsePerPowerNs * gustPercent * 0.01f);
        }
    }

    /// <summary>What a drop lying on the ground is. REQ: destructibles.md#地上的素材.</summary>
    public enum GroundDropKind
    {
        /// <summary>Tier-1 material: a rigidbody of its element's ground substance.</summary>
        Material = 0,

        /// <summary>Tier-3 gem: a rigidbody of the gem substance.</summary>
        Gem = 1,

        /// <summary>Light or shadow material: a floating wisp, no collider, no body.</summary>
        Wisp = 2,
    }

    /// <summary>One drop lying on the ground, drawn until picked up (Q-M6).</summary>
    /// <remarks>Pre: none. Post: immutable value. Side effects: none.</remarks>
    public readonly struct GroundDrop
    {
        internal GroundDrop(Element element, GroundDropKind kind, GameObject root, float3 rulePosition, bool isSettled,
            Rigidbody body = null)
        {
            Element = element;
            Kind = kind;
            Root = root;
            Body = body;
            RulePosition = rulePosition;
            IsSettled = isSettled;
        }

        internal Rigidbody Body { get; }

        /// <summary>The material's element (Light or Shadow for a wisp).</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public Element Element { get; }

        /// <summary>Material, gem or wisp.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public GroundDropKind Kind { get; }

        /// <summary>The drawn object; carries a Rigidbody unless Kind is Wisp.</summary>
        /// <remarks>Pre: none. Post: null once destroyed by someone else. Side effects: none.</remarks>
        public GameObject Root { get; }

        /// <summary>Authoritative rule-layer position; updated when the rigidbody sleeps (ADR-0010 / Q-M7).</summary>
        /// <remarks>Pre: none. Post: finite world position. Side effects: none.</remarks>
        public float3 RulePosition { get; }

        /// <summary>True once the drop has settled (sleeping, frozen, or wisp) and written back to <see cref="RulePosition"/>.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsSettled { get; }

        internal GroundDrop WithSettlement(float3 rulePosition, bool isSettled) =>
            new GroundDrop(Element, Kind, Root, rulePosition, isSettled, Body);
    }

    /// <summary>
    /// Rigidbody side of destructible objects: wakes hit objects, shatters destroyed ones into debris and ground drops,
    /// and moves the creatures' kinematic pushers. REQ: destructibles.md#物理, #破壞與掉落, #地上的素材; ADR-0009.
    /// </summary>
    /// <remarks>
    /// Pre: <see cref="Configure"/> before any other member; main thread. Post: per member.
    /// Side effects: creates and destroys GameObjects and Rigidbodies. Never reports back to the rule layer (ADR-0009 §5).
    /// </remarks>
    public sealed class ObjectPhysics : MonoBehaviour
    {
        // Bodies start sunk a little into the terrain (ScatterField and SettlementView sink their bases); unlimited
        // depenetration would launch them on wake.
        private const float MaxDepenetrationMs = 1f;
        // Below the sampled ground by more than this, the terrain under the body has no collider (streamed out).
        private const float FallThroughM = 2f;
        private const int MaxPiecesPerObject = 8;
        // A material should read as a pick-up, not as debris, so its size is fixed rather than object-sized.
        private const float MaterialEdgeM = 0.35f;
        private const float GemEdgeM = 0.25f;
        private const float WispDiameterM = 0.4f;
        private const float WispHoverM = 1f;
        /// <summary>Auto-pickup radius (m) for ground drops. REQ: docs/design/destructibles.md#地上的素材 (Q-M6).</summary>
        public const float AutoPickupRadiusM = 1f;

        private readonly struct Awake
        {
            internal Awake(long id, Rigidbody body)
            {
                Id = id;
                Body = body;
            }

            internal readonly long Id;
            internal readonly Rigidbody Body;
        }

        private struct Piece
        {
            internal Rigidbody Body;
            internal float BornAt;
            internal float RestingSince;
        }

        private sealed class PusherEntry
        {
            internal Rigidbody Body;
            internal SphereCollider Collider;
            internal float Radius;
            internal Vector3 LastPos;
            internal bool HasPos;
        }

        private readonly List<Awake> _awake = new List<Awake>(32);
        private readonly Dictionary<long, Rigidbody> _byId = new Dictionary<long, Rigidbody>();
        private readonly List<Piece> _debris = new List<Piece>(96);
        private readonly Dictionary<int, PusherEntry> _pushers = new Dictionary<int, PusherEntry>();
        private readonly List<GroundDrop> _ground = new List<GroundDrop>(32);
        // Keyed by element * 3 + kind; one shared material per look, released in OnDestroy.
        private readonly Dictionary<int, Material> _dropLooks = new Dictionary<int, Material>();
        // Keyed by shape * 16 + variant; built on first use, released in OnDestroy.
        private readonly Dictionary<int, Mesh> _meshes = new Dictionary<int, Mesh>();
        private Shader _propsShader;
        private PlanetConfig _planet;
        private PlanetGravity _gravity;
        private Func<float3, float> _groundAltitude;
        private Collider[] _ignore;
        private ObjectPhysicsTuning _tuning;
        private EnvMaterials _env;
        private Shader _toonShader;
        private bool _configured;

        /// <summary>Binds the planet, gravity, terrain and the substances ground drops are made of.</summary>
        /// <remarks>
        /// Pre: gravity, groundAltitude and env non-null; tuning.IsValid; ignore non-null (colliders pushers must not
        ///      touch: the character's, whose body collision is rule-side, combat.md#實體碰撞); toonShader may be null
        ///      (ground drops are then drawn without a material: headless tests); propsShader (Cosmimera/ToonScenery)
        ///      may be null (ground drops fall back to toonShader, losing glow and veins); called once.
        /// Post: the other members work. Side effects: stores references.
        /// </remarks>
        public void Configure(in PlanetConfig planet, PlanetGravity gravity, Func<float3, float> groundAltitude,
            Collider[] ignore, in ObjectPhysicsTuning tuning, EnvMaterials env, Shader toonShader, Shader propsShader = null)
        {
            _propsShader = propsShader;
            Contract.Requires(gravity != null && groundAltitude != null && ignore != null && env != null,
                "gravity, groundAltitude, ignore, env required");
            Contract.Requires(tuning.IsValid, "tuning must be valid");
            Contract.Requires(!_configured, "Configure must be called once");
            _planet = planet;
            _gravity = gravity;
            _groundAltitude = groundAltitude;
            _ignore = ignore;
            _tuning = tuning;
            _env = env;
            _toonShader = toonShader;
            _configured = true;
            PrewarmDebrisMeshes();
        }

        private void PrewarmDebrisMeshes()
        {
            PropShape[] shapes = { PropShape.Shard, PropShape.Nugget, PropShape.Gem, PropShape.Wisp };
            for (int s = 0; s < shapes.Length; s++)
            {
                PropShape shape = shapes[s];
                int variants = PropMeshes.VariantCount(shape);
                for (int v = 0; v < variants; v++)
                {
                    int key = (int)shape * 16 + v;
                    if (!_meshes.ContainsKey(key))
                    {
                        _meshes[key] = PropMeshes.Build(shape, v);
                    }
                }
            }
        }

        /// <summary>Drops lying on the ground, oldest first. They stay for the whole run (destructibles.md#地上的素材).</summary>
        /// <remarks>Pre: none. Post: entries whose Root was destroyed elsewhere are pruned on the next physics step. Side effects: none.</remarks>
        public IReadOnlyList<GroundDrop> GroundDrops => _ground;

        /// <summary>Where new debris and drops are parented; null = this object.</summary>
        /// <remarks>
        /// REQ: ADR-0011 — while the party is in the indoor dungeon, what breaks there belongs to it: it hides with the
        /// dungeon root on the way out (and is neither picked up nor re-grounded on the planet surface meanwhile) and is
        /// back on re-entry. Pre: none. Post: affects pieces spawned after it is set. Side effects: none.
        /// </remarks>
        internal Transform SpawnParent { get; set; }

        /// <summary>Collects any ground drop within <paramref name="radiusM"/> of <paramref name="playerPosition"/>.</summary>
        /// <remarks>
        /// REQ: docs/design/destructibles.md#地上的素材 (Q-M6, ADR-0010).
        /// Pre: Configure ran; radiusM &gt;= 0; playerPosition finite.
        /// Post: matching drops are appended to <paramref name="pickedUp"/> (if non-null), removed from <see cref="GroundDrops"/>,
        ///       and their GameObjects destroyed; returns the count collected.
        /// Side effects: destroys picked-up GameObjects and unregisters their rigidbodies.
        /// </remarks>
        public int CollectPickups(float3 playerPosition, IList<GroundDrop> pickedUp, float radiusM = AutoPickupRadiusM)
        {
            Contract.Requires(_configured, "Configure first");
            Contract.Requires(math.all(math.isfinite(playerPosition)), "playerPosition must be finite");
            Contract.Requires(math.isfinite(radiusM) && radiusM >= 0f, "radiusM must be >= 0");

            float radiusSq = radiusM * radiusM;
            int count = 0;
            for (int i = _ground.Count - 1; i >= 0; i--)
            {
                GroundDrop drop = _ground[i];
                if (drop.Root == null)
                {
                    _ground.RemoveAt(i);
                    continue;
                }

                if (!drop.Root.activeInHierarchy)
                {
                    continue;
                }

                float3 pos = drop.IsSettled ? drop.RulePosition : (float3)drop.Root.transform.position;
                if (math.distancesq(pos, playerPosition) > radiusSq)
                {
                    continue;
                }

                if (drop.Kind != GroundDropKind.Wisp)
                {
                    Rigidbody body = drop.Root.GetComponent<Rigidbody>();
                    if (body != null)
                    {
                        _gravity.Unregister(body);
                    }
                }

                pickedUp?.Add(drop);
                Destroy(drop.Root);
                _ground.RemoveAt(i);
                count++;
            }

            return count;
        }

        /// <summary>The tuning in use.</summary>
        /// <remarks>Pre: Configure ran. Post: as configured. Side effects: none.</remarks>
        public ObjectPhysicsTuning Tuning => _tuning;

        /// <summary>Simulating woken objects (frozen ones excluded).</summary>
        /// <remarks>Pre: none. Post: 0..MaxAwake. Side effects: none.</remarks>
        public int AwakeCount => _awake.Count;

        /// <summary>Live debris pieces.</summary>
        /// <remarks>Pre: none. Post: 0..MaxDebris. Side effects: none.</remarks>
        public int DebrisCount => _debris.Count;

        /// <summary>The woken root of object <paramref name="id"/>, if it was woken (and not yet shattered).</summary>
        /// <remarks>Pre: none. Post: null when never woken. Side effects: none.</remarks>
        public GameObject WokenRoot(long id) => _byId.TryGetValue(id, out Rigidbody b) && b != null ? b.gameObject : null;

        /// <summary>Applies a hit's impulse to object <paramref name="id"/>, turning it into a rigidbody on its first hit.</summary>
        /// <remarks>
        /// Pre: Configure ran; root non-null, the object's drawn root (its colliders become the body's); massKg &gt; 0;
        ///      impulse from <see cref="ObjectImpulse.Compute"/>; hitPoint finite (the generated hit centre).
        /// Post: false and nothing changes when impulse is zero (too heavy, or no power). Otherwise root carries a
        ///       non-kinematic Rigidbody of massKg under planet gravity and the impulse is applied at hitPoint on the first
        ///       wake (off the centre of mass, so tall objects topple), at the centre of mass afterwards; a frozen body
        ///       wakes again. When more than MaxAwake objects simulate, the oldest is frozen
        ///       where it lies (kinematic, no gravity).
        /// Side effects: adds a Rigidbody; may freeze another object.
        /// </remarks>
        public bool Wake(long id, GameObject root, float massKg, float3 impulse, float3 hitPoint)
        {
            Contract.Requires(_configured && root != null, "Configure first; root required");
            Contract.Requires(math.isfinite(massKg) && massKg > 0f, "massKg must be finite and > 0");
            if (math.lengthsq(impulse) == 0f)
            {
                return false;
            }

            bool first = !_byId.TryGetValue(id, out Rigidbody body) || body == null;
            if (first)
            {
                // Not `??`: a missing component is Unity's fake null in the Editor, which `??` treats as present.
                body = root.GetComponent<Rigidbody>();
                if (body == null)
                {
                    body = root.AddComponent<Rigidbody>();
                }

                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.maxDepenetrationVelocity = MaxDepenetrationMs;
                _byId[id] = body;
            }

            body.mass = massKg;
            if (body.isKinematic || IndexOfAwake(id) < 0)
            {
                body.isKinematic = false;
                _gravity.Register(body);
                _awake.Add(new Awake(id, body));
                if (_awake.Count > _tuning.MaxAwake)
                {
                    Freeze(_awake[0].Body);
                    _awake.RemoveAt(0);
                }
            }

            // hitPoint is the generated spot; once the body has moved it no longer lies on it, so later hits push its centre.
            body.AddForceAtPosition((Vector3)impulse, first ? (Vector3)hitPoint : body.worldCenterOfMass, ForceMode.Impulse);
            return true;
        }

        /// <summary>Breaks object <paramref name="id"/> into debris and its drops where <paramref name="root"/> stands.</summary>
        /// <remarks>
        /// Pre: Configure ran; root null (not drawn) or the object's drawn root; hitRadiusM &gt; 0; massKg &gt;= 0;
        ///      impulse from ObjectImpulse.Compute (zero for burn-outs and immovable objects); drop is the rule layer's
        ///      roll for this destruction (ObjectEvent.Drop), Element defined.
        /// Post: 3..8 pieces (more for bigger objects) spread inside the hit sphere, flying outward plus impulse / massKg
        ///       (capped). A rolled material and a rolled gem each replace one piece (destructibles.md#破壞與掉落) and
        ///       join <see cref="GroundDrops"/> as a rigidbody of their ground substance that never despawns, except a
        ///       light material, which is a floating wisp and replaces nothing; a rolled shadow adds a shadow wisp. Wisps
        ///       hover WispHoverM above the sampled ground at the object. Drops appear even when root is null (the roll
        ///       stands whether or not the object was drawn); debris only when root is drawn, in its first material.
        ///       The object is no longer tracked as woken; the root is left for the caller to remove. Oldest debris
        ///       beyond MaxDebris disappears (ground drops are not debris).
        /// Side effects: creates GameObjects and, on first use per look, Materials; UnityEngine.Random for spread
        /// (presentation-only, not replayed).
        /// </remarks>
        public void Shatter(long id, GameObject root, float3 center, float hitRadiusM, float massKg, float3 impulse,
            in ObjectDrop drop)
        {
            Contract.Requires(_configured, "Configure first");
            Contract.Requires(math.isfinite(hitRadiusM) && hitRadiusM > 0f && math.isfinite(massKg) && massKg >= 0f,
                "hitRadiusM > 0, massKg >= 0");
            Contract.Requires((int)drop.Element >= 0 && (int)drop.Element <= (int)Element.Shadow, "drop element must be defined");
            Forget(id);
            int count = math.clamp((int)math.ceil(hitRadiusM * 2.5f), 3, MaxPiecesPerObject);
            float edge = math.clamp(hitRadiusM * 0.45f, 0.15f, 1.5f);
            float pieceKg = math.max(1f, massKg / count);
            float3 up = _planet.ToDirection(center);
            // Cap the inherited speed: a 1 kg pebble taking a full move's impulse would leave at hundreds of m/s.
            float3 carried = massKg > 0f ? impulse / massKg : float3.zero;
            if (math.length(carried) > 6f)
            {
                carried = math.normalize(carried) * 6f;
            }

            if (drop.Material)
            {
                // Null exactly for light (shadow has no substance, so never rolls a material): it floats instead.
                Substance substance = _env.Ground(drop.Element);
                if (substance == null)
                {
                    SpawnWisp(drop.Element, up);
                }
                else
                {
                    SpawnGroundBody(drop.Element, GroundDropKind.Material, substance, MaterialEdgeM, center, hitRadiusM,
                        carried, up);
                    count--;
                }
            }

            if (drop.Gem)
            {
                SpawnGroundBody(drop.GemElement, GroundDropKind.Gem, _env.GemSubstance, GemEdgeM, center, hitRadiusM, carried, up);
                count--;
            }

            if (drop.Shadow)
            {
                SpawnWisp(Element.Shadow, up);
            }

            if (root == null)
            {
                return;
            }

            Renderer look = root.GetComponentInChildren<Renderer>();
            Material material = look != null ? look.sharedMaterial : null;
            for (int i = 0; i < count; i++)
            {
                GameObject go = SpawnPiece("Debris", PropShape.Shard, center, hitRadiusM, edge, carried, up, out Rigidbody body);
                go.GetComponent<Renderer>().sharedMaterial = material;

                body.mass = pieceKg;
                _debris.Add(new Piece { Body = body, BornAt = Time.time, RestingSince = -1f });
            }

            while (_debris.Count > _tuning.MaxDebris)
            {
                DestroyPiece(0);
            }
        }

        private Mesh MeshOf(PropShape shape)
        {
            // Which variant a piece gets is presentation-only, like its spread.
            int variant = UnityEngine.Random.Range(0, PropMeshes.VariantCount(shape));
            int key = (int)shape * 16 + variant;
            if (!_meshes.TryGetValue(key, out Mesh mesh))
            {
                mesh = PropMeshes.Build(shape, variant);
                _meshes[key] = mesh;
            }

            return mesh;
        }

        private GameObject SpawnPiece(string name, PropShape shape, float3 center, float hitRadiusM, float edge, float3 carried,
            float3 up, out Rigidbody body)
        {
            float3 offset = (float3)UnityEngine.Random.insideUnitSphere * (hitRadiusM * 0.6f);
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = MeshOf(shape);
            go.AddComponent<MeshRenderer>();
            // The unit box the placeholder cube had (PropMeshes fits loose pieces to it): mass, rest and roll are unchanged.
            go.AddComponent<BoxCollider>();
            go.transform.SetParent(SpawnParent != null ? SpawnParent : transform, false);
            go.transform.SetPositionAndRotation((Vector3)(center + offset), UnityEngine.Random.rotationUniform);
            go.transform.localScale = Vector3.one * edge;
            body = go.AddComponent<Rigidbody>();
            body.maxDepenetrationVelocity = MaxDepenetrationMs;
            float3 outward = math.lengthsq(offset) > 1e-6f ? math.normalize(offset) : up;
            body.linearVelocity = (Vector3)(carried + outward * 1.5f + up);
            _gravity.Register(body);
            return go;
        }

        // REQ: destructibles.md#地上的素材 — a material behaves as its element's representative substance (mass here;
        // hits and reactions on it are rule-side and not wired yet).
        private void SpawnGroundBody(Element element, GroundDropKind kind, Substance substance, float edge, float3 center,
            float hitRadiusM, float3 carried, float3 up)
        {
            bool gem = kind == GroundDropKind.Gem;
            GameObject go = SpawnPiece(gem ? "Gem" : "Material", gem ? PropShape.Gem : PropShape.Nugget, center, hitRadiusM, edge,
                carried, up, out Rigidbody body);
            body.mass = math.max(0.2f, substance.DensityKgM3 * edge * edge * edge);
            Paint(go, element, kind);
            _ground.Add(new GroundDrop(element, kind, go, (float3)go.transform.position, false, body));
        }

        private void SpawnWisp(Element element, float3 up)
        {
            // REQ: destructibles.md#碰撞 — light and shadow materials collide with nothing: no collider is added.
            var go = new GameObject(element == Element.Light ? "LightWisp" : "ShadowWisp");
            go.AddComponent<MeshFilter>().sharedMesh = MeshOf(PropShape.Wisp);
            go.AddComponent<MeshRenderer>();
            go.transform.SetParent(SpawnParent != null ? SpawnParent : transform, false);
            float3 pos = _planet.ToWorld(up, _groundAltitude(up) + WispHoverM);
            go.transform.SetPositionAndRotation((Vector3)pos,
                Quaternion.FromToRotation(Vector3.up, (Vector3)up));
            go.transform.localScale = Vector3.one * WispDiameterM;
            Paint(go, element, GroundDropKind.Wisp);
            _ground.Add(new GroundDrop(element, GroundDropKind.Wisp, go, pos, true));
        }

        private void Paint(GameObject go, Element element, GroundDropKind kind)
        {
            if (_toonShader == null)
            {
                return;
            }

            int key = (int)element * 3 + (int)kind;
            if (!_dropLooks.TryGetValue(key, out Material m))
            {
                Color color = PlaceholderCreatureViewFactory.ColorOf(element);
                // Gems read brighter than the plain material of the same element.
                Color pale = Color.Lerp(color, Color.white, 0.5f);
                if (_propsShader == null)
                {
                    m = PlanetLook.CreatureMaterial(_toonShader, kind == GroundDropKind.Gem ? pale : color, 0.02f);
                }
                else
                {
                    // Glow keeps a pick-up findable at night and in grass; a shadow wisp stays dark on purpose.
                    m = kind switch
                    {
                        GroundDropKind.Gem => PlanetLook.SceneryMaterial(_propsShader, pale, Color.white, 0.7f, 0f, 0f, 0.7f),
                        GroundDropKind.Wisp => PlanetLook.SceneryMaterial(_propsShader, color, pale, 0.9f, 0f, 0f,
                            element == Element.Shadow ? 0.15f : 1.6f),
                        _ => PlanetLook.SceneryMaterial(_propsShader, color, pale, 0.85f, 0f, 0f, 0.15f),
                    };
                }

                _dropLooks[key] = m;
            }

            go.GetComponent<Renderer>().sharedMaterial = m;
        }

        /// <summary>Moves (or shows / hides) the kinematic pusher of creature <paramref name="unitId"/>.</summary>
        /// <remarks>
        /// REQ: destructibles.md#碰撞 — creatures push loose bodies aside but are never stopped by them (the rule layer
        /// moves creatures). Pre: Configure ran; radiusM &gt; 0 when active. Post: an active pusher is a kinematic sphere of
        /// radiusM heading to position this physics step; it ignores the configured colliders. Side effects: creates the
        /// pusher on first use; toggles it.
        /// </remarks>
        public void SyncPusher(int unitId, bool active, float3 position, float radiusM)
        {
            Contract.Requires(_configured, "Configure first");
            if (!_pushers.TryGetValue(unitId, out PusherEntry entry))
            {
                if (!active)
                {
                    return;
                }

                var go = new GameObject("Pusher_" + unitId);
                go.transform.SetParent(transform, false);
                go.transform.position = (Vector3)position;
                SphereCollider sphere = go.AddComponent<SphereCollider>();
                foreach (Collider c in _ignore)
                {
                    if (c != null)
                    {
                        Physics.IgnoreCollision(sphere, c);
                    }
                }

                Rigidbody body = go.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                entry = new PusherEntry
                {
                    Body = body,
                    Collider = sphere,
                    Radius = -1f,
                };
                _pushers[unitId] = entry;
            }

            if (entry.Body.gameObject.activeSelf != active)
            {
                entry.Body.gameObject.SetActive(active);
                if (active)
                {
                    var p = (Vector3)position;
                    entry.Body.position = p; // reappearing (summoned elsewhere) must not sweep the gap
                    entry.LastPos = p;
                    entry.HasPos = true;
                }
            }

            if (!active)
            {
                return;
            }

            Contract.Requires(math.isfinite(radiusM) && radiusM > 0f, "radiusM must be > 0");
            if (entry.Radius != radiusM)
            {
                entry.Radius = radiusM;
                entry.Collider.radius = radiusM;
            }

            var target = (Vector3)position;
            if (!entry.HasPos || (target - entry.LastPos).sqrMagnitude > 1e-8f)
            {
                entry.LastPos = target;
                entry.HasPos = true;
                entry.Body.MovePosition(target);
            }
        }

        private void Update()
        {
            if (!_configured)
            {
                return;
            }

            float now = Time.time;
            for (int i = _debris.Count - 1; i >= 0; i--)
            {
                Piece p = _debris[i];
                if (p.Body == null)
                {
                    _debris.RemoveAt(i);
                    continue;
                }

                if (p.Body.IsSleeping())
                {
                    if (p.RestingSince < 0f)
                    {
                        p.RestingSince = now;
                        _debris[i] = p;
                    }
                }
                else if (p.RestingSince >= 0f)
                {
                    p.RestingSince = -1f;
                    _debris[i] = p;
                }

                if (now - p.BornAt >= _tuning.DebrisMaxSeconds ||
                    (p.RestingSince >= 0f && now - p.RestingSince >= _tuning.DebrisRestSeconds))
                {
                    DestroyPiece(i);
                }
            }
        }

        private void FixedUpdate()
        {
            if (!_configured)
            {
                return;
            }

            for (int i = _debris.Count - 1; i >= 0; i--)
            {
                Rigidbody b = _debris[i].Body;
                if (b != null && FellThrough(b.position))
                {
                    DestroyPiece(i);
                }
            }

            for (int i = _awake.Count - 1; i >= 0; i--)
            {
                Rigidbody b = _awake[i].Body;
                if (b == null)
                {
                    _awake.RemoveAt(i);
                    continue;
                }

                // A woken indoor-dungeon prop hidden with the dungeon: the sampled ground is the planet surface meanwhile.
                if (!b.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (FellThrough(b.position))
                {
                    // No terrain collider there: park it on the sampled ground instead of letting it fall to the core.
                    float3 dir = _planet.ToDirection(b.position);
                    b.position = (Vector3)_planet.ToWorld(dir, _groundAltitude(dir));
                    Freeze(b);
                    _awake.RemoveAt(i);
                }
            }

            for (int i = _ground.Count - 1; i >= 0; i--)
            {
                GroundDrop drop = _ground[i];
                GameObject root = drop.Root;
                if (root == null)
                {
                    _ground.RemoveAt(i);
                    continue;
                }

                // Hidden with the indoor dungeon (SpawnParent): the ground under it now is the planet surface, not its floor.
                if (!root.activeInHierarchy)
                {
                    continue;
                }

                // Unlike debris, a drop must outlive a missing collider (it stays all run): park it on the sampled ground.
                Rigidbody b = drop.Kind == GroundDropKind.Wisp ? null : drop.Body;
                if (b != null)
                {
                    if (!b.isKinematic && FellThrough(b.position))
                    {
                        float3 dir = _planet.ToDirection(b.position);
                        b.position = (Vector3)_planet.ToWorld(dir, _groundAltitude(dir) + root.transform.localScale.x * 0.5f);
                        Freeze(b);
                    }

                    // REQ: docs/decisions/ADR-0010-ground-material-authority.md (Q-M7) — write back position when sleeping/frozen.
                    bool resting = b.IsSleeping() || b.isKinematic;
                    if (resting && !drop.IsSettled)
                    {
                        _ground[i] = drop.WithSettlement((float3)b.position, true);
                    }
                    else if (!resting && drop.IsSettled)
                    {
                        _ground[i] = drop.WithSettlement(drop.RulePosition, false);
                    }
                }
            }
        }

        private void OnDestroy()
        {
            foreach (Material m in _dropLooks.Values)
            {
                Destroy(m);
            }

            _dropLooks.Clear();
            foreach (Mesh mesh in _meshes.Values)
            {
                Destroy(mesh);
            }

            _meshes.Clear();
        }

        private bool FellThrough(Vector3 position)
        {
            float3 p = position;
            float3 dir = _planet.ToDirection(p);
            return _planet.Altitude(p) < _groundAltitude(dir) - FallThroughM;
        }

        private void Freeze(Rigidbody body)
        {
            if (body == null)
            {
                return;
            }

            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            _gravity.Unregister(body);
        }

        private void Forget(long id)
        {
            int at = IndexOfAwake(id);
            if (at >= 0)
            {
                _awake.RemoveAt(at);
            }

            if (_byId.TryGetValue(id, out Rigidbody body))
            {
                _gravity.Unregister(body);
                _byId.Remove(id);
            }
        }

        private int IndexOfAwake(long id)
        {
            for (int i = 0; i < _awake.Count; i++)
            {
                if (_awake[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        private void DestroyPiece(int index)
        {
            Rigidbody b = _debris[index].Body;
            _debris.RemoveAt(index);
            if (b != null)
            {
                _gravity.Unregister(b);
                Destroy(b.gameObject);
            }
        }
    }
}
