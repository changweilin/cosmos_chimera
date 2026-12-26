using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.WorldGen
{
    /// <summary>Surface state of a zone inside the <c>volcano</c> single-rim dungeon arena (P3-52).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum VolcanoTileState
    {
        /// <summary>Cooled ridge or safe basalt rim walkable with no direct lava hazard.</summary>
        CoolRidge = 0,

        /// <summary>Glowing crack telegraphing imminent local eruption.</summary>
        TremorCrack = 1,

        /// <summary>Active lava flow applying direct heat damage/hazard.</summary>
        ActiveLava = 2,

        /// <summary>Temporarily cooled thin crust over lava (created by water/ice; breakable by heavy hits).</summary>
        CoolingCrust = 3,

        /// <summary>Steam vent produced during water/ice cooling of active lava.</summary>
        SteamVent = 4,
    }

    /// <summary>Immutable zone descriptor for the <c>volcano</c> safe-zone adjacency graph.</summary>
    /// <remarks>
    /// Pre: zoneIndex in 0..63; neighborsMask must not include invalid indices outside the arena mask.
    /// Post: immutable value capturing adjacency and cool-ridge baseline.
    /// Side effects: none.
    /// </remarks>
    public readonly struct VolcanoZoneNode
    {
        /// <summary>Creates a volcano arena zone node.</summary>
        /// <remarks>
        /// Pre: <paramref name="zoneIndex"/> in 0..63.
        /// Post: immutable zone node.
        /// Side effects: none.
        /// </remarks>
        public VolcanoZoneNode(int zoneIndex, bool isCoolRidge, ulong neighborsMask)
        {
            Contract.Requires(zoneIndex >= 0 && zoneIndex < 64, "zoneIndex must be in 0..63");
            ZoneIndex = zoneIndex;
            IsCoolRidge = isCoolRidge;
            NeighborsMask = neighborsMask;
        }

        /// <summary>Zero-based zone index corresponding to bit <c>1UL &lt;&lt; ZoneIndex</c>.</summary>
        /// <remarks>Pre: none. Post: 0..63. Side effects: none.</remarks>
        public int ZoneIndex { get; }

        /// <summary>True when this zone is a natural cooled ridge along the C-shaped crater rim.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsCoolRidge { get; }

        /// <summary>Bitmask of adjacent zones reachable in one movement step.</summary>
        /// <remarks>Pre: none. Post: 64-bit mask. Side effects: none.</remarks>
        public ulong NeighborsMask { get; }

        /// <summary>Single-bit mask representing this zone.</summary>
        /// <remarks>Pre: none. Post: non-zero single-bit mask. Side effects: none.</remarks>
        public ulong ZoneBit => 1UL << ZoneIndex;
    }

    /// <summary>Deterministic state snapshot of the <c>volcano</c> dungeon arena (P3-52).</summary>
    /// <remarks>Pre: produced by <see cref="VolcanoDungeonStateMachine.GetSnapshot"/>. Post: immutable snapshot. Side effects: none.</remarks>
    public readonly struct VolcanoSnapshot
    {
        /// <summary>Creates a volcano snapshot.</summary>
        /// <remarks>
        /// Pre: phase defined; activeCrustCount &gt;= 0.
        /// Post: immutable snapshot.
        /// Side effects: none.
        /// </remarks>
        public VolcanoSnapshot(
            HazardCyclePhase phase,
            ulong safeZoneMask,
            ulong activeLavaMask,
            ulong coolingCrustMask,
            ulong steamVentMask,
            int activeCrustCount,
            bool isCShapeSingleRim)
        {
            Contract.Requires(Enum.IsDefined(typeof(HazardCyclePhase), phase), "phase must be defined");
            Contract.Requires(activeCrustCount >= 0, "activeCrustCount must be >= 0");
            Phase = phase;
            SafeZoneMask = safeZoneMask;
            ActiveLavaMask = activeLavaMask;
            CoolingCrustMask = coolingCrustMask;
            SteamVentMask = steamVentMask;
            ActiveCrustCount = activeCrustCount;
            IsCShapeSingleRim = isCShapeSingleRim;
        }

        /// <summary>Current eruption cycle phase aligned with P3-51.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HazardCyclePhase"/>. Side effects: none.</remarks>
        public HazardCyclePhase Phase { get; }

        /// <summary>Bitmask of zones currently safe to stand on (cool ridges + intact cooling crusts).</summary>
        /// <remarks>Pre: none. Post: 64-bit mask. Side effects: none.</remarks>
        public ulong SafeZoneMask { get; }

        /// <summary>Bitmask of zones covered by active lava.</summary>
        /// <remarks>Pre: none. Post: 64-bit mask. Side effects: none.</remarks>
        public ulong ActiveLavaMask { get; }

        /// <summary>Bitmask of zones temporarily walkable via water/ice cooling crusts.</summary>
        /// <remarks>Pre: none. Post: 64-bit mask. Side effects: none.</remarks>
        public ulong CoolingCrustMask { get; }

        /// <summary>Bitmask of zones emitting steam vents after lava cooling.</summary>
        /// <remarks>Pre: none. Post: 64-bit mask. Side effects: none.</remarks>
        public ulong SteamVentMask { get; }

        /// <summary>Number of active temporary cooling crusts.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ActiveCrustCount { get; }

        /// <summary>Always true for the canonical single-rim C-shaped crater layout (no internal room doors).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsCShapeSingleRim { get; }
    }

    /// <summary>
    /// Pure C# state machine for P3-52 (<c>volcano</c>): eruption cycle, cooling crust timing,
    /// heavy-hit crust breaking, steam vents, and safe-zone reachability graph.
    /// Aligns with P3-51 (<see cref="HazardCycleSpec"/> and <see cref="HazardCycleReachabilityRules"/>).
    /// </summary>
    /// <remarks>
    /// Pre: instantiate with non-empty zone list and a valid <see cref="HazardCycleSpec"/>.
    /// Post: deterministic integer-ms transitions with zero UnityEngine dependency.
    /// Side effects: mutates per-zone surface state and crust expiration timers.
    /// </remarks>
    public sealed class VolcanoDungeonStateMachine
    {
        private readonly ulong _seed;
        private readonly HazardCycleSpec _eruptionSpec;
        private readonly Dictionary<int, VolcanoZoneNode> _zones = new Dictionary<int, VolcanoZoneNode>();
        private readonly Dictionary<int, VolcanoTileState> _states = new Dictionary<int, VolcanoTileState>();
        private const int DefaultSteamDurationMs = 1500;
        private readonly Dictionary<int, long> _crustExpiresAtMs = new Dictionary<int, long>();
        private readonly Dictionary<int, long> _steamExpiresAtMs = new Dictionary<int, long>();
        private readonly ulong _allZonesMask;
        private HazardCyclePhase _currentPhase;

        /// <summary>Creates a new volcano dungeon state machine.</summary>
        /// <remarks>
        /// Pre: <paramref name="zones"/> non-null and non-empty; unique zone indices.
        /// Post: all zones initialized to <see cref="VolcanoTileState.CoolRidge"/>.
        /// Side effects: initializes internal zone dictionaries.
        /// </remarks>
        public VolcanoDungeonStateMachine(
            ulong seed,
            in HazardCycleSpec eruptionSpec,
            IReadOnlyList<VolcanoZoneNode> zones)
        {
            Contract.Requires(zones != null && zones.Count > 0, "zones must be non-empty");
            _seed = seed;
            _eruptionSpec = eruptionSpec;
            _currentPhase = HazardCyclePhase.Idle;

            ulong mask = 0UL;
            for (int i = 0; i < zones.Count; i++)
            {
                VolcanoZoneNode node = zones[i];
                Contract.Requires(!_zones.ContainsKey(node.ZoneIndex), "duplicate zoneIndex");
                _zones[node.ZoneIndex] = node;
                _states[node.ZoneIndex] = VolcanoTileState.CoolRidge;
                mask |= node.ZoneBit;
            }

            _allZonesMask = mask;
        }

        /// <summary>Canonical terrain identifier (<c>volcano</c>).</summary>
        /// <remarks>Pre: none. Post: returns "volcano". Side effects: none.</remarks>
        public string TerrainId => "volcano";

        /// <summary>True because volcano crater uses a C-shaped rim where entrance doubles as guardian slot.</summary>
        /// <remarks>Pre: none. Post: always true. Side effects: none.</remarks>
        public bool IsCShapeSingleRim => true;

        /// <summary>Bitmask of all zones registered in this arena.</summary>
        /// <remarks>Pre: none. Post: non-zero mask. Side effects: none.</remarks>
        public ulong AllZonesMask => _allZonesMask;

        /// <summary>Advances the eruption cycle and updates cooling crust expiration timestamps.</summary>
        /// <remarks>
        /// Pre: <paramref name="simTimeMs"/> &gt;= 0.
        /// Post: zones covered by <c>_eruptionSpec.CoveredZoneMask</c> reflect the active phase while intact crusts remain protected until expiry.
        /// Side effects: updates <c>_currentPhase</c>, zone states, and removes expired crusts.
        /// </remarks>
        public VolcanoSnapshot Advance(long simTimeMs)
        {
            Contract.Requires(simTimeMs >= 0L, "simTimeMs must be >= 0");
            HazardCycleSnapshot cycle = HazardCycleReachabilityRules.EvaluateCycleState(_eruptionSpec, simTimeMs, _seed);
            _currentPhase = cycle.Phase;

            foreach (KeyValuePair<int, VolcanoZoneNode> kvp in _zones)
            {
                int z = kvp.Key;
                if (_steamExpiresAtMs.TryGetValue(z, out long steamEnd) && simTimeMs >= steamEnd)
                    _steamExpiresAtMs.Remove(z);
                if (_crustExpiresAtMs.TryGetValue(z, out long crustEnd))
                {
                    if (simTimeMs < crustEnd) continue;
                    _crustExpiresAtMs.Remove(z);
                }

                if (kvp.Value.IsCoolRidge || (_eruptionSpec.CoveredZoneMask & kvp.Value.ZoneBit) == 0UL)
                    continue;

                switch (_currentPhase)
                {
                    case HazardCyclePhase.Telegraph:
                        _states[z] = VolcanoTileState.TremorCrack;
                        break;
                    case HazardCyclePhase.Trigger:
                        _states[z] = VolcanoTileState.ActiveLava;
                        break;
                    default:
                        _states[z] = VolcanoTileState.CoolRidge;
                        break;
                }
            }

            return GetSnapshot();
        }

        /// <summary>Gets the current surface state of a zone.</summary>
        /// <remarks>
        /// Pre: <paramref name="zoneIndex"/> must exist in this state machine.
        /// Post: defined <see cref="VolcanoTileState"/>.
        /// Side effects: none.
        /// </remarks>
        public VolcanoTileState GetZoneState(int zoneIndex)
        {
            Contract.Requires(_states.ContainsKey(zoneIndex), "unknown zoneIndex");
            return _states[zoneIndex];
        }

        /// <summary>
        /// Cools an active lava zone into a temporary walkable crust using water or ice, emitting steam.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="zoneIndex"/> exists; <paramref name="simTimeMs"/> &gt;= 0; <paramref name="crustDurationMs"/> &gt;= 1.
        /// Post: returns true and transitions ActiveLava to CoolingCrust iff the zone was ActiveLava.
        /// Side effects: mutates zone state and records crust expiration timestamp when successful.
        /// </remarks>
        public bool TryCoolLavaToCrust(int zoneIndex, long simTimeMs, int crustDurationMs)
        {
            Contract.Requires(_states.ContainsKey(zoneIndex), "unknown zoneIndex");
            Contract.Requires(simTimeMs >= 0L, "simTimeMs must be >= 0");
            Contract.Requires(crustDurationMs >= 1, "crustDurationMs must be >= 1");

            if (_states[zoneIndex] != VolcanoTileState.ActiveLava)
            {
                return false;
            }

            _states[zoneIndex] = VolcanoTileState.CoolingCrust;
            _crustExpiresAtMs[zoneIndex] = simTimeMs + crustDurationMs;
            int steamDur = crustDurationMs < DefaultSteamDurationMs ? crustDurationMs : DefaultSteamDurationMs;
            _steamExpiresAtMs[zoneIndex] = simTimeMs + steamDur;
            return true;
        }

        /// <summary>
        /// Breaks a temporary cooling crust with a heavy hit, restoring active lava underneath.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="zoneIndex"/> exists.
        /// Post: returns true and restores the underlying eruption phase iff <paramref name="isHeavyHit"/> is true and the zone is CoolingCrust.
        /// Side effects: updates zone state and removes crust timer when broken.
        /// </remarks>
        public bool TryBreakCrust(int zoneIndex, bool isHeavyHit)
        {
            Contract.Requires(_states.ContainsKey(zoneIndex), "unknown zoneIndex");
            if (!isHeavyHit || _states[zoneIndex] != VolcanoTileState.CoolingCrust)
            {
                return false;
            }

            _states[zoneIndex] = _currentPhase switch
            {
                HazardCyclePhase.Trigger => VolcanoTileState.ActiveLava,
                HazardCyclePhase.Telegraph => VolcanoTileState.TremorCrack,
                _ => VolcanoTileState.CoolRidge,
            };
            _crustExpiresAtMs.Remove(zoneIndex);
            _steamExpiresAtMs.Remove(zoneIndex);
            return true;
        }

        /// <summary>Checks whether a safe zone (CoolRidge or CoolingCrust) is reachable from <paramref name="startZoneIndex"/>.</summary>
        /// <remarks>
        /// Pre: <paramref name="startZoneIndex"/> exists.
        /// Post: performs deterministic BFS over adjacent zones allowing transit through safe or telegraphing zones (never ActiveLava).
        /// Side effects: none.
        /// </remarks>
        public bool HasReachableSafeZone(int startZoneIndex)
        {
            Contract.Requires(_zones.ContainsKey(startZoneIndex), "unknown startZoneIndex");
            if (_states[startZoneIndex] == VolcanoTileState.ActiveLava)
            {
                return false;
            }

            ulong visited = 0UL;
            var queue = new Queue<int>();
            queue.Enqueue(startZoneIndex);
            visited |= 1UL << startZoneIndex;

            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                VolcanoTileState curState = _states[current];
                if (curState == VolcanoTileState.CoolRidge || curState == VolcanoTileState.CoolingCrust)
                {
                    return true;
                }

                ulong neighbors = _zones[current].NeighborsMask & _allZonesMask;
                for (int next = 0; next < 64; next++)
                {
                    ulong bit = 1UL << next;
                    if ((neighbors & bit) == 0UL || (visited & bit) != 0UL)
                    {
                        continue;
                    }

                    if (!_states.TryGetValue(next, out VolcanoTileState nextState))
                    {
                        continue;
                    }

                    if (nextState == VolcanoTileState.ActiveLava)
                    {
                        continue;
                    }

                    visited |= bit;
                    queue.Enqueue(next);
                }
            }

            return false;
        }

        /// <summary>Evaluates whether a BOSS-triggered local eruption can fire without leaving zero reachable safe zones.</summary>
        /// <remarks>
        /// Pre: <paramref name="activeWindows"/> != null; <paramref name="reTelegraphLeadMs"/> &gt;= 0.
        /// Post: delegates to P3-51 <see cref="HazardCycleReachabilityRules.EvaluateCombinedReachability"/>.
        /// Side effects: none.
        /// </remarks>
        public ReachabilityCheckResult EvaluateBossEruptionReachability(
            IReadOnlyList<HazardAttackWindow> activeWindows,
            in HazardAttackWindow candidate,
            ulong currentSafeZoneMask,
            int maxSimultaneousHazards,
            int reTelegraphLeadMs)
        {
            Contract.Requires(activeWindows != null, "activeWindows must not be null");
            // Zone IDs need not be adjacent along the rim. Only actual links allow a change of refuge.
            ulong reachable = currentSafeZoneMask == 0 ? _allZonesMask : currentSafeZoneMask;
            foreach (var node in _zones.Values)
            {
                if ((currentSafeZoneMask & node.ZoneBit) != 0) reachable |= node.NeighborsMask;
            }
            reachable &= ~GetSnapshot().ActiveLavaMask;
            return HazardCycleReachabilityRules.EvaluateCombinedReachability(
                _allZonesMask,
                currentSafeZoneMask,
                activeWindows,
                candidate,
                maxSimultaneousHazards,
                reTelegraphLeadMs, reachable);
        }

        /// <summary>Captures an immutable snapshot of the volcano arena state.</summary>
        /// <remarks>Pre: none. Post: immutable <see cref="VolcanoSnapshot"/>. Side effects: none.</remarks>
        public VolcanoSnapshot GetSnapshot()
        {
            ulong safe = 0UL;
            ulong lava = 0UL;
            ulong crust = 0UL;
            ulong steam = 0UL;
            int crustCount = 0;

            foreach (KeyValuePair<int, VolcanoTileState> kvp in _states)
            {
                ulong bit = 1UL << kvp.Key;
                switch (kvp.Value)
                {
                    case VolcanoTileState.CoolRidge:
                        safe |= bit;
                        break;
                    case VolcanoTileState.ActiveLava:
                        lava |= bit;
                        break;
                    case VolcanoTileState.CoolingCrust:
                        safe |= bit;
                        crust |= bit;
                        crustCount++;
                        break;
                    case VolcanoTileState.SteamVent:
                        steam |= bit;
                        crustCount++;
                        break;
                }
            }

            foreach (int steamZone in _steamExpiresAtMs.Keys)
            {
                steam |= 1UL << steamZone;
            }

            return new VolcanoSnapshot(_currentPhase, safe, lava, crust, steam, crustCount, true);
        }
    }

    /// <summary>Geographic split governing sea-ice vs land-ice mechanics in <c>ice_cap</c> (P3-53).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum IceCapDomain
    {
        /// <summary>Sea ice shelf: supports drifting ice floes and water-fall recovery anchors.</summary>
        SeaIceShelf = 0,

        /// <summary>Land ice cap: replaces drifting floes with fissures, ice spires, and avalanches.</summary>
        LandIceCap = 1,
    }

    /// <summary>Surface tile classification in the <c>ice_cap</c> dungeon (P3-53).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum IceTileKind
    {
        /// <summary>Thick stable ice anchor that does not crack under standard load.</summary>
        ThickIce = 0,

        /// <summary>Thin ice that cracks and breaks under weight load, repeated steps, or heavy impacts.</summary>
        ThinIce = 1,

        /// <summary>Snow bridge hiding partial cracks; breakable by fire or overload.</summary>
        SnowBridge = 2,

        /// <summary>Drifting sea-ice floe (valid only on <see cref="IceCapDomain.SeaIceShelf"/>).</summary>
        DriftingFloe = 3,

        /// <summary>Ice fissure hazard (valid on <see cref="IceCapDomain.LandIceCap"/>).</summary>
        IceFissure = 4,
    }

    /// <summary>Structural stability state of an ice tile.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum IceTileStability
    {
        /// <summary>Intact and walkable.</summary>
        Stable = 0,

        /// <summary>Cracked and warning players before collapse.</summary>
        Cracked = 1,

        /// <summary>Broken open into water or fissure (triggers recovery to thick ice anchor).</summary>
        Broken = 2,
    }

    /// <summary>Immutable configuration of a single tile in <c>ice_cap</c>.</summary>
    /// <remarks>
    /// Pre: crackThresholdUnits &gt;= 1 and maxLoadUnits &gt;= crackThresholdUnits; maxStepsBeforeCrack &gt;= 1.
    /// Post: immutable tile specification.
    /// Side effects: none.
    /// </remarks>
    public readonly struct IceTileConfig
    {
        /// <summary>Creates an ice tile configuration.</summary>
        /// <remarks>
        /// Pre: <paramref name="kind"/> defined; thresholds positive; <paramref name="maxLoadUnits"/> &gt;= <paramref name="crackThresholdUnits"/>.
        /// Post: immutable config.
        /// Side effects: none.
        /// </remarks>
        public IceTileConfig(
            int tileId,
            IceTileKind kind,
            int crackThresholdUnits,
            int maxLoadUnits,
            int maxStepsBeforeCrack,
            bool isRecoveryAnchor)
        {
            Contract.Requires(Enum.IsDefined(typeof(IceTileKind), kind), "kind must be defined");
            Contract.Requires(crackThresholdUnits >= 1, "crackThresholdUnits must be >= 1");
            Contract.Requires(maxLoadUnits >= crackThresholdUnits, "maxLoadUnits must be >= crackThresholdUnits");
            Contract.Requires(maxStepsBeforeCrack >= 1, "maxStepsBeforeCrack must be >= 1");

            TileId = tileId;
            Kind = kind;
            CrackThresholdUnits = crackThresholdUnits;
            MaxLoadUnits = maxLoadUnits;
            MaxStepsBeforeCrack = maxStepsBeforeCrack;
            IsRecoveryAnchor = isRecoveryAnchor;
        }

        /// <summary>Unique tile identifier.</summary>
        /// <remarks>Pre: none. Post: int id. Side effects: none.</remarks>
        public int TileId { get; }

        /// <summary>Tile kind.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="IceTileKind"/>. Side effects: none.</remarks>
        public IceTileKind Kind { get; }

        /// <summary>Accumulated load units required to enter <see cref="IceTileStability.Cracked"/>.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int CrackThresholdUnits { get; }

        /// <summary>Accumulated load units required to break open the tile.</summary>
        /// <remarks>Pre: none. Post: &gt;= CrackThresholdUnits. Side effects: none.</remarks>
        public int MaxLoadUnits { get; }

        /// <summary>Repeated footsteps required to crack thin ice or snow bridges.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int MaxStepsBeforeCrack { get; }

        /// <summary>True when this tile is a thick-ice recovery anchor for fallen actors.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsRecoveryAnchor { get; }
    }

    /// <summary>Mutable snapshot returned for one ice tile.</summary>
    /// <remarks>Pre: produced by <see cref="IceCapDungeonStateMachine.GetTileState"/>. Post: immutable value. Side effects: none.</remarks>
    public readonly struct IceTileState
    {
        /// <summary>Creates an ice tile state snapshot.</summary>
        /// <remarks>
        /// Pre: kind and stability defined; load/steps &gt;= 0.
        /// Post: immutable tile state snapshot.
        /// Side effects: none.
        /// </remarks>
        public IceTileState(
            int tileId,
            IceTileKind kind,
            IceTileStability stability,
            int accumulatedLoadUnits,
            int stepCount,
            bool isPatchedByIce)
        {
            Contract.Requires(Enum.IsDefined(typeof(IceTileKind), kind), "kind must be defined");
            Contract.Requires(Enum.IsDefined(typeof(IceTileStability), stability), "stability must be defined");
            Contract.Requires(accumulatedLoadUnits >= 0, "accumulatedLoadUnits must be >= 0");
            Contract.Requires(stepCount >= 0, "stepCount must be >= 0");

            TileId = tileId;
            Kind = kind;
            Stability = stability;
            AccumulatedLoadUnits = accumulatedLoadUnits;
            StepCount = stepCount;
            IsPatchedByIce = isPatchedByIce;
        }

        /// <summary>Tile identifier.</summary>
        /// <remarks>Pre: none. Post: int id. Side effects: none.</remarks>
        public int TileId { get; }

        /// <summary>Tile kind.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="IceTileKind"/>. Side effects: none.</remarks>
        public IceTileKind Kind { get; }

        /// <summary>Current stability state.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="IceTileStability"/>. Side effects: none.</remarks>
        public IceTileStability Stability { get; }

        /// <summary>Current accumulated load units.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int AccumulatedLoadUnits { get; }

        /// <summary>Repeated step count on this tile.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int StepCount { get; }

        /// <summary>True if a broken gap was temporarily patched with ice.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsPatchedByIce { get; }
    }

    /// <summary>
    /// Pure C# state machine for P3-53 (<c>ice_cap</c>): load/crack progression, snow bridge fire/ice rules,
    /// sea-ice drifting floes vs land-ice fissures/avalanches, and thick-ice recovery anchors.
    /// </summary>
    /// <remarks>
    /// Pre: instantiate with <see cref="IceCapDomain"/> and tile list containing at least one recovery anchor.
    /// Post: deterministic integer load thresholds; slippery inertia stays enforced via P3-50.
    /// Side effects: mutates per-tile stability, load, step counts, and floe drift offsets.
    /// </remarks>
    public sealed class IceCapDungeonStateMachine
    {
        private readonly IceCapDomain _domain;
        private readonly Dictionary<int, IceTileConfig> _configs = new Dictionary<int, IceTileConfig>();
        private readonly Dictionary<int, IceTileStability> _stability = new Dictionary<int, IceTileStability>();
        private readonly Dictionary<int, int> _load = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _steps = new Dictionary<int, int>();
        private readonly Dictionary<int, bool> _patched = new Dictionary<int, bool>();
        private readonly Dictionary<int, int> _floeDriftOffsetDm = new Dictionary<int, int>();
        private readonly List<int> _recoveryAnchors = new List<int>();
        private int _avalancheCount;

        /// <summary>Creates a new <c>ice_cap</c> state machine.</summary>
        /// <remarks>
        /// Pre: <paramref name="domain"/> defined; <paramref name="tiles"/> non-empty and includes at least one recovery anchor.
        /// Post: all tiles initialized to <see cref="IceTileStability.Stable"/> (except IceFissure which starts Broken).
        /// Side effects: populates internal tile state tables.
        /// </remarks>
        public IceCapDungeonStateMachine(IceCapDomain domain, IReadOnlyList<IceTileConfig> tiles)
        {
            Contract.Requires(Enum.IsDefined(typeof(IceCapDomain), domain), "domain must be defined");
            Contract.Requires(tiles != null && tiles.Count > 0, "tiles must be non-empty");

            _domain = domain;
            for (int i = 0; i < tiles.Count; i++)
            {
                IceTileConfig cfg = tiles[i];
                Contract.Requires(!_configs.ContainsKey(cfg.TileId), "duplicate tileId");
                _configs[cfg.TileId] = cfg;
                _stability[cfg.TileId] = cfg.Kind == IceTileKind.IceFissure
                    ? IceTileStability.Broken
                    : IceTileStability.Stable;
                _load[cfg.TileId] = 0;
                _steps[cfg.TileId] = 0;
                _patched[cfg.TileId] = false;
                _floeDriftOffsetDm[cfg.TileId] = 0;
                if (cfg.IsRecoveryAnchor)
                {
                    _recoveryAnchors.Add(cfg.TileId);
                }
            }

            Contract.Requires(_recoveryAnchors.Count > 0, "at least one thick-ice recovery anchor is required");
        }

        /// <summary>Canonical terrain identifier (<c>ice_cap</c>).</summary>
        /// <remarks>Pre: none. Post: returns "ice_cap". Side effects: none.</remarks>
        public string TerrainId => "ice_cap";

        /// <summary>Active sea-ice vs land-ice domain.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="IceCapDomain"/>. Side effects: none.</remarks>
        public IceCapDomain Domain => _domain;

        /// <summary>Number of avalanches triggered on <see cref="IceCapDomain.LandIceCap"/>.</summary>
        /// <remarks>Pre: none. Post: always 0 on SeaIceShelf; &gt;= 0 on LandIceCap. Side effects: none.</remarks>
        public int AvalancheCount => _avalancheCount;

        /// <summary>Applies actor weight load, footstep count, or heavy impact to an ice tile.</summary>
        /// <remarks>
        /// Pre: <paramref name="tileId"/> exists; <paramref name="loadUnits"/> &gt;= 0.
        /// Post: ThickIce never cracks; ThinIce and SnowBridge transition Stable -&gt; Cracked -&gt; Broken deterministically.
        /// Sole recovery anchors cannot be broken.
        /// Side effects: updates load, step count, and stability state.
        /// </remarks>
        public IceTileState ApplyLoad(int tileId, int loadUnits, bool isHeavyImpact)
        {
            Contract.Requires(_configs.ContainsKey(tileId), "unknown tileId");
            Contract.Requires(loadUnits >= 0, "loadUnits must be >= 0");

            IceTileConfig cfg = _configs[tileId];
            if (cfg.Kind == IceTileKind.ThickIce || cfg.IsRecoveryAnchor)
            {
                return GetTileState(tileId);
            }

            if (_stability[tileId] == IceTileStability.Broken)
            {
                return GetTileState(tileId);
            }

            int nextLoad = (int)Math.Min(int.MaxValue, (long)_load[tileId] + loadUnits);
            int nextSteps = (int)Math.Min(int.MaxValue, (long)_steps[tileId] + 1);
            _load[tileId] = nextLoad;
            _steps[tileId] = nextSteps;

            if (cfg.Kind == IceTileKind.ThinIce || cfg.Kind == IceTileKind.SnowBridge || _patched[tileId])
            {
                if (isHeavyImpact && _stability[tileId] == IceTileStability.Cracked)
                {
                    _stability[tileId] = IceTileStability.Broken;
                    _patched[tileId] = false;
                }
                else if (nextLoad >= cfg.MaxLoadUnits)
                {
                    _stability[tileId] = IceTileStability.Broken;
                    _patched[tileId] = false;
                }
                else if (isHeavyImpact || nextLoad >= cfg.CrackThresholdUnits || nextSteps >= cfg.MaxStepsBeforeCrack)
                {
                    _stability[tileId] = IceTileStability.Cracked;
                }
            }

            return GetTileState(tileId);
        }

        /// <summary>Attempts to break a snow bridge with fire.</summary>
        /// <remarks>
        /// Pre: <paramref name="tileId"/> exists.
        /// Post: returns true and marks the bridge Broken for an intact non-anchor SnowBridge or ice patch.
        /// Side effects: mutates stability state when broken.
        /// </remarks>
        public bool ApplyFireToBridge(int tileId)
        {
            Contract.Requires(_configs.ContainsKey(tileId), "unknown tileId");
            IceTileConfig cfg = _configs[tileId];
            if ((cfg.Kind != IceTileKind.SnowBridge && !_patched[tileId]) || cfg.IsRecoveryAnchor ||
                _stability[tileId] == IceTileStability.Broken)
            {
                return false;
            }

            _stability[tileId] = IceTileStability.Broken;
            _patched[tileId] = false;
            return true;
        }

        /// <summary>Attempts to patch a small broken ice gap or fissure with ice magic/skill.</summary>
        /// <remarks>
        /// Pre: <paramref name="tileId"/> exists.
        /// Post: returns true and restores Broken ThinIce, SnowBridge, or IceFissure to Stable with IsPatchedByIce=true.
        /// Side effects: resets load and step counts for the patched tile.
        /// </remarks>
        public bool ApplyIcePatch(int tileId)
        {
            Contract.Requires(_configs.ContainsKey(tileId), "unknown tileId");
            if (_stability[tileId] != IceTileStability.Broken)
            {
                return false;
            }

            _stability[tileId] = IceTileStability.Stable;
            _load[tileId] = 0;
            _steps[tileId] = 0;
            _patched[tileId] = true;
            return true;
        }

        /// <summary>Drifts a sea-ice floe by an integer decimeter offset (SeaIceShelf only).</summary>
        /// <remarks>
        /// Pre: <paramref name="tileId"/> exists.
        /// Post: returns true iff domain is SeaIceShelf and tile is DriftingFloe; returns false on LandIceCap.
        /// Side effects: adds <paramref name="deltaDm"/> to floe drift offset when successful.
        /// </remarks>
        public bool TryDriftFloe(int tileId, int deltaDm)
        {
            Contract.Requires(_configs.ContainsKey(tileId), "unknown tileId");
            if (_domain != IceCapDomain.SeaIceShelf)
            {
                return false;
            }

            if (_configs[tileId].Kind != IceTileKind.DriftingFloe)
            {
                return false;
            }

            _floeDriftOffsetDm[tileId] += deltaDm;
            return true;
        }

        /// <summary>Gets the accumulated drift offset (decimeters) for a sea-ice floe.</summary>
        /// <remarks>Pre: <paramref name="tileId"/> exists. Post: integer offset in dm. Side effects: none.</remarks>
        public int GetFloeDriftOffsetDm(int tileId)
        {
            Contract.Requires(_configs.ContainsKey(tileId), "unknown tileId");
            return _floeDriftOffsetDm[tileId];
        }

        /// <summary>Triggers an avalanche hazard event (LandIceCap only).</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true and increments <see cref="AvalancheCount"/> iff domain is LandIceCap.
        /// Side effects: increments <c>_avalancheCount</c> on LandIceCap.
        /// </remarks>
        public bool TryTriggerAvalanche()
        {
            if (_domain != IceCapDomain.LandIceCap)
            {
                return false;
            }

            _avalancheCount++;
            return true;
        }

        /// <summary>Returns a valid thick-ice recovery anchor tile id for an actor that fell into water or a fissure.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns a deterministic recovery anchor tile id guaranteed to exist.
        /// Side effects: none.
        /// </remarks>
        public int GetRecoveryAnchorTileId(int fallenTileId)
        {
            int idx = (int)((uint)fallenTileId % (uint)_recoveryAnchors.Count);
            return _recoveryAnchors[idx];
        }

        /// <summary>Returns an immutable snapshot for one ice tile.</summary>
        /// <remarks>Pre: <paramref name="tileId"/> exists. Post: immutable <see cref="IceTileState"/>. Side effects: none.</remarks>
        public IceTileState GetTileState(int tileId)
        {
            Contract.Requires(_configs.ContainsKey(tileId), "unknown tileId");
            return new IceTileState(
                tileId,
                _configs[tileId].Kind,
                _stability[tileId],
                _load[tileId],
                _steps[tileId],
                _patched[tileId]);
        }
    }

    /// <summary>Vertical stratum of the 4-layer <c>rainforest</c> post-clear layout (P3-54).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum RainforestLayer
    {
        /// <summary>Layer 0: root system pools, nests, and buttress high-roads.</summary>
        RootSystem = 0,

        /// <summary>Layer 1: understory spores and vibration-sensing predator plants.</summary>
        Understory = 1,

        /// <summary>Layer 2: trunk layer with vine bridges and ambush perches.</summary>
        Trunk = 2,

        /// <summary>Layer 3: canopy layer with falling branches and flying predators.</summary>
        Canopy = 3,
    }

    /// <summary>Lifecycle state of a vine bridge in <c>rainforest</c> (P3-54).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum VineBridgeState
    {
        /// <summary>Traversable intact vine bridge.</summary>
        Intact = 0,

        /// <summary>Intact and damp/wet (resists ignition).</summary>
        Wet = 1,

        /// <summary>Currently burning (dry vine ignited).</summary>
        Burning = 2,

        /// <summary>Intentionally cut while preserving return reachability.</summary>
        Cut = 3,
    }

    /// <summary>Immutable descriptor of a vine bridge edge connecting two nodes in the 4-layer rainforest graph.</summary>
    /// <remarks>Pre: layer defined; fromNodeId != toNodeId. Post: immutable edge descriptor. Side effects: none.</remarks>
    public readonly struct RainforestBridgeEdge
    {
        /// <summary>Creates a vine bridge edge descriptor.</summary>
        /// <remarks>
        /// Pre: <paramref name="layer"/> defined; <paramref name="fromNodeId"/> != <paramref name="toNodeId"/>.
        /// Post: immutable bridge edge.
        /// Side effects: none.
        /// </remarks>
        public RainforestBridgeEdge(int edgeId, int fromNodeId, int toNodeId, RainforestLayer layer, bool isDryVine)
        {
            Contract.Requires(Enum.IsDefined(typeof(RainforestLayer), layer), "layer must be defined");
            Contract.Requires(fromNodeId != toNodeId, "bridge edge must connect two distinct nodes");
            EdgeId = edgeId;
            FromNodeId = fromNodeId;
            ToNodeId = toNodeId;
            Layer = layer;
            IsDryVine = isDryVine;
        }

        /// <summary>Unique edge identifier.</summary>
        /// <remarks>Pre: none. Post: int id. Side effects: none.</remarks>
        public int EdgeId { get; }

        /// <summary>First endpoint node id.</summary>
        /// <remarks>Pre: none. Post: int node id. Side effects: none.</remarks>
        public int FromNodeId { get; }

        /// <summary>Second endpoint node id.</summary>
        /// <remarks>Pre: none. Post: int node id. Side effects: none.</remarks>
        public int ToNodeId { get; }

        /// <summary>Vertical stratum containing this bridge.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="RainforestLayer"/>. Side effects: none.</remarks>
        public RainforestLayer Layer { get; }

        /// <summary>True for dry vines (flammable); false for wet living vines (fire-resistant).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsDryVine { get; }
    }

    /// <summary>Deterministic snapshot of the <c>rainforest</c> dungeon state.</summary>
    /// <remarks>Pre: produced by <see cref="RainforestDungeonStateMachine.GetSnapshot"/>. Post: immutable snapshot. Side effects: none.</remarks>
    public readonly struct RainforestSnapshot
    {
        /// <summary>Creates a rainforest snapshot.</summary>
        /// <remarks>
        /// Pre: rootWaterLevelDm &gt;= 0; cutBridgeCount &gt;= 0.
        /// Post: immutable snapshot.
        /// Side effects: none.
        /// </remarks>
        public RainforestSnapshot(
            bool rainActive,
            int rootWaterLevelDm,
            int activeLayerMask,
            int cutBridgeCount,
            bool returnPathReachable)
        {
            Contract.Requires(rootWaterLevelDm >= 0, "rootWaterLevelDm must be >= 0");
            Contract.Requires(cutBridgeCount >= 0, "cutBridgeCount must be >= 0");
            RainActive = rainActive;
            RootWaterLevelDm = rootWaterLevelDm;
            ActiveLayerMask = activeLayerMask;
            CutBridgeCount = cutBridgeCount;
            ReturnPathReachable = returnPathReachable;
        }

        /// <summary>True during heavy rainstorm elevating root-layer water levels.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool RainActive { get; }

        /// <summary>Root-system low-ground water level in decimeters.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RootWaterLevelDm { get; }

        /// <summary>Bitmask of all 4 active strata (<c>0x0F</c>).</summary>
        /// <remarks>Pre: none. Post: int bitmask. Side effects: none.</remarks>
        public int ActiveLayerMask { get; }

        /// <summary>Count of vine bridges currently in Cut state.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CutBridgeCount { get; }

        /// <summary>True when all active anchor nodes remain reachable from the exit node.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool ReturnPathReachable { get; }
    }

    /// <summary>
    /// Pure C# state machine for P3-54 (<c>rainforest</c>): 4-layer post-clear layout,
    /// wet/dry vine flammability, rain-driven root-layer flooding with buttress high-roads,
    /// and bridge-cut return reachability verification.
    /// </summary>
    /// <remarks>
    /// Pre: instantiate with exit/return node id, list of all node ids, and vine bridge edges.
    /// Post: cutting a bridge never severs the sole return path to <c>returnAnchorNodeId</c>.
    /// Side effects: mutates rain state, water level, and vine bridge states.
    /// </remarks>
    public sealed class RainforestDungeonStateMachine
    {
        private readonly int _returnAnchorNodeId;
        private readonly HashSet<int> _nodes = new HashSet<int>();
        private readonly HashSet<int> _buttressHighRoadNodes = new HashSet<int>();
        private readonly Dictionary<int, RainforestBridgeEdge> _edges = new Dictionary<int, RainforestBridgeEdge>();
        private readonly Dictionary<int, VineBridgeState> _edgeStates = new Dictionary<int, VineBridgeState>();
        private bool _rainActive;
        private int _rootWaterLevelDm;

        /// <summary>Creates a new 4-layer rainforest dungeon state machine.</summary>
        /// <remarks>
        /// Pre: <paramref name="nodeIds"/> non-empty and contains <paramref name="returnAnchorNodeId"/>; <paramref name="bridges"/> non-null.
        /// Post: all 4 vertical layers initialized; dry vines start Intact and living vines start Wet when <paramref name="rainActive"/>.
        /// Side effects: initializes internal graph dictionaries.
        /// </remarks>
        public RainforestDungeonStateMachine(
            int returnAnchorNodeId,
            IReadOnlyList<int> nodeIds,
            IReadOnlyList<int> buttressHighRoadNodeIds,
            IReadOnlyList<RainforestBridgeEdge> bridges,
            bool rainActive,
            int initialWaterLevelDm)
        {
            Contract.Requires(nodeIds != null && nodeIds.Count > 0, "nodeIds must be non-empty");
            Contract.Requires(bridges != null, "bridges must not be null");
            Contract.Requires(initialWaterLevelDm >= 0, "initialWaterLevelDm must be >= 0");

            _returnAnchorNodeId = returnAnchorNodeId;
            for (int i = 0; i < nodeIds.Count; i++)
            {
                _nodes.Add(nodeIds[i]);
            }

            Contract.Requires(_nodes.Contains(returnAnchorNodeId), "returnAnchorNodeId must exist in nodeIds");

            if (buttressHighRoadNodeIds != null)
            {
                for (int i = 0; i < buttressHighRoadNodeIds.Count; i++)
                {
                    _buttressHighRoadNodes.Add(buttressHighRoadNodeIds[i]);
                }
            }

            _rainActive = rainActive;
            _rootWaterLevelDm = initialWaterLevelDm;

            for (int i = 0; i < bridges.Count; i++)
            {
                RainforestBridgeEdge e = bridges[i];
                Contract.Requires(!_edges.ContainsKey(e.EdgeId), "duplicate bridge edgeId");
                Contract.Requires(_nodes.Contains(e.FromNodeId) && _nodes.Contains(e.ToNodeId), "bridge endpoint missing");
                _edges[e.EdgeId] = e;
                _edgeStates[e.EdgeId] = rainActive || !e.IsDryVine ? VineBridgeState.Wet : VineBridgeState.Intact;
            }
        }

        /// <summary>Canonical terrain identifier (<c>rainforest</c>).</summary>
        /// <remarks>Pre: none. Post: returns "rainforest". Side effects: none.</remarks>
        public string TerrainId => "rainforest";

        /// <summary>Updates rain state and root-layer water level.</summary>
        /// <remarks>
        /// Pre: <paramref name="waterLevelDm"/> &gt;= 0.
        /// Post: when rain activates, intact non-cut bridges become Wet; when rain clears, dry vines dry back to Intact.
        /// Side effects: updates <c>_rainActive</c>, <c>_rootWaterLevelDm</c>, and intact bridge moisture states.
        /// </remarks>
        public void SetRainState(bool rainActive, int waterLevelDm)
        {
            Contract.Requires(waterLevelDm >= 0, "waterLevelDm must be >= 0");
            _rainActive = rainActive;
            _rootWaterLevelDm = waterLevelDm;

            foreach (int id in _edges.Keys)
            {
                VineBridgeState st = _edgeStates[id];
                if (st == VineBridgeState.Cut)
                {
                    continue;
                }

                if (rainActive)
                {
                    _edgeStates[id] = VineBridgeState.Wet;
                }
                else if (_edges[id].IsDryVine && st == VineBridgeState.Wet)
                {
                    _edgeStates[id] = VineBridgeState.Intact;
                }
            }
        }

        /// <summary>Checks whether a node is a buttress high-road staying dry during flooding.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsButtressHighRoad(int nodeId) => _buttressHighRoadNodes.Contains(nodeId);

        /// <summary>Gets the current state of a vine bridge edge.</summary>
        /// <remarks>Pre: <paramref name="edgeId"/> exists. Post: defined <see cref="VineBridgeState"/>. Side effects: none.</remarks>
        public VineBridgeState GetBridgeState(int edgeId)
        {
            Contract.Requires(_edgeStates.ContainsKey(edgeId), "unknown edgeId");
            return _edgeStates[edgeId];
        }

        /// <summary>Attempts to ignite a vine bridge (dry vines ignite when not raining; wet living vines resist).</summary>
        /// <remarks>
        /// Pre: <paramref name="edgeId"/> exists.
        /// Post: returns true and transitions to Burning iff bridge is Intact and IsDryVine and rain is not active.
        /// Side effects: mutates edge state to Burning when ignited.
        /// </remarks>
        public bool TryIgniteBridge(int edgeId)
        {
            Contract.Requires(_edges.ContainsKey(edgeId), "unknown edgeId");
            RainforestBridgeEdge edge = _edges[edgeId];
            if (_rainActive || !edge.IsDryVine || _edgeStates[edgeId] != VineBridgeState.Intact)
            {
                return false;
            }

            _edgeStates[edgeId] = VineBridgeState.Burning;
            return true;
        }

        /// <summary>
        /// Attempts to cut a vine bridge, refusing if doing so would sever return reachability to <c>returnAnchorNodeId</c>.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="edgeId"/> exists.
        /// Post: returns true and marks edge Cut iff every node remains connected to the return anchor after removal.
        /// Side effects: mutates edge state to Cut only when return reachability is preserved.
        /// </remarks>
        public bool TryCutBridge(int edgeId)
        {
            Contract.Requires(_edges.ContainsKey(edgeId), "unknown edgeId");
            VineBridgeState prev = _edgeStates[edgeId];
            if (prev == VineBridgeState.Cut)
            {
                return false;
            }

            _edgeStates[edgeId] = VineBridgeState.Cut;
            if (!AreAllNodesConnectedToReturn())
            {
                _edgeStates[edgeId] = prev;
                return false;
            }

            return true;
        }

        /// <summary>Verifies whether every registered node can reach the exit/return anchor via non-cut bridges.</summary>
        /// <remarks>Pre: none. Post: true iff BFS from return anchor visits all nodes. Side effects: none.</remarks>
        public bool AreAllNodesConnectedToReturn()
        {
            var visited = new HashSet<int> { _returnAnchorNodeId };
            var queue = new Queue<int>();
            queue.Enqueue(_returnAnchorNodeId);

            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                foreach (KeyValuePair<int, RainforestBridgeEdge> kvp in _edges)
                {
                    if (_edgeStates[kvp.Key] == VineBridgeState.Cut)
                    {
                        continue;
                    }

                    RainforestBridgeEdge e = kvp.Value;
                    int next = -1;
                    if (e.FromNodeId == cur)
                    {
                        next = e.ToNodeId;
                    }
                    else if (e.ToNodeId == cur)
                    {
                        next = e.FromNodeId;
                    }

                    if (next != -1 && visited.Add(next))
                    {
                        queue.Enqueue(next);
                    }
                }
            }

            return visited.Count == _nodes.Count;
        }

        /// <summary>Returns an immutable snapshot of the 4-layer rainforest state.</summary>
        /// <remarks>Pre: none. Post: immutable <see cref="RainforestSnapshot"/>. Side effects: none.</remarks>
        public RainforestSnapshot GetSnapshot()
        {
            int layers = 0;
            int cutCount = 0;
            foreach (KeyValuePair<int, VineBridgeState> kvp in _edgeStates)
            {
                if (kvp.Value == VineBridgeState.Cut)
                {
                    cutCount++;
                    continue;
                }
                layers |= 1 << (int)_edges[kvp.Key].Layer;
            }
            return new RainforestSnapshot(_rainActive, _rootWaterLevelDm, layers, cutCount, AreAllNodesConnectedToReturn());
        }
    }

    /// <summary>Structural state of a support pillar inside <c>cave</c> (P3-55).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum CavePillarState
    {
        /// <summary>Intact load-bearing pillar.</summary>
        Intact = 0,

        /// <summary>Cracked warning state signaling imminent rockfall.</summary>
        Cracked = 1,

        /// <summary>Collapsed pillar that triggered rockfall and opened its linked shortcut (if any).</summary>
        Collapsed = 2,
    }

    /// <summary>Immutable descriptor of a structural support pillar in <c>cave</c>.</summary>
    /// <remarks>Pre: none. Post: immutable descriptor. Side effects: none.</remarks>
    public readonly struct CavePillarNode
    {
        /// <summary>Creates a cave support pillar node.</summary>
        /// <remarks>Pre: none. Post: immutable pillar descriptor. Side effects: none.</remarks>
        public CavePillarNode(int pillarId, int opensShortcutId, bool isSoleHighPathSupport)
        {
            PillarId = pillarId;
            OpensShortcutId = opensShortcutId;
            IsSoleHighPathSupport = isSoleHighPathSupport;
        }

        /// <summary>Unique pillar identifier.</summary>
        /// <remarks>Pre: none. Post: int id. Side effects: none.</remarks>
        public int PillarId { get; }

        /// <summary>Side shortcut id unlocked when this pillar collapses (-1 if none).</summary>
        /// <remarks>Pre: none. Post: int id or -1. Side effects: none.</remarks>
        public int OpensShortcutId { get; }

        /// <summary>True when collapsing this pillar would destroy the sole remaining high road.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsSoleHighPathSupport { get; }
    }

    /// <summary>Immutable descriptor of a gas/water hazard cell in <c>cave</c> (P3-55).</summary>
    /// <remarks>Pre: ignitionThresholdPermille in 1..1000. Post: immutable descriptor. Side effects: none.</remarks>
    public readonly struct CaveCellConfig
    {
        /// <summary>Creates a cave cell configuration.</summary>
        /// <remarks>
        /// Pre: <paramref name="ignitionThresholdPermille"/> in 1..1000.
        /// Post: immutable cell config.
        /// Side effects: none.
        /// </remarks>
        public CaveCellConfig(
            int cellId,
            int elevationDm,
            bool hasGasSource,
            bool hasOxidizer,
            int ignitionThresholdPermille)
        {
            Contract.Requires(ignitionThresholdPermille >= 1 && ignitionThresholdPermille <= TerrainExposureImmunityMatrix.PermilleBase,
                "ignitionThresholdPermille must be in 1..1000");
            CellId = cellId;
            ElevationDm = elevationDm;
            HasGasSource = hasGasSource;
            HasOxidizer = hasOxidizer;
            IgnitionThresholdPermille = ignitionThresholdPermille;
        }

        /// <summary>Unique cell identifier.</summary>
        /// <remarks>Pre: none. Post: int id. Side effects: none.</remarks>
        public int CellId { get; }

        /// <summary>Elevation in decimeters (negative = low ground susceptible to groundwater flooding).</summary>
        /// <remarks>Pre: none. Post: int elevation. Side effects: none.</remarks>
        public int ElevationDm { get; }

        /// <summary>True when an active subterranean gas source feeds this cell.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool HasGasSource { get; }

        /// <summary>True when sufficient oxidizer is present to permit gas combustion.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool HasOxidizer { get; }

        /// <summary>Minimum gas concentration in permille required for ignition.</summary>
        /// <remarks>Pre: none. Post: 1..1000. Side effects: none.</remarks>
        public int IgnitionThresholdPermille { get; }
    }

    /// <summary>
    /// Pure C# state machine for P3-55 (<c>cave</c>): pillar structural support graph, rockfall collapse,
    /// permanent destruction logging via P3-51 <see cref="HazardTimelineScheduler"/>, groundwater seepage,
    /// and gas source + oxidizer combustion rules.
    /// </summary>
    /// <remarks>
    /// Pre: instantiate with pillar and cell configurations.
    /// Post: prevents collapsing the sole high-path support and requires both gas source and oxidizer for ignition.
    /// Side effects: mutates pillar states, unlocked shortcuts, flood flags, and gas concentration.
    /// </remarks>
    public sealed class CaveDungeonStateMachine
    {
        private readonly HashSet<int> _collapsedRooms = new HashSet<int>();
        private readonly Dictionary<int, CavePillarNode> _pillars = new Dictionary<int, CavePillarNode>();
        private readonly Dictionary<int, CavePillarState> _pillarStates = new Dictionary<int, CavePillarState>();
        private readonly Dictionary<int, CaveCellConfig> _cells = new Dictionary<int, CaveCellConfig>();
        private readonly Dictionary<int, bool> _flooded = new Dictionary<int, bool>();
        private readonly Dictionary<int, int> _gasPermille = new Dictionary<int, int>();
        private readonly HashSet<int> _unlockedShortcuts = new HashSet<int>();
        private readonly HazardTimelineScheduler _scheduler;
        private int _rockfallCount;
        private int _explosionCount;

        /// <summary>Creates a new cave dungeon state machine.</summary>
        /// <remarks>
        /// Pre: <paramref name="pillars"/> and <paramref name="cells"/> non-null.
        /// Post: all pillars Intact; cells start unflooded with 0 gas.
        /// Side effects: populates internal dictionaries.
        /// </remarks>
        public CaveDungeonStateMachine(
            IReadOnlyList<CavePillarNode> pillars,
            IReadOnlyList<CaveCellConfig> cells,
            HazardTimelineScheduler scheduler = null)
        {
            Contract.Requires(pillars != null, "pillars must not be null");
            Contract.Requires(cells != null, "cells must not be null");
            _scheduler = scheduler;

            for (int i = 0; i < pillars.Count; i++)
            {
                CavePillarNode p = pillars[i];
                Contract.Requires(!_pillars.ContainsKey(p.PillarId), "duplicate pillarId");
                _pillars[p.PillarId] = p;
                _pillarStates[p.PillarId] = CavePillarState.Intact;
            }

            for (int i = 0; i < cells.Count; i++)
            {
                CaveCellConfig c = cells[i];
                Contract.Requires(!_cells.ContainsKey(c.CellId), "duplicate cellId");
                _cells[c.CellId] = c;
                _flooded[c.CellId] = false;
                _gasPermille[c.CellId] = 0;
            }
        }

        /// <summary>Canonical terrain identifier (<c>cave</c>).</summary>
        /// <remarks>Pre: none. Post: returns "cave". Side effects: none.</remarks>
        public string TerrainId => "cave";

        /// <summary>Total rockfalls triggered by collapsing pillars.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RockfallCount => _rockfallCount;

        /// <summary>Total flammable gas explosions triggered.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ExplosionCount => _explosionCount;

        /// <summary>Gets the current state of a support pillar.</summary>
        /// <remarks>Pre: <paramref name="pillarId"/> exists. Post: defined <see cref="CavePillarState"/>. Side effects: none.</remarks>
        public CavePillarState GetPillarState(int pillarId)
        {
            Contract.Requires(_pillarStates.ContainsKey(pillarId), "unknown pillarId");
            return _pillarStates[pillarId];
        }

        /// <summary>Checks whether a side shortcut has been unlocked by pillar collapse.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsShortcutUnlocked(int shortcutId) => _unlockedShortcuts.Contains(shortcutId);

        /// <summary>Checks whether a cave cell is flooded by groundwater.</summary>
        /// <remarks>Pre: <paramref name="cellId"/> exists. Post: bool. Side effects: none.</remarks>
        public bool IsCellFlooded(int cellId)
        {
            Contract.Requires(_flooded.ContainsKey(cellId), "unknown cellId");
            return _flooded[cellId];
        }

        /// <summary>Gets the current gas concentration in permille for a cave cell.</summary>
        /// <remarks>Pre: <paramref name="cellId"/> exists. Post: 0..1000. Side effects: none.</remarks>
        public int GetGasConcentrationPermille(int cellId)
        {
            Contract.Requires(_gasPermille.ContainsKey(cellId), "unknown cellId");
            return _gasPermille[cellId];
        }

        /// <summary>Checks a collapsing room against prior collapses and every party member's return and forward route.</summary>
        /// <remarks>Pre: valid pillar, geometry, room and nonempty party room list.
        /// Post: unreachable collapses leave the pillar cracked. Side effects: records successful closures and impacts.</remarks>
        public bool ImpactRoomSupport(int pillarId, int room, RoomDungeonGeometry geometry, bool arenaSealed,
            IReadOnlyList<int> partyRooms)
        {
            Contract.Requires(_pillars.ContainsKey(pillarId), "unknown pillarId");
            Contract.Requires(geometry != null && room >= 0 && room < geometry.Dungeon.Rooms.Count, "invalid room");
            Contract.Requires(partyRooms != null && partyRooms.Count > 0, "missing party");
            for (int i = 0; i < partyRooms.Count; i++)
                Contract.Requires(partyRooms[i] >= 0 && partyRooms[i] < geometry.Dungeon.Rooms.Count, "invalid actor room");
            if (_pillarStates[pillarId] != CavePillarState.Cracked) return ApplyPillarImpact(pillarId, true);
            if (!_collapsedRooms.Add(room)) return false;
            bool committed = false;
            try
            {
                RoomDungeon grid = geometry.Dungeon;
                int goal = arenaSealed ? grid.GuardRoom : grid.BossRoom;
                if (room == grid.BossRoom || room == grid.GuardRoom) return false;
                for (int i = 0; i < partyRooms.Count; i++)
                {
                    int from = partyRooms[i];
                    // TryRoute permits leaving a blocked start. A permanent collapse cannot bury an occupant.
                    if (_collapsedRooms.Contains(from) || !geometry.TryRoute(from, grid.EntranceRoom, arenaSealed, _collapsedRooms, out _) ||
                        !geometry.TryRoute(from, goal, arenaSealed, _collapsedRooms, out _)) return false;
                }
                committed = ApplyPillarImpact(pillarId, true);
                return committed;
            }
            finally
            {
                if (!committed) _collapsedRooms.Remove(room);
            }
        }

        /// <summary>
        /// Applies a heavy or explosive hit to a support pillar, advancing Intact -&gt; Cracked -&gt; Collapsed.
        /// Refuses collapse if <c>IsSoleHighPathSupport</c> is true (also delegated to P3-51 scheduler when attached).
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="pillarId"/> exists.
        /// Post: returns true if pillar state changed; triggers rockfall and unlocks shortcut on collapse.
        /// Side effects: updates pillar state, rockfall count, shortcut set, and scheduler permanent destruction log.
        /// </remarks>
        public bool ApplyPillarImpact(int pillarId, bool isHeavyOrExplosive)
        {
            Contract.Requires(_pillars.ContainsKey(pillarId), "unknown pillarId");
            CavePillarNode node = _pillars[pillarId];
            CavePillarState current = _pillarStates[pillarId];
            if (!isHeavyOrExplosive || current == CavePillarState.Collapsed)
            {
                return false;
            }

            if (current == CavePillarState.Intact)
            {
                _pillarStates[pillarId] = CavePillarState.Cracked;
                return true;
            }

            if (node.IsSoleHighPathSupport)
            {
                return false;
            }

            if (_scheduler != null && !_scheduler.TryRecordPermanentDestruction("cave_pillar_" + pillarId, false))
            {
                return false;
            }

            _pillarStates[pillarId] = CavePillarState.Collapsed;
            _rockfallCount++;
            if (node.OpensShortcutId >= 0)
            {
                _unlockedShortcuts.Add(node.OpensShortcutId);
            }

            return true;
        }

        /// <summary>Excavates a shortcut in a cave cell; may introduce groundwater flooding if hitting an aquifer.</summary>
        /// <remarks>
        /// Pre: <paramref name="cellId"/> exists.
        /// Post: marks cell flooded when <paramref name="hitsAquifer"/> is true; refuses flooding when no higher dry cell exists.
        /// Side effects: mutates cell flood state when flooding occurs.
        /// </remarks>
        public bool TryExcavateAndSeep(int cellId, bool hitsAquifer)
        {
            Contract.Requires(_cells.ContainsKey(cellId), "unknown cellId");
            if (!hitsAquifer)
            {
                return true;
            }

            if (!HasDryHighRoadAbove(_cells[cellId].ElevationDm))
            {
                return false;
            }

            _flooded[cellId] = true;
            return true;
        }

        /// <summary>Accumulates flammable gas in a cell only if the cell has an active gas source.</summary>
        /// <remarks>
        /// Pre: <paramref name="cellId"/> exists; <paramref name="amountPermille"/> &gt;= 0.
        /// Post: returns true and clamps concentration to 1000 iff <c>HasGasSource</c> is true.
        /// Side effects: mutates gas concentration for the cell.
        /// </remarks>
        public bool AccumulateGas(int cellId, int amountPermille)
        {
            Contract.Requires(_cells.ContainsKey(cellId), "unknown cellId");
            Contract.Requires(amountPermille >= 0, "amountPermille must be >= 0");
            if (!_cells[cellId].HasGasSource)
            {
                return false;
            }

            long next = (long)_gasPermille[cellId] + amountPermille;
            _gasPermille[cellId] = next > TerrainExposureImmunityMatrix.PermilleBase
                ? TerrainExposureImmunityMatrix.PermilleBase
                : (int)next;
            return true;
        }

        /// <summary>Attempts to ignite accumulated gas (requires BOTH oxidizer and concentration &gt;= threshold).</summary>
        /// <remarks>
        /// Pre: <paramref name="cellId"/> exists.
        /// Post: returns true, zeroes gas, and increments <see cref="ExplosionCount"/> iff ignitable.
        /// Side effects: clears gas concentration and increments explosion counter when ignited.
        /// </remarks>
        public bool TryIgniteGas(int cellId)
        {
            Contract.Requires(_cells.ContainsKey(cellId), "unknown cellId");
            CaveCellConfig cfg = _cells[cellId];
            if (!cfg.HasGasSource || !cfg.HasOxidizer || _gasPermille[cellId] < cfg.IgnitionThresholdPermille)
            {
                return false;
            }

            _gasPermille[cellId] = 0;
            _explosionCount++;
            return true;
        }

        private bool HasDryHighRoadAbove(int floodedElevationDm)
        {
            foreach (KeyValuePair<int, CaveCellConfig> kvp in _cells)
            {
                if (kvp.Value.ElevationDm > floodedElevationDm && !_flooded[kvp.Key])
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Deterministic 3D integer vector (fixed-point millimeters per second or decimeters) for <c>deep_sea</c>.</summary>
    /// <remarks>Pre: none. Post: immutable 3D integer vector. Side effects: none.</remarks>
    public readonly struct IntVec3
    {
        /// <summary>Creates a 3D integer vector.</summary>
        /// <remarks>Pre: none. Post: exact integer components stored. Side effects: none.</remarks>
        public IntVec3(int x, int y, int z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        /// <summary>X component.</summary>
        /// <remarks>Pre: none. Post: int value. Side effects: none.</remarks>
        public int X { get; }

        /// <summary>Y component (vertical / depth axis).</summary>
        /// <remarks>Pre: none. Post: int value. Side effects: none.</remarks>
        public int Y { get; }

        /// <summary>Z component.</summary>
        /// <remarks>Pre: none. Post: int value. Side effects: none.</remarks>
        public int Z { get; }

        /// <summary>Zero vector.</summary>
        /// <remarks>Pre: none. Post: (0, 0, 0). Side effects: none.</remarks>
        public static IntVec3 Zero => new IntVec3(0, 0, 0);
    }

    /// <summary>Immutable descriptor of one 3D current volume in <c>deep_sea</c> (P3-56).</summary>
    /// <remarks>
    /// Pre: bounds satisfy min &lt;= max; leeAttenuationPermille in 0..1000.
    /// Post: immutable integer volume descriptor.
    /// Side effects: none.
    /// </remarks>
    public readonly struct DeepSeaCurrentZone
    {
        /// <summary>Creates a 3D deep-sea current zone.</summary>
        /// <remarks>
        /// Pre: bounds min &lt;= max; <paramref name="leeAttenuationPermille"/> in 0..1000.
        /// Post: immutable current zone.
        /// Side effects: none.
        /// </remarks>
        public DeepSeaCurrentZone(
            int zoneId,
            int minX, int maxX,
            int minY, int maxY,
            int minZ, int maxZ,
            IntVec3 velocityMmPerSec,
            bool isHydrothermalUpdraft,
            bool hasHeatSource,
            bool isDoorwayCalmZone,
            bool isLeeShelter,
            int leeAttenuationPermille)
        {
            Contract.Requires(minX <= maxX && minY <= maxY && minZ <= maxZ, "zone bounds must satisfy min <= max");
            Contract.Requires(leeAttenuationPermille >= 0 && leeAttenuationPermille <= TerrainExposureImmunityMatrix.PermilleBase,
                "leeAttenuationPermille must be in 0..1000");

            ZoneId = zoneId;
            MinX = minX;
            MaxX = maxX;
            MinY = minY;
            MaxY = maxY;
            MinZ = minZ;
            MaxZ = maxZ;
            VelocityMmPerSec = velocityMmPerSec;
            IsHydrothermalUpdraft = isHydrothermalUpdraft;
            HasHeatSource = hasHeatSource;
            IsDoorwayCalmZone = isDoorwayCalmZone;
            IsLeeShelter = isLeeShelter;
            LeeAttenuationPermille = leeAttenuationPermille;
        }

        /// <summary>Unique zone identifier.</summary>
        /// <remarks>Pre: none. Post: int id. Side effects: none.</remarks>
        public int ZoneId { get; }

        /// <summary>Minimum X bound (decimeters).</summary>
        /// <remarks>Pre: none. Post: int bound. Side effects: none.</remarks>
        public int MinX { get; }

        /// <summary>Maximum X bound (decimeters).</summary>
        /// <remarks>Pre: none. Post: int bound. Side effects: none.</remarks>
        public int MaxX { get; }

        /// <summary>Minimum Y bound (depth, decimeters).</summary>
        /// <remarks>Pre: none. Post: int bound. Side effects: none.</remarks>
        public int MinY { get; }

        /// <summary>Maximum Y bound (depth, decimeters).</summary>
        /// <remarks>Pre: none. Post: int bound. Side effects: none.</remarks>
        public int MaxY { get; }

        /// <summary>Minimum Z bound (decimeters).</summary>
        /// <remarks>Pre: none. Post: int bound. Side effects: none.</remarks>
        public int MinZ { get; }

        /// <summary>Maximum Z bound (decimeters).</summary>
        /// <remarks>Pre: none. Post: int bound. Side effects: none.</remarks>
        public int MaxZ { get; }

        /// <summary>Raw integer current velocity vector in millimeters per second.</summary>
        /// <remarks>Pre: none. Post: <see cref="IntVec3"/>. Side effects: none.</remarks>
        public IntVec3 VelocityMmPerSec { get; }

        /// <summary>True if this volume represents a hydrothermal updraft vent.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsHydrothermalUpdraft { get; }

        /// <summary>True if an active heat source powers the vent (required for updrafts).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool HasHeatSource { get; }

        /// <summary>True for doorway calm zones where current push is completely zeroed.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsDoorwayCalmZone { get; }

        /// <summary>True for lee shelters that attenuate incoming flow.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsLeeShelter { get; }

        /// <summary>Permille factor applied to velocity inside a lee shelter (0 = full stop, 1000 = no attenuation).</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int LeeAttenuationPermille { get; }

        /// <summary>Checks whether the integer coordinate <paramref name="positionDm"/> lies inside this volume (inclusive).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool Contains(in IntVec3 positionDm)
        {
            return positionDm.X >= MinX && positionDm.X <= MaxX
                && positionDm.Y >= MinY && positionDm.Y <= MaxY
                && positionDm.Z >= MinZ && positionDm.Z <= MaxZ;
        }
    }

    /// <summary>Sampled result of evaluating the 3D integer current field at a position inside <c>deep_sea</c>.</summary>
    /// <remarks>Pre: returned by <see cref="DeepSeaDungeonStateMachine.SampleCurrentField"/>. Post: immutable value. Side effects: none.</remarks>
    public readonly struct DeepSeaMotionSample
    {
        /// <summary>Creates a deep-sea motion sample.</summary>
        /// <remarks>Pre: oxygenDrainPermillePerSec is always 0 inside independent dungeon rooms. Post: immutable sample. Side effects: none.</remarks>
        public DeepSeaMotionSample(
            IntVec3 netVelocityMmPerSec,
            bool insideDoorwayCalmZone,
            bool insideLeeShelter,
            int oxygenDrainPermillePerSec,
            int depthCueSign)
        {
            Contract.Requires(oxygenDrainPermillePerSec == 0, "deep_sea independent dungeon rooms never drain oxygen");
            NetVelocityMmPerSec = netVelocityMmPerSec;
            InsideDoorwayCalmZone = insideDoorwayCalmZone;
            InsideLeeShelter = insideLeeShelter;
            OxygenDrainPermillePerSec = oxygenDrainPermillePerSec;
            DepthCueSign = depthCueSign;
        }

        /// <summary>Net deterministic integer current velocity in mm/s.</summary>
        /// <remarks>Pre: none. Post: <see cref="IntVec3"/>. Side effects: none.</remarks>
        public IntVec3 NetVelocityMmPerSec { get; }

        /// <summary>True when sampling inside a doorway calm zone (net velocity forced to zero).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool InsideDoorwayCalmZone { get; }

        /// <summary>True when at least one lee shelter attenuated the flow.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool InsideLeeShelter { get; }

        /// <summary>Oxygen drain rate per second inside the room (always 0 per underwater.md &amp; P3-50).</summary>
        /// <remarks>Pre: none. Post: always 0. Side effects: none.</remarks>
        public int OxygenDrainPermillePerSec { get; }

        /// <summary>3D vertical depth telegraph cue: -1 below, 0 level, +1 above.</summary>
        /// <remarks>Pre: none. Post: -1, 0, or 1. Side effects: none.</remarks>
        public int DepthCueSign { get; }
    }

    /// <summary>
    /// Pure C# state machine for P3-56 (<c>deep_sea</c>): 3D integer/fixed-point current field,
    /// doorway calm zone, lee shelter attenuation, heat-gated hydrothermal updrafts,
    /// silt clouds, and guaranteed zero oxygen drain inside the independent dungeon room.
    /// </summary>
    /// <remarks>
    /// Pre: instantiate with zero or more <see cref="DeepSeaCurrentZone"/> entries.
    /// Post: pure integer math; zero oxygen drain regardless of immunity status.
    /// Side effects: mutates seabed silt-cloud expiration timestamps.
    /// </remarks>
    public sealed class DeepSeaDungeonStateMachine
    {
        private readonly List<DeepSeaCurrentZone> _zones = new List<DeepSeaCurrentZone>();
        private readonly Dictionary<int, long> _siltCloudExpiresAtMs = new Dictionary<int, long>();

        /// <summary>Creates a new <c>deep_sea</c> dungeon state machine.</summary>
        /// <remarks>
        /// Pre: <paramref name="zones"/> non-null.
        /// Post: deterministic 3D integer current field initialized.
        /// Side effects: copies zone definitions into internal list.
        /// </remarks>
        public DeepSeaDungeonStateMachine(IReadOnlyList<DeepSeaCurrentZone> zones)
        {
            Contract.Requires(zones != null, "zones must not be null");
            for (int i = 0; i < zones.Count; i++)
            {
                _zones.Add(zones[i]);
            }
        }

        /// <summary>Canonical terrain identifier (<c>deep_sea</c>).</summary>
        /// <remarks>Pre: none. Post: returns "deep_sea". Side effects: none.</remarks>
        public string TerrainId => "deep_sea";

        /// <summary>Always true inside the independent <c>deep_sea</c> dungeon (aligned with P3-50 <see cref="TerrainMovementLimitFlags.NoOxygenDrainInDungeon"/>).</summary>
        /// <remarks>Pre: none. Post: always true. Side effects: none.</remarks>
        public bool IsOxygenDrainDisabledInRoom => true;

        /// <summary>Samples the net 3D integer current velocity and calm/oxygen rules at <paramref name="positionDm"/>.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: Doorway calm zones force velocity to zero; hydrothermal updrafts activate only when HasHeatSource is true;
        /// oxygen drain is always 0 inside the room.
        /// Side effects: none.
        /// </remarks>
        public DeepSeaMotionSample SampleCurrentField(in IntVec3 positionDm)
        {
            long sumX = 0L;
            long sumY = 0L;
            long sumZ = 0L;
            bool inCalm = false;
            bool inLee = false;
            int minLeeFactor = TerrainExposureImmunityMatrix.PermilleBase;

            for (int i = 0; i < _zones.Count; i++)
            {
                DeepSeaCurrentZone z = _zones[i];
                if (!z.Contains(positionDm))
                {
                    continue;
                }

                if (z.IsDoorwayCalmZone)
                {
                    inCalm = true;
                    break;
                }

                if (z.IsLeeShelter)
                {
                    inLee = true;
                    if (z.LeeAttenuationPermille < minLeeFactor)
                    {
                        minLeeFactor = z.LeeAttenuationPermille;
                    }
                }

                if (z.IsHydrothermalUpdraft && !z.HasHeatSource)
                {
                    continue;
                }

                sumX += z.VelocityMmPerSec.X;
                sumY += z.VelocityMmPerSec.Y;
                sumZ += z.VelocityMmPerSec.Z;
            }

            if (inCalm)
            {
                return new DeepSeaMotionSample(IntVec3.Zero, true, false, 0, 0);
            }

            if (inLee)
            {
                sumX = (sumX * minLeeFactor) / TerrainExposureImmunityMatrix.PermilleBase;
                sumY = (sumY * minLeeFactor) / TerrainExposureImmunityMatrix.PermilleBase;
                sumZ = (sumZ * minLeeFactor) / TerrainExposureImmunityMatrix.PermilleBase;
            }

            int depthCue = sumY > 0L ? 1 : (sumY < 0L ? -1 : 0);
            return new DeepSeaMotionSample(
                new IntVec3((int)sumX, (int)sumY, (int)sumZ),
                false,
                inLee,
                0,
                depthCue);
        }

        /// <summary>Computes a 3D depth-direction cue between an actor Y position and a target threat Y position.</summary>
        /// <remarks>Pre: none. Post: -1 if threat is below actor, +1 if above, 0 if level. Side effects: none.</remarks>
        public static int GetDepthCueSign(int actorYDm, int threatYDm)
        {
            if (threatYDm > actorYDm)
            {
                return 1;
            }

            if (threatYDm < actorYDm)
            {
                return -1;
            }

            return 0;
        }

        /// <summary>Stirs up a seabed silt cloud that temporarily occludes visibility in a zone.</summary>
        /// <remarks>
        /// Pre: <paramref name="simTimeMs"/> &gt;= 0; <paramref name="durationMs"/> &gt;= 1.
        /// Post: <see cref="IsSiltCloudActive"/> returns true until <c>simTimeMs + durationMs</c>.
        /// Side effects: records silt cloud expiration timestamp for <paramref name="zoneId"/>.
        /// </remarks>
        public void TriggerSiltCloud(int zoneId, long simTimeMs, int durationMs)
        {
            Contract.Requires(simTimeMs >= 0L, "simTimeMs must be >= 0");
            Contract.Requires(durationMs >= 1, "durationMs must be >= 1");
            _siltCloudExpiresAtMs[zoneId] = simTimeMs + durationMs;
        }

        /// <summary>Checks whether a silt cloud is active in <paramref name="zoneId"/> at <paramref name="simTimeMs"/>.</summary>
        /// <remarks>Pre: <paramref name="simTimeMs"/> &gt;= 0. Post: bool. Side effects: none.</remarks>
        public bool IsSiltCloudActive(int zoneId, long simTimeMs)
        {
            Contract.Requires(simTimeMs >= 0L, "simTimeMs must be >= 0");
            return _siltCloudExpiresAtMs.TryGetValue(zoneId, out long expiresAt) && simTimeMs < expiresAt;
        }
    }
}
