using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>
    /// A run's weather: vectors per site, ground deposits, and the resolved profile at any point and time.
    /// REQ: docs/design/weather.md.
    /// </summary>
    /// <remarks>
    /// Pre: one instance per run; queries use the run's simulation clock.
    /// Post: results depend only on (seed, planet type, season, regions, terrain, control history, time), so every client
    ///       computes the same weather without network sync.
    /// Side effects: caches per site; integrates deposits forward (recomputes from t = 0 if asked about an earlier time).
    /// </remarks>
    public sealed class WeatherService
    {
        private const int DepositCount = 4;
        // Fill / clear seconds per GroundDeposit (Water, Snow, Sand, Ash); REQ: weather.md#地表累積 (數值暫定).
        private static readonly int[] FillS = { 90, 150, 180, 180 };
        private static readonly int[] ClearS = { 120, 240, 180, 360 };
        private const int CoverDelayPermille = 80;

        private readonly struct SiteKey : IEquatable<SiteKey>
        {
            internal readonly int Region;
            internal readonly string Terrain;
            internal readonly int Flags;

            internal SiteKey(int region, string terrain, bool futureVicinity, bool nearbyAsh, SurfaceResources? resources)
            {
                Region = region;
                Terrain = terrain;
                int flags = (futureVicinity ? 1 : 0) | (nearbyAsh ? 2 : 0);
                if (resources.HasValue)
                {
                    flags |= 4 | ((int)resources.Value << 3);
                }
                Flags = flags;
            }

            public bool Equals(SiteKey other) =>
                Region == other.Region && Flags == other.Flags &&
                string.Equals(Terrain, other.Terrain, StringComparison.Ordinal);

            public override bool Equals(object obj) => obj is SiteKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = Region;
                    h = (h * 397) ^ (Terrain != null ? StringComparer.Ordinal.GetHashCode(Terrain) : 0);
                    h = (h * 397) ^ Flags;
                    return h;
                }
            }
        }

        private sealed class SiteKeyComparer : IEqualityComparer<SiteKey>
        {
            internal static readonly SiteKeyComparer Instance = new SiteKeyComparer();

            public bool Equals(SiteKey x, SiteKey y) => x.Equals(y);

            public int GetHashCode(SiteKey obj) => obj.GetHashCode();
        }

        private sealed class KindSlotCache
        {
            internal bool Valid;
            internal int3 Home;
            internal int Ring;
            internal long FirstSlot;
            internal long LastSlot;
            internal readonly List<WindField.LocalVortexSpec> Specs = new List<WindField.LocalVortexSpec>(256);
        }

        private sealed class VortexSpecCache
        {
            internal readonly KindSlotCache[] Kinds = { new KindSlotCache(), new KindSlotCache(), new KindSlotCache() };
        }

        private sealed class Site
        {
            internal WeatherSite Where;
            internal SurfaceResources? Resources;
            internal ulong WeatherKey;
            internal int OpeningPreset;

            internal void Evaluate(long timeMs, IReadOnlyList<WeatherOverride> overrides, int[] values)
            {
                WeatherField.EvaluateCached(Where, WeatherKey, OpeningPreset, timeMs, overrides, values);
                if (!Resources.HasValue) return;
                var sources = Resources.Value;
                if ((sources & SurfaceResources.Air) == 0)
                {
                    for (int i = 0; i < (int)WeatherAttr.Heat; i++) values[i] = 0;
                }
                else if ((sources & SurfaceResources.Moisture) == 0)
                {
                    values[(int)WeatherAttr.Fog] = 0;
                    values[(int)WeatherAttr.Rain] = 0;
                    values[(int)WeatherAttr.Snow] = 0;
                    values[(int)WeatherAttr.Thunder] = 0;
                }

                for (int i = WeatherTables.BaseCount; i < WeatherField.AttrCount; i++)
                    if (values[i] > 0 && !Supports((WeatherKind)i, sources)) values[i] = 0;
            }
            internal readonly int[] Vector = new int[WeatherField.AttrCount];
            internal long VectorMs = -1;
            internal int OverrideCount = -1;
            internal WeatherState State;
            internal readonly int[] Deposit = new int[DepositCount];
            internal readonly int[] Cover = new int[DepositCount];
            internal long IntegratedS;
            internal readonly WeatherProfile[] Profiles = new WeatherProfile[4];
            internal readonly long[] ProfileMs = { -1, -1, -1, -1 };
        }

        private readonly ulong _seed;
        private readonly float _radiusM;
        private readonly string _planetTypeId;
        private readonly Season? _season;
        private readonly Func<float3, int> _regionAt;
        private readonly Func<int, float3> _regionCenter;
        private readonly Func<float3, string> _terrainAt;
        private readonly WeatherControl _control;
        private readonly Func<float3, bool> _isFutureSettlementVicinity;
        private readonly Func<float3, bool> _nearbyAshSource;
        private readonly Func<float3, SurfaceResources> _resourcesAt;
        private readonly Dictionary<SiteKey, Site> _sites = new Dictionary<SiteKey, Site>(SiteKeyComparer.Instance);
        private float3 _lastDir;
        private long _lastMs = -1;
        private Site _lastSite;
        private readonly int[] _scratch = new int[WeatherField.AttrCount];
        // Vortices per 200 m block of the query point, for one simulation time: fire and debris ask many nearby points
        // per tick, and each list costs a few hundred stream draws.
        private const float VortexBlockM = 200f;
        private readonly Dictionary<int3, List<WindVortex>> _vortices = new Dictionary<int3, List<WindVortex>>();
        private readonly Stack<List<WindVortex>> _vortexListPool = new Stack<List<WindVortex>>();
        private readonly VortexSpecCache _nearSpecCache = new VortexSpecCache();
        private readonly VortexSpecCache _aroundSpecCache = new VortexSpecCache();
        private long _vortexMs = -1;
        private Func<VortexKind, float3, bool> _allowVortex;

        /// <summary>Creates the run's weather.</summary>
        /// <remarks>
        /// Pre: radiusM &gt; 0 (PlanetConfig.Radius); planetTypeId non-empty; regionAt, regionCenter, terrainAt, control
        ///      non-null and deterministic.
        /// Post: no sites cached. Side effects: allocates.
        /// </remarks>
        public WeatherService(ulong seed, float radiusM, string planetTypeId, Season? season, Func<float3, int> regionAt,
            Func<int, float3> regionCenter, Func<float3, string> terrainAt, WeatherControl control,
            Func<float3, bool> isFutureSettlementVicinity = null, Func<float3, bool> nearbyAshSource = null,
            Func<float3, SurfaceResources> resourcesAt = null)
        {
            Contract.Requires(radiusM > 0f, "radiusM must be > 0");
            Contract.Requires(!string.IsNullOrEmpty(planetTypeId), "planetTypeId required");
            Contract.Requires(regionAt != null && regionCenter != null && terrainAt != null && control != null,
                "lookups and control required");
            _seed = seed;
            _radiusM = radiusM;
            _planetTypeId = planetTypeId;
            _season = season;
            _regionAt = regionAt;
            _regionCenter = regionCenter;
            _terrainAt = terrainAt;
            _control = control;
            _isFutureSettlementVicinity = isFutureSettlementVicinity;
            _nearbyAshSource = nearbyAshSource;
            _resourcesAt = resourcesAt;
        }

        /// <summary>The run's weather control (shared cooldown and overrides).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public WeatherControl Control => _control;

        /// <summary>Rule-layer weather at a surface point.</summary>
        /// <remarks>
        /// Pre: direction a unit vector; timeMs &gt;= 0.
        /// Post: see <see cref="WeatherDynamics.Compose"/>; same arguments give the same profile on every client.
        /// Side effects: may integrate deposits and fill caches.
        /// </remarks>
        public WeatherProfile ProfileAt(float3 direction, long timeMs)
        {
            Site site = Refresh(direction, timeMs);
            DayPhase phase = SolarClock.PhaseAt(direction, timeMs, site.Where.TerrainId, _planetTypeId);
            int p = (int)phase;
            if (site.ProfileMs[p] < 0)
            {
                site.Profiles[p] = WeatherDynamics.Compose(site.State, phase, site.Where.Indoor, site.Cover);
                site.ProfileMs[p] = timeMs;
            }

            return site.Profiles[p];
        }

        /// <summary>Effective weather strengths at a surface point (for HUD and presentation).</summary>
        /// <remarks>Pre: direction a unit vector; timeMs &gt;= 0. Post: as resolved. Side effects: as <see cref="ProfileAt"/>.</remarks>
        public WeatherState StateAt(float3 direction, long timeMs) => Refresh(direction, timeMs).State;

        /// <summary>Local day phase at a surface point (fixed only on twilight-planet eternal coasts).</summary>
        /// <remarks>Pre: direction a unit vector; timeMs &gt;= 0. Post: defined phase. Side effects: none.</remarks>
        public DayPhase PhaseAt(float3 direction, long timeMs) =>
            SolarClock.PhaseAt(direction, timeMs, _terrainAt(direction), _planetTypeId);

        /// <summary>Whether <paramref name="kind"/> may appear (and be summoned) at a surface point.</summary>
        /// <remarks>Pre: direction a unit vector; kind exotic. Post: true iff the terrain gives it a nonzero tendency. Side effects: none.</remarks>
        public bool IsNativeExotic(float3 direction, WeatherKind kind)
        {
            Contract.Requires(WeatherProfiles.IsExotic(kind), "kind must be exotic");
            bool futureVicinity = _isFutureSettlementVicinity != null && _isFutureSettlementVicinity(direction);
            string terrain = _terrainAt(direction);
            return _planetTypeId != "cradle_planet" && (_resourcesAt == null || Supports(kind, _resourcesAt(direction))) &&
                WeatherTables.ExoticBias(kind, _planetTypeId, terrain, futureVicinity, HasNearbyAsh(terrain, direction)) > 0;
        }

        /// <summary>Whether a local weather command has the necessary sources before consuming its cooldown.</summary>
        /// <remarks>Pre: direction unit length, kind defined. Post: true only where the command can take effect.
        /// Side effects: none.</remarks>
        public bool CanSummon(float3 direction, WeatherKind kind)
        {
            Contract.Requires(kind >= WeatherKind.Clear && kind <= WeatherKind.Miasma, "invalid weather");
            if (WeatherProfiles.IsExotic(kind)) return IsNativeExotic(direction, kind);
            if (IsIndoor(direction) || _planetTypeId == "cradle_planet") return false;
            if (_resourcesAt == null || kind is WeatherKind.Clear or WeatherKind.Heatwave) return true;
            var resources = _resourcesAt(direction);
            if ((resources & SurfaceResources.Air) == 0) return false;
            return kind is WeatherKind.Gale or WeatherKind.Sandstorm || (resources & SurfaceResources.Moisture) != 0;
        }

        private static bool Supports(WeatherKind kind, SurfaceResources resources)
        {
            if ((resources & SurfaceResources.Air) == 0)
                return kind is WeatherKind.IonStorm or WeatherKind.SolarFlare;
            return kind switch
            {
                WeatherKind.SaltSpray => (resources & SurfaceResources.LiquidWater) != 0,
                WeatherKind.SporeHaze => (resources & SurfaceResources.Moisture) != 0,
                _ => true,
            };
        }

        private bool HasNearbyAsh(string terrain, float3 direction)
        {
            return terrain == "basalt_terrace" && _nearbyAshSource != null && _nearbyAshSource(direction);
        }

        /// <summary>Whether a surface point is inside a room-module dungeon.</summary>
        /// <remarks>Pre: direction a unit vector. Post: as TerrainProfiles. Side effects: none.</remarks>
        public bool IsIndoor(float3 direction) =>
            TerrainProfiles.For(_terrainAt(direction)).Dungeon == DungeonKind.RoomModule;

        /// <summary>Wind heading (tenths of a degree from local east toward north) at a surface point.</summary>
        /// <remarks>
        /// REQ: weather.md#風向. Pre: direction a unit vector; timeMs &gt;= 0.
        /// Post: as <see cref="WindAt"/>'s heading. Side effects: as <see cref="WindAt"/>.
        /// </remarks>
        public int WindHeadingAt(float3 direction, long timeMs) => WindAt(direction, timeMs).HeadingTenths;

        /// <summary>The wind at a surface point: prevailing flow plus the vortices allowed there.</summary>
        /// <remarks>
        /// REQ: weather.md#風向. Pre: direction a unit vector; timeMs &gt;= 0.
        /// Post: as <see cref="WindField.Sample"/> over <see cref="VorticesNear"/>. Same arguments, same sample.
        /// Side effects: caches vortex lists for timeMs (dropped when a different time is asked); may fill site caches.
        /// </remarks>
        public WindSample WindAt(float3 direction, long timeMs) =>
            WindField.Sample(_seed, _radiusM, direction, timeMs, VorticesNear(direction, timeMs));

        /// <summary>Live vortices that can reach a surface point, after the local filters.</summary>
        /// <remarks>
        /// REQ: weather.md#風向 — dust devils only on dry open ground without rain or snow; tornadoes only where the
        /// tornado exotic is in effect; none of either indoors. Eddies and cyclones go anywhere outdoors.
        /// Pre: direction a unit vector; timeMs &gt;= 0.
        /// Post: every vortex that can cover any point within the 200 m block of direction; the list instance is shared
        ///       until a different time is asked (do not modify it). Side effects: as <see cref="WindAt"/>.
        /// </remarks>
        public IReadOnlyList<WindVortex> VorticesNear(float3 direction, long timeMs)
        {
            Contract.Requires(timeMs >= 0, "timeMs must be >= 0");
            if (timeMs != _vortexMs)
            {
                ClearVortexCache();
                _vortexMs = timeMs;
            }

            int3 block = (int3)math.floor(direction * (_radiusM / VortexBlockM));
            if (_vortices.TryGetValue(block, out List<WindVortex> list)) return list;
            list = _vortexListPool.Count > 0 ? _vortexListPool.Pop() : new List<WindVortex>();
            float3 blockCentre = math.normalize(((float3)block + 0.5f) * (VortexBlockM / _radiusM));
            _allowVortex ??= AllowVortex;
            // Reach: half the block diagonal, so every point of the block is covered.
            CollectVortices(_nearSpecCache, blockCentre, timeMs, VortexBlockM * 0.87f, list);
            _vortices[block] = list;
            return list;
        }

        /// <summary>Live, allowed vortices that can reach within <paramref name="reachM"/> of a point (presentation: what is in view).</summary>
        /// <remarks>
        /// Pre: direction a unit vector; timeMs &gt;= 0; reachM &gt;= 0; into non-null.
        /// Post: appends as <see cref="WindField.ActiveVortices"/> with the filters of <see cref="VorticesNear"/>.
        /// Side effects: appends to into; may fill site caches.
        /// </remarks>
        public void VorticesAround(float3 direction, long timeMs, float reachM, List<WindVortex> into)
        {
            Contract.Requires(timeMs >= 0, "timeMs must be >= 0");
            Contract.Requires(reachM >= 0f, "reachM must be >= 0");
            Contract.Requires(into != null, "into required");
            if (timeMs != _vortexMs)
            {
                ClearVortexCache();
                _vortexMs = timeMs;
            }

            _allowVortex ??= AllowVortex;
            CollectVortices(_aroundSpecCache, direction, timeMs, reachM, into);
        }

        private void CollectVortices(VortexSpecCache cache, float3 near, long timeMs, float reachM, List<WindVortex> into)
        {
            int startCount = into.Count;
            for (int kind = 0; kind < 3; kind++)
            {
                KindSlotCache slotCache = cache.Kinds[kind];
                WindField.GetLocalGridParams(kind, _radiusM, near, timeMs, reachM,
                    out int3 home, out int ring, out long firstSlot, out long lastSlot);
                if (!slotCache.Valid || !slotCache.Home.Equals(home) || slotCache.Ring != ring ||
                    slotCache.FirstSlot != firstSlot || slotCache.LastSlot != lastSlot)
                {
                    WindField.CollectLocalSpecs(_seed, _radiusM, kind, home, ring, firstSlot, lastSlot, slotCache.Specs);
                    slotCache.Home = home;
                    slotCache.Ring = ring;
                    slotCache.FirstSlot = firstSlot;
                    slotCache.LastSlot = lastSlot;
                    slotCache.Valid = true;
                }

                WindField.EvaluateLocalSpecs(_radiusM, near, timeMs, reachM, slotCache.Specs, _allowVortex, into, startCount);
            }

            WindField.AppendActiveCyclones(_seed, _radiusM, timeMs, _allowVortex, into, startCount);
        }

        private void ClearVortexCache()
        {
            foreach (List<WindVortex> cached in _vortices.Values)
            {
                cached.Clear();
                _vortexListPool.Push(cached);
            }

            _vortices.Clear();
        }

        /// <summary>Wind heading without vortices at a surface point (what shaders bend toward before adding swirl).</summary>
        /// <remarks>Pre: direction a unit vector; timeMs &gt;= 0. Post: in [0, 3600). Side effects: none.</remarks>
        public int PrevailingHeadingAt(float3 direction, long timeMs) =>
            WindField.PrevailingHeadingTenths(_seed, _radiusM, direction, timeMs);

        private bool AllowVortex(VortexKind kind, float3 center)
        {
            if (_resourcesAt != null && (_resourcesAt(center) & SurfaceResources.Air) == 0) return false;
            if (kind == VortexKind.Cyclone || kind == VortexKind.Eddy) return !IsIndoor(center);
            if (IsIndoor(center)) return false;
            WeatherState state = StateAt(center, _vortexMs);
            if (kind == VortexKind.Tornado) return state.Exotic == WeatherKind.Tornado && state.ExoticStrengthPermille >= 300;
            return DryOpenGround(_terrainAt(center)) && state.RainPermille < 200 && state.SnowPermille < 200;
        }

        private static bool DryOpenGround(string terrain) => terrain is "desert" or "plateau" or "canyon" or "grassland"
            or "rift_valley" or "basalt_terrace" or "granite_domes" or "eternal_day";

        /// <summary>Gust strength 0..1000 at a surface point, scaled by the effective wind there.</summary>
        /// <remarks>
        /// REQ: weather.md#風向. Pre: direction a unit vector; timeMs &gt;= 0.
        /// Post: in [0, StateAt(direction, timeMs).WindPermille]. Side effects: as <see cref="StateAt"/>.
        /// </remarks>
        public int GustAt(float3 direction, long timeMs) =>
            WindField.GustPermille(_seed, _regionAt(direction), timeMs, StateAt(direction, timeMs).WindPermille);

        /// <summary>Region index of a surface point (the weather-control scope).</summary>
        /// <remarks>Pre: direction a unit vector. Post: &gt;= 0. Side effects: none.</remarks>
        public int RegionAt(float3 direction) => _regionAt(direction);

        private Site Refresh(float3 direction, long timeMs)
        {
            Contract.Requires(timeMs >= 0, "timeMs must be >= 0");
            if (_lastSite != null && timeMs == _lastMs && math.all(direction == _lastDir) &&
                _lastSite.OverrideCount == _control.OverridesFor(_lastSite.Where.Region).Count)
            {
                return _lastSite;
            }

            int region = _regionAt(direction);
            string terrain = _terrainAt(direction);
            bool futureVicinity = _isFutureSettlementVicinity != null && _isFutureSettlementVicinity(direction);
            bool nearbyAsh = HasNearbyAsh(terrain, direction);
            SurfaceResources? resources = _resourcesAt != null
                ? _resourcesAt(direction) & (SurfaceResources.Air | SurfaceResources.Moisture | SurfaceResources.LiquidWater)
                : (SurfaceResources?)null;
            var key = new SiteKey(region, terrain, futureVicinity, nearbyAsh, resources);
            if (!_sites.TryGetValue(key, out Site site))
            {
                var where = new WeatherSite(_seed, _planetTypeId, _season, region, _regionCenter(region), terrain, futureVicinity, nearbyAsh);
                ulong weatherKey = WeatherField.ComputeSiteKey(where);
                site = new Site
                {
                    Resources = resources,
                    Where = where,
                    WeatherKey = weatherKey,
                    OpeningPreset = WeatherField.ComputeOpeningPreset(where, weatherKey),
                };
                _sites[key] = site;
            }

            IReadOnlyList<WeatherOverride> overrides = _control.OverridesFor(region);
            // A weather-control request lands within the same tick it was cast, so the cache key includes the pins.
            if (site.VectorMs == timeMs && site.OverrideCount == overrides.Count)
            {
                _lastDir = direction;
                _lastMs = timeMs;
                _lastSite = site;
                return site;
            }
            if (site.OverrideCount != overrides.Count && site.IntegratedS * 1000 > OldestChange(overrides, site.OverrideCount))
            {
                // A pin that starts before the integrated time changes history: recompute deposits from the start.
                site.IntegratedS = 0;
                Array.Clear(site.Deposit, 0, DepositCount);
            }

            bool firstEval = site.VectorMs < 0;
            bool coverChanged = Integrate(site, timeMs, overrides);
            site.Evaluate(timeMs, overrides, site.Vector);
            WeatherState nextState = WeatherDynamics.Resolve(site.Vector);
            bool stateChanged = firstEval || !StateEquals(site.State, nextState);
            site.State = nextState;
            site.VectorMs = timeMs;
            site.OverrideCount = overrides.Count;
            if (stateChanged || coverChanged)
            {
                for (int i = 0; i < site.ProfileMs.Length; i++) site.ProfileMs[i] = -1;
            }
            _lastDir = direction;
            _lastMs = timeMs;
            _lastSite = site;
            return site;
        }

        private static bool StateEquals(in WeatherState a, in WeatherState b) =>
            a.BaseKind == b.BaseKind &&
            a.BaseStrengthPermille == b.BaseStrengthPermille &&
            a.Exotic == b.Exotic &&
            a.ExoticStrengthPermille == b.ExoticStrengthPermille &&
            a.Overcast == b.Overcast &&
            a.RainPermille == b.RainPermille &&
            a.SnowPermille == b.SnowPermille &&
            a.SandPermille == b.SandPermille &&
            a.FogPermille == b.FogPermille &&
            a.ThunderPermille == b.ThunderPermille &&
            a.WindPermille == b.WindPermille &&
            a.AshPermille == b.AshPermille &&
            a.CloudsPermille == b.CloudsPermille;

        private static long OldestChange(IReadOnlyList<WeatherOverride> overrides, int seen)
        {
            long oldest = long.MaxValue;
            for (int i = Math.Max(0, seen); i < overrides.Count; i++) oldest = Math.Min(oldest, overrides[i].StartMs);
            return oldest;
        }

        // REQ: weather.md#地表累積 — 1 s fixed steps in integer permille from t = 0, so a late joiner reproduces the
        // host's deposits exactly instead of receiving them over the network.
        private bool Integrate(Site site, long timeMs, IReadOnlyList<WeatherOverride> overrides)
        {
            if (site.Where.Indoor) return false;
            bool coverChanged = false;
            long target = timeMs / 1000;
            if (target < site.IntegratedS)
            {
                Array.Clear(site.Deposit, 0, DepositCount);
                site.IntegratedS = 0;
                coverChanged = true;
            }

            for (long s = site.IntegratedS + 1; s <= target; s++)
            {
                site.Evaluate(s * 1000, overrides, _scratch);
                int wind = WeatherDynamics.Effective(_scratch, (int)WeatherAttr.Wind);
                Step(site.Deposit, (int)GroundDeposit.Water, WeatherDynamics.Effective(_scratch, (int)WeatherAttr.Rain), 1000);
                int snow = WeatherDynamics.Effective(_scratch, (int)WeatherAttr.Snow);
                // Snow keeps piling while it falls (capacity 1000), unlike rain/sand/ash which settle at their intensity.
                Step(site.Deposit, (int)GroundDeposit.Snow, snow, 1000, snow > 0 ? 1000 : 0);
                int windClear = 1000 + 4 * wind;
                Step(site.Deposit, (int)GroundDeposit.Sand, WeatherDynamics.Effective(_scratch, (int)WeatherAttr.Sand), windClear);
                Step(site.Deposit, (int)GroundDeposit.Ash, WeatherDynamics.Effective(_scratch, (int)WeatherKind.VolcanicAsh), windClear);
            }

            site.IntegratedS = math.max(site.IntegratedS, target);
            for (int i = 0; i < DepositCount; i++)
            {
                int nextCover = math.max(0, (site.Deposit[i] - CoverDelayPermille) * 1000 / (1000 - CoverDelayPermille));
                if (site.Cover[i] != nextCover)
                {
                    site.Cover[i] = nextCover;
                    coverChanged = true;
                }
            }

            return coverChanged;
        }

        private static void Step(int[] deposit, int index, int input, int clearSpeedPermille, int capacity = -1)
        {
            int x = deposit[index];
            int cap = capacity >= 0 ? capacity : input;
            if (input > 0)
            {
                long num = (long)(cap - x) * input;
                long den = (long)FillS[index] * 1000;
                // Round away from zero so a small but nonzero input still moves the deposit every second.
                long delta = num >= 0 ? (num + den - 1) / den : (num - den + 1) / den;
                x += (int)delta;
            }
            else if (x > 0)
            {
                long den = (long)ClearS[index] * 1000;
                x -= (int)(((long)x * clearSpeedPermille + den - 1) / den);
            }

            deposit[index] = math.clamp(x, 0, 1000);
        }
    }
}
