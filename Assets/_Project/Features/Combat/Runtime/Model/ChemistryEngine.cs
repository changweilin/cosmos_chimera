using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.Combat
{
    /// <summary>Land surface left after Earth consumes a puddle.</summary>
    /// <remarks>Pre: created by ChemistryEngine. Post: immutable snapshot. Side effects: none.</remarks>
    public readonly struct MudPatch
    {
        internal MudPatch(WaterPuddle footprint, long expiresAtMs, bool frozen)
        {
            Footprint = footprint;
            ExpiresAtMs = expiresAtMs;
            Frozen = frozen;
        }

        /// <summary>Original puddle providing the center and radius.</summary>
        /// <remarks>Pre: none. Post: unchanged geometry. Side effects: none.</remarks>
        public WaterPuddle Footprint { get; }

        /// <summary>Exclusive expiry of the current surface.</summary>
        /// <remarks>Pre: none. Post: nonnegative combat time. Side effects: none.</remarks>
        public long ExpiresAtMs { get; }

        /// <summary>Frozen soil is firm and no longer slows movement.</summary>
        /// <remarks>Pre: none. Post: true after an ice hit. Side effects: none.</remarks>
        public bool Frozen { get; }
    }

    /// <summary>
    /// Temporary walkable ice disc spawned when an Ice move freezes sea water or a water puddle.
    /// REQ: docs/design/destructibles.md#進階元素環境互動.
    /// </summary>
    /// <remarks>Pre: created by ChemistryEngine. Post: immutable snapshot. Side effects: none.</remarks>
    public readonly struct IceBridge
    {
        internal IceBridge(float3 centerDirection, float radiusM, long expiresAtMs)
        {
            CenterDirection = centerDirection;
            RadiusM = radiusM;
            ExpiresAtMs = expiresAtMs;
        }

        /// <summary>Unit sphere direction at the ice disc center.</summary>
        /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
        public float3 CenterDirection { get; }

        /// <summary>Surface radius of the ice disc in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>CombatTime (ms) when the ice melts naturally.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long ExpiresAtMs { get; }
    }

    /// <summary>
    /// Thermal or wind updraft emitted by burning grass-type fires, wind gusts, or tornadoes for jump/glide lift.
    /// REQ: docs/design/destructibles.md#進階元素環境互動.
    /// </summary>
    /// <remarks>Pre: created by ChemistryEngine. Post: immutable snapshot. Side effects: none.</remarks>
    public readonly struct UpdraftZone
    {
        internal UpdraftZone(long objectId, float3 centerDirection, float radiusM, long expiresAtMs)
        {
            ObjectId = objectId;
            CenterDirection = centerDirection;
            RadiusM = radiusM;
            ExpiresAtMs = expiresAtMs;
        }

        /// <summary>Source id backing this updraft (object id, or negative id for wind/tornado updrafts).</summary>
        /// <remarks>Pre: none. Post: valid id. Side effects: none.</remarks>
        public long ObjectId { get; }

        /// <summary>Unit sphere direction at the updraft center.</summary>
        /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
        public float3 CenterDirection { get; }

        /// <summary>Surface radius of the updraft in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>CombatTime (ms) when the updraft (including linger) expires.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long ExpiresAtMs { get; }
    }

    /// <summary>
    /// Temporary conductive water puddle spawned on land when Water moves strike ground.
    /// REQ: docs/design/elemental-interactions.md#1.
    /// </summary>
    /// <remarks>Pre: created by ChemistryEngine. Post: immutable snapshot. Side effects: none.</remarks>
    public readonly struct WaterPuddle
    {
        internal WaterPuddle(float3 centerDirection, float radiusM, long expiresAtMs)
        {
            CenterDirection = centerDirection;
            RadiusM = radiusM;
            ExpiresAtMs = expiresAtMs;
        }

        /// <summary>Unit sphere direction at the puddle center.</summary>
        /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
        public float3 CenterDirection { get; }

        /// <summary>Surface radius of the puddle in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>CombatTime (ms) when the puddle dries up.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long ExpiresAtMs { get; }
    }

    /// <summary>
    /// Active steam cloud formed when Fire and Water extinguish/evaporate.
    /// REQ: docs/design/status-ailments.md#3.
    /// </summary>
    /// <remarks>Pre: created by ChemistryEngine. Post: immutable snapshot. Side effects: none.</remarks>
    public readonly struct SteamCloud
    {
        internal SteamCloud(float3 centerDirection, float radiusM, long expiresAtMs)
        {
            CenterDirection = centerDirection;
            RadiusM = radiusM;
            ExpiresAtMs = expiresAtMs;
        }

        /// <summary>Unit sphere direction at the steam cloud center.</summary>
        /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
        public float3 CenterDirection { get; }

        /// <summary>Surface radius of the steam cloud in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>CombatTime (ms) when the steam cloud dissipates.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long ExpiresAtMs { get; }
    }

    /// <summary>
    /// Transient thunder conduction arc emitted during a single tick for presentation.
    /// REQ: docs/design/elemental-interactions.md#1.
    /// </summary>
    /// <remarks>Pre: created by ChemistryEngine. Post: immutable snapshot. Side effects: none.</remarks>
    public readonly struct ConductionArc
    {
        internal ConductionArc(float3 from, float3 to, int hop, long emittedAtMs = 0)
        {
            From = from;
            To = to;
            Hop = hop;
            EmittedAtMs = emittedAtMs;
        }

        /// <summary>World-space start position.</summary>
        /// <remarks>Pre: none. Post: finite vector. Side effects: none.</remarks>
        public float3 From { get; }

        /// <summary>World-space end position.</summary>
        /// <remarks>Pre: none. Post: finite vector. Side effects: none.</remarks>
        public float3 To { get; }

        /// <summary>BFS hop depth (&gt;= 1).</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int Hop { get; }

        /// <summary>CombatTime (ms) when this arc was emitted.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long EmittedAtMs { get; }
    }

    /// <summary>
    /// Transient light refraction beam emitted when Light strikes crystal, glass, or ice.
    /// REQ: docs/design/elemental-interactions.md#1.
    /// </summary>
    /// <remarks>Pre: created by ChemistryEngine. Post: immutable snapshot. Side effects: none.</remarks>
    public readonly struct RefractionBeam
    {
        internal RefractionBeam(float3 from, float3 to, Element element, long emittedAtMs = 0)
        {
            From = from;
            To = to;
            Element = element;
            EmittedAtMs = emittedAtMs;
        }

        /// <summary>World-space origin of the refracted beam.</summary>
        /// <remarks>Pre: none. Post: finite vector. Side effects: none.</remarks>
        public float3 From { get; }

        /// <summary>World-space target of the refracted beam.</summary>
        /// <remarks>Pre: none. Post: finite vector. Side effects: none.</remarks>
        public float3 To { get; }

        /// <summary>Beam element.</summary>
        /// <remarks>Pre: none. Post: defined Element. Side effects: none.</remarks>
        public Element Element { get; }

        /// <summary>CombatTime (ms) when this beam was emitted.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long EmittedAtMs { get; }
    }

    /// <summary>
    /// Transient burst point emitted on elemental environmental reactions (spore blast, shatter splash, overgrowth, shadow pulse).
    /// REQ: docs/design/elemental-interactions.md#1.
    /// </summary>
    /// <remarks>Pre: created by ChemistryEngine. Post: immutable snapshot. Side effects: none.</remarks>
    public readonly struct ReactionBurstPoint
    {
        internal ReactionBurstPoint(float3 position, Element element, AilmentReactionKind reaction, float radiusM, long emittedAtMs = 0)
        {
            Position = position;
            Element = element;
            Reaction = reaction;
            RadiusM = radiusM;
            EmittedAtMs = emittedAtMs;
        }

        /// <summary>World-space burst center.</summary>
        /// <remarks>Pre: none. Post: finite vector. Side effects: none.</remarks>
        public float3 Position { get; }

        /// <summary>Primary element color driver.</summary>
        /// <remarks>Pre: none. Post: defined Element. Side effects: none.</remarks>
        public Element Element { get; }

        /// <summary>Associated ailment reaction, or None for pure environmental bursts.</summary>
        /// <remarks>Pre: none. Post: defined AilmentReactionKind. Side effects: none.</remarks>
        public AilmentReactionKind Reaction { get; }

        /// <summary>Visual radius in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>CombatTime (ms) when this burst was emitted.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long EmittedAtMs { get; }
    }

    /// <summary>
    /// Pure deterministic rule-layer storage for 10-element environmental chemistry states (ice bridges, updrafts,
    /// water puddles, steam clouds, and per-tick conduction/refraction/reaction bursts).
    /// REQ: docs/design/destructibles.md#進階元素環境互動, docs/design/elemental-interactions.md.
    /// </summary>
    /// <remarks>
    /// Pre: single-owner host simulation; timestamps monotonic in CombatTime.
    /// Post: deterministic and allocation-light across ticks.
    /// Side effects: mutates internal lists only.
    /// </remarks>
    public sealed class ChemistryEngine
    {
        private readonly List<IceBridge> _iceBridges = new List<IceBridge>(16);
        private readonly List<UpdraftZone> _updrafts = new List<UpdraftZone>(32);
        private readonly List<MudPatch> _mud = new List<MudPatch>(16);
        internal IReadOnlyList<MudPatch> Mud => _mud;
        private readonly List<WaterPuddle> _puddles = new List<WaterPuddle>(16);
        private readonly List<SteamCloud> _steamClouds = new List<SteamCloud>(16);
        private readonly List<ConductionArc> _conductionArcs = new List<ConductionArc>(24);
        private readonly List<RefractionBeam> _refractionBeams = new List<RefractionBeam>(8);
        private readonly List<ReactionBurstPoint> _reactionBursts = new List<ReactionBurstPoint>(16);

        /// <summary>Currently active walkable ice bridges.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<IceBridge> ActiveIceBridges => _iceBridges;

        /// <summary>Currently active thermal/wind updraft zones.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<UpdraftZone> ActiveUpdrafts => _updrafts;

        /// <summary>Currently active conductive water puddles.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<WaterPuddle> ActiveWaterPuddles => _puddles;

        /// <summary>Currently active steam clouds.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<SteamCloud> ActiveSteamClouds => _steamClouds;

        /// <summary>Transient thunder conduction arcs emitted since the last clear.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<ConductionArc> ActiveConductionArcs => _conductionArcs;

        /// <summary>Transient light refraction beams emitted since the last clear.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<RefractionBeam> ActiveRefractionBeams => _refractionBeams;

        /// <summary>Transient elemental reaction burst points emitted since the last clear.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<ReactionBurstPoint> ActiveReactionBursts => _reactionBursts;

        /// <summary>Spawns or refreshes an ice bridge on sea water or a puddle at <paramref name="centerDirection"/>.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; centerDirection unit length; radiusM &gt; 0; expiresAtMs &gt;= 0.
        /// Post: an ice bridge covers centerDirection until at least expiresAtMs.
        /// Side effects: adds or updates an entry in ActiveIceBridges.
        /// </remarks>
        public void TryFreezeWater(in PlanetConfig planet, float3 centerDirection, float radiusM, long expiresAtMs)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.abs(math.lengthsq(centerDirection) - 1f) <= 2e-3f,
                "centerDirection must be unit length");
            Contract.Requires(radiusM > 0f && math.isfinite(radiusM), "radiusM must be > 0");
            Contract.Requires(expiresAtMs >= 0, "expiresAtMs must be >= 0");

            float3 dir = math.normalize(centerDirection);
            for (int i = 0; i < _iceBridges.Count; i++)
            {
                IceBridge existing = _iceBridges[i];
                if (SurfaceDistM(planet, existing.CenterDirection, dir) <= radiusM * 0.5f)
                {
                    long nextExp = expiresAtMs > existing.ExpiresAtMs ? expiresAtMs : existing.ExpiresAtMs;
                    _iceBridges[i] = new IceBridge(existing.CenterDirection, math.max(existing.RadiusM, radiusM), nextExp);
                    return;
                }
            }

            _iceBridges.Add(new IceBridge(dir, radiusM, expiresAtMs));
        }

        /// <summary>True when <paramref name="direction"/> stands on a non-expired ice bridge at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; direction unit length; nowMs &gt;= 0.
        /// Post: true iff an ice bridge with nowMs &lt; ExpiresAtMs covers direction.
        /// Side effects: none (pure query).
        /// </remarks>
        public bool IsOnIceBridge(in PlanetConfig planet, float3 direction, long nowMs)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.abs(math.lengthsq(direction) - 1f) <= 2e-3f, "direction must be unit length");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");

            float3 dir = math.normalize(direction);
            for (int i = 0; i < _iceBridges.Count; i++)
            {
                IceBridge b = _iceBridges[i];
                if (nowMs < b.ExpiresAtMs && SurfaceDistM(planet, b.CenterDirection, dir) <= b.RadiusM)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Melts all ice bridges overlapping (<paramref name="centerDirection"/>, <paramref name="radiusM"/>).</summary>
        /// <remarks>
        /// Pre: planet.IsValid; centerDirection unit length; radiusM &gt; 0.
        /// Post: overlapping bridges removed; returns count removed.
        /// Side effects: mutates ActiveIceBridges.
        /// </remarks>
        public int MeltIceBridgesAt(in PlanetConfig planet, float3 centerDirection, float radiusM)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.abs(math.lengthsq(centerDirection) - 1f) <= 2e-3f,
                "centerDirection must be unit length");
            Contract.Requires(radiusM > 0f && math.isfinite(radiusM), "radiusM must be > 0");

            float3 dir = math.normalize(centerDirection);
            int removed = 0;
            for (int i = _iceBridges.Count - 1; i >= 0; i--)
            {
                IceBridge b = _iceBridges[i];
                if (SurfaceDistM(planet, b.CenterDirection, dir) <= b.RadiusM + radiusM)
                {
                    _iceBridges.RemoveAt(i);
                    removed++;
                }
            }

            return removed;
        }

        /// <summary>Spawns or refreshes a water puddle on land at <paramref name="centerDirection"/>.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; centerDirection unit length; radiusM &gt; 0; expiresAtMs &gt;= 0.
        /// Post: a water puddle covers centerDirection until at least expiresAtMs.
        /// Side effects: mutates ActiveWaterPuddles.
        /// </remarks>
        public void TrySpawnPuddle(in PlanetConfig planet, float3 centerDirection, float radiusM, long expiresAtMs)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.abs(math.lengthsq(centerDirection) - 1f) <= 2e-3f,
                "centerDirection must be unit length");
            Contract.Requires(radiusM > 0f && math.isfinite(radiusM), "radiusM must be > 0");
            Contract.Requires(expiresAtMs >= 0, "expiresAtMs must be >= 0");

            float3 dir = math.normalize(centerDirection);
            for (int i = 0; i < _puddles.Count; i++)
            {
                WaterPuddle existing = _puddles[i];
                if (SurfaceDistM(planet, existing.CenterDirection, dir) <= radiusM * 0.6f)
                {
                    long nextExp = expiresAtMs > existing.ExpiresAtMs ? expiresAtMs : existing.ExpiresAtMs;
                    _puddles[i] = new WaterPuddle(existing.CenterDirection, math.max(existing.RadiusM, radiusM), nextExp);
                    return;
                }
            }

            _puddles.Add(new WaterPuddle(dir, radiusM, expiresAtMs));
        }

        /// <summary>True when <paramref name="direction"/> touches a non-expired water puddle at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; direction unit length; nowMs &gt;= 0.
        /// Post: true iff a puddle with nowMs &lt; ExpiresAtMs covers direction.
        /// Side effects: none (pure query).
        /// </remarks>
        public bool IsOnPuddle(in PlanetConfig planet, float3 direction, long nowMs)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.abs(math.lengthsq(direction) - 1f) <= 2e-3f, "direction must be unit length");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");

            float3 dir = math.normalize(direction);
            for (int i = 0; i < _puddles.Count; i++)
            {
                WaterPuddle p = _puddles[i];
                if (nowMs < p.ExpiresAtMs && SurfaceDistM(planet, p.CenterDirection, dir) <= p.RadiusM)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Evaporates water puddles overlapping (<paramref name="centerDirection"/>, <paramref name="radiusM"/>).</summary>
        /// <remarks>
        /// Pre: planet.IsValid; centerDirection unit length; radiusM &gt; 0.
        /// Post: overlapping puddles removed; returns count removed.
        /// Side effects: mutates ActiveWaterPuddles.
        /// </remarks>
        public int EvaporatePuddlesAt(in PlanetConfig planet, float3 centerDirection, float radiusM)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.abs(math.lengthsq(centerDirection) - 1f) <= 2e-3f,
                "centerDirection must be unit length");
            Contract.Requires(radiusM > 0f && math.isfinite(radiusM), "radiusM must be > 0");

            float3 dir = math.normalize(centerDirection);
            int removed = 0;
            for (int i = _puddles.Count - 1; i >= 0; i--)
            {
                WaterPuddle p = _puddles[i];
                if (SurfaceDistM(planet, p.CenterDirection, dir) <= p.RadiusM + radiusM)
                {
                    _puddles.RemoveAt(i);
                    removed++;
                }
            }

            return removed;
        }

        /// <summary>Freezes overlapping water puddles into ice bridges.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; centerDirection unit length; radiusM &gt; 0; expiresAtMs &gt;= 0.
        /// Post: overlapping puddles are converted to IceBridges; returns count frozen.
        /// Side effects: mutates ActiveWaterPuddles and ActiveIceBridges.
        /// </remarks>
        public int FreezePuddlesAt(in PlanetConfig planet, float3 centerDirection, float radiusM, long expiresAtMs)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.abs(math.lengthsq(centerDirection) - 1f) <= 2e-3f,
                "centerDirection must be unit length");
            Contract.Requires(radiusM > 0f && math.isfinite(radiusM), "radiusM must be > 0");
            Contract.Requires(expiresAtMs >= 0, "expiresAtMs must be >= 0");

            float3 dir = math.normalize(centerDirection);
            int converted = 0;
            for (int i = _puddles.Count - 1; i >= 0; i--)
            {
                WaterPuddle p = _puddles[i];
                if (SurfaceDistM(planet, p.CenterDirection, dir) <= p.RadiusM + radiusM)
                {
                    _puddles.RemoveAt(i);
                    TryFreezeWater(planet, p.CenterDirection, p.RadiusM, expiresAtMs);
                    converted++;
                }
            }

            return converted;
        }

        internal void MuddyPuddles(in PlanetConfig planet, float3 dir, float radiusM, long nowMs)
        {
            for (int i = _puddles.Count - 1; i >= 0; i--)
            {
                WaterPuddle p = _puddles[i];
                if (nowMs >= p.ExpiresAtMs || SurfaceDistM(planet, p.CenterDirection, dir) > p.RadiusM + radiusM) continue;
                _puddles.RemoveAt(i);
                _mud.Add(new MudPatch(p, p.ExpiresAtMs, false));
            }
        }

        internal void FreezeMud(in PlanetConfig planet, float3 dir, float radiusM, long nowMs, long expiresAtMs)
        {
            for (int i = 0; i < _mud.Count; i++)
            {
                MudPatch patch = _mud[i];
                WaterPuddle p = patch.Footprint;
                if (patch.Frozen || nowMs >= patch.ExpiresAtMs ||
                    SurfaceDistM(planet, p.CenterDirection, dir) > p.RadiusM + radiusM) continue;
                _mud[i] = new MudPatch(p, expiresAtMs, true);
            }
        }

        internal bool OnMud(in PlanetConfig planet, float3 dir, long nowMs)
        {
            for (int i = 0; i < _mud.Count; i++)
            {
                MudPatch patch = _mud[i];
                WaterPuddle p = patch.Footprint;
                if (!patch.Frozen && nowMs < patch.ExpiresAtMs &&
                    SurfaceDistM(planet, p.CenterDirection, dir) <= p.RadiusM) return true;
            }

            return false;
        }

        /// <summary>Creates or refreshes a thermal/wind updraft zone.</summary>
        /// <remarks>
        /// Pre: centerDirection unit length; radiusM &gt; 0; expiresAtMs &gt;= 0.
        /// Post: updraft for objectId exists until at least expiresAtMs.
        /// Side effects: mutates ActiveUpdrafts.
        /// </remarks>
        public void RefreshUpdraft(long objectId, float3 centerDirection, float radiusM, long expiresAtMs)
        {
            Contract.Requires(math.abs(math.lengthsq(centerDirection) - 1f) <= 2e-3f,
                "centerDirection must be unit length");
            Contract.Requires(radiusM > 0f && math.isfinite(radiusM), "radiusM must be > 0");
            Contract.Requires(expiresAtMs >= 0, "expiresAtMs must be >= 0");

            float3 dir = math.normalize(centerDirection);
            for (int i = 0; i < _updrafts.Count; i++)
            {
                if (_updrafts[i].ObjectId == objectId)
                {
                    long nextExp = expiresAtMs > _updrafts[i].ExpiresAtMs ? expiresAtMs : _updrafts[i].ExpiresAtMs;
                    _updrafts[i] = new UpdraftZone(objectId, dir, math.max(_updrafts[i].RadiusM, radiusM), nextExp);
                    return;
                }
            }

            _updrafts.Add(new UpdraftZone(objectId, dir, radiusM, expiresAtMs));
        }

        /// <summary>Samples thermal updraft lift strength (0..1000) at <paramref name="position"/>.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; position finite; nowMs &gt;= 0.
        /// Post: 1000 inside any active updraft (nowMs &lt; ExpiresAtMs), else 0.
        /// Side effects: none (pure query).
        /// </remarks>
        public int SampleUpdraftPermille(in PlanetConfig planet, float3 position, long nowMs)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.all(math.isfinite(position)), "position must be finite");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");

            float3 dir = planet.ToDirection(position);
            for (int i = 0; i < _updrafts.Count; i++)
            {
                UpdraftZone z = _updrafts[i];
                if (nowMs < z.ExpiresAtMs && SurfaceDistM(planet, z.CenterDirection, dir) <= z.RadiusM)
                {
                    return 1000;
                }
            }

            return 0;
        }

        /// <summary>Adds a steam cloud at <paramref name="centerDirection"/>.</summary>
        /// <remarks>
        /// Pre: centerDirection unit length; radiusM &gt; 0; expiresAtMs &gt;= 0.
        /// Post: steam cloud appended to ActiveSteamClouds.
        /// Side effects: mutates ActiveSteamClouds.
        /// </remarks>
        public void AddSteamCloud(float3 centerDirection, float radiusM, long expiresAtMs)
        {
            Contract.Requires(math.abs(math.lengthsq(centerDirection) - 1f) <= 2e-3f,
                "centerDirection must be unit length");
            Contract.Requires(radiusM > 0f && math.isfinite(radiusM), "radiusM must be > 0");
            Contract.Requires(expiresAtMs >= 0, "expiresAtMs must be >= 0");
            _steamClouds.Add(new SteamCloud(math.normalize(centerDirection), radiusM, expiresAtMs));
        }

        /// <summary>True when <paramref name="direction"/> lies inside an active steam cloud at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; direction unit length; nowMs &gt;= 0.
        /// Post: true iff a steam cloud covers direction.
        /// Side effects: none (pure query).
        /// </remarks>
        public bool IsInSteam(in PlanetConfig planet, float3 direction, long nowMs)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.abs(math.lengthsq(direction) - 1f) <= 2e-3f, "direction must be unit length");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");

            float3 dir = math.normalize(direction);
            for (int i = 0; i < _steamClouds.Count; i++)
            {
                SteamCloud c = _steamClouds[i];
                if (nowMs < c.ExpiresAtMs && SurfaceDistM(planet, c.CenterDirection, dir) <= c.RadiusM)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Disperses all steam clouds overlapping (<paramref name="centerDirection"/>, <paramref name="radiusM"/>).</summary>
        /// <remarks>
        /// Pre: planet.IsValid; centerDirection unit length; radiusM &gt; 0.
        /// Post: overlapping steam clouds removed; returns count removed.
        /// Side effects: mutates ActiveSteamClouds.
        /// </remarks>
        public int DisperseSteamAt(in PlanetConfig planet, float3 centerDirection, float radiusM)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.abs(math.lengthsq(centerDirection) - 1f) <= 2e-3f,
                "centerDirection must be unit length");
            Contract.Requires(radiusM > 0f && math.isfinite(radiusM), "radiusM must be > 0");

            float3 dir = math.normalize(centerDirection);
            int removed = 0;
            for (int i = _steamClouds.Count - 1; i >= 0; i--)
            {
                SteamCloud c = _steamClouds[i];
                if (SurfaceDistM(planet, c.CenterDirection, dir) <= c.RadiusM + radiusM)
                {
                    _steamClouds.RemoveAt(i);
                    removed++;
                }
            }

            return removed;
        }

        /// <summary>Records a transient thunder conduction arc for presentation.</summary>
        /// <remarks>Pre: from and to finite; hop &gt;= 1; emittedAtMs &gt;= 0. Post: appended to ActiveConductionArcs. Side effects: mutates list.</remarks>
        public void RecordConductionArc(float3 from, float3 to, int hop, long emittedAtMs = 0)
        {
            Contract.Requires(math.all(math.isfinite(from)) && math.all(math.isfinite(to)), "positions must be finite");
            Contract.Requires(hop >= 1, "hop must be >= 1");
            Contract.Requires(emittedAtMs >= 0, "emittedAtMs must be >= 0");
            _conductionArcs.Add(new ConductionArc(from, to, hop, emittedAtMs));
        }

        /// <summary>Records a transient light refraction beam for presentation.</summary>
        /// <remarks>Pre: from and to finite; element defined; emittedAtMs &gt;= 0. Post: appended to ActiveRefractionBeams. Side effects: mutates list.</remarks>
        public void RecordRefractionBeam(float3 from, float3 to, Element element, long emittedAtMs = 0)
        {
            Contract.Requires(math.all(math.isfinite(from)) && math.all(math.isfinite(to)), "positions must be finite");
            Contract.Requires(element >= Element.Metal && element <= Element.Shadow, "undefined Element");
            Contract.Requires(emittedAtMs >= 0, "emittedAtMs must be >= 0");
            _refractionBeams.Add(new RefractionBeam(from, to, element, emittedAtMs));
        }

        /// <summary>Records a transient environmental/reaction burst for presentation.</summary>
        /// <remarks>Pre: position finite; radiusM &gt; 0; emittedAtMs &gt;= 0. Post: appended to ActiveReactionBursts. Side effects: mutates list.</remarks>
        public void RecordBurst(float3 position, Element element, AilmentReactionKind reaction, float radiusM, long emittedAtMs = 0)
        {
            Contract.Requires(math.all(math.isfinite(position)), "position must be finite");
            Contract.Requires(radiusM > 0f && math.isfinite(radiusM), "radiusM must be > 0");
            Contract.Requires(emittedAtMs >= 0, "emittedAtMs must be >= 0");
            _reactionBursts.Add(new ReactionBurstPoint(position, element, reaction, radiusM, emittedAtMs));
        }

        /// <summary>Clears per-tick transient arc, beam, and burst lists.</summary>
        /// <remarks>Pre: none. Post: transient lists empty. Side effects: clears transient lists.</remarks>
        public void ClearTransientEffects()
        {
            _conductionArcs.Clear();
            _refractionBeams.Clear();
            _reactionBursts.Clear();
        }

        /// <summary>Prunes expired ice bridges, updraft zones, water puddles, and steam clouds at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: nowMs &gt;= 0.
        /// Post: every remaining bridge, updraft, puddle, mud patch and steam cloud has ExpiresAtMs &gt; nowMs.
        /// Side effects: mutates internal lists.
        /// </remarks>
        public void PruneExpired(long nowMs)
        {
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            for (int i = _iceBridges.Count - 1; i >= 0; i--)
            {
                if (nowMs >= _iceBridges[i].ExpiresAtMs)
                {
                    _iceBridges.RemoveAt(i);
                }
            }

            for (int i = _updrafts.Count - 1; i >= 0; i--)
            {
                if (nowMs >= _updrafts[i].ExpiresAtMs)
                {
                    _updrafts.RemoveAt(i);
                }
            }

            for (int i = _mud.Count - 1; i >= 0; i--)
            {
                if (nowMs >= _mud[i].ExpiresAtMs) _mud.RemoveAt(i);
            }

            for (int i = _puddles.Count - 1; i >= 0; i--)
            {
                if (nowMs >= _puddles[i].ExpiresAtMs)
                {
                    _puddles.RemoveAt(i);
                }
            }

            for (int i = _steamClouds.Count - 1; i >= 0; i--)
            {
                if (nowMs >= _steamClouds[i].ExpiresAtMs)
                {
                    _steamClouds.RemoveAt(i);
                }
            }

            for (int i = _conductionArcs.Count - 1; i >= 0; i--)
            {
                if (nowMs > _conductionArcs[i].EmittedAtMs)
                {
                    _conductionArcs.RemoveAt(i);
                }
            }

            for (int i = _refractionBeams.Count - 1; i >= 0; i--)
            {
                if (nowMs > _refractionBeams[i].EmittedAtMs)
                {
                    _refractionBeams.RemoveAt(i);
                }
            }

            for (int i = _reactionBursts.Count - 1; i >= 0; i--)
            {
                if (nowMs > _reactionBursts[i].EmittedAtMs)
                {
                    _reactionBursts.RemoveAt(i);
                }
            }
        }

        private static float SurfaceDistM(in PlanetConfig planet, float3 dirA, float3 dirB)
        {
            float angle = math.atan2(math.length(math.cross(dirA, dirB)), math.dot(dirA, dirB));
            return angle * planet.Radius;
        }
    }
}
