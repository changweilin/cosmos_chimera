using System;
using System.Collections.Generic;
using System.Text;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Net.Api
{
    /// <summary>Disposition decided by the authoritative host when reconciling post-handshake planDiscrete and SettlementPlanner.Hash.</summary>
    /// <remarks>Pre: none. Post: stable enum values; hash drift triggers host override rather than rejection per netcode.md. Side effects: none.</remarks>
    public enum WorldSyncDisposition
    {
        /// <summary>Both planDiscrete and SettlementPlanner.Hash matched locally; no override payload required.</summary>
        MatchedLocal = 0,

        /// <summary>planDiscrete drifted across backends; host transmits authoritative discrete run plan.</summary>
        OverridePlanOnly = 1,

        /// <summary>SettlementPlanner.Hash drifted across backends; host transmits authoritative settlement layout.</summary>
        OverrideSettlementOnly = 2,

        /// <summary>Both planDiscrete and SettlementPlanner.Hash drifted; host transmits both authoritative payloads.</summary>
        OverrideBoth = 3,

        /// <summary>Rejected because packet epoch is older than the client's already-applied epoch.</summary>
        RejectedEpochStale = 4,

        /// <summary>Rejected because wire payload failed structural, bounds, or digest integrity checks.</summary>
        RejectedInvalidPayload = 5,
    }

    /// <summary>Discrete region entry in an authoritative run plan (integer-only, zero float drift).</summary>
    /// <remarks>Pre: regionIndex &gt;= 0; themeId non-empty. Post: immutable value struct. Side effects: none.</remarks>
    public readonly struct AuthoritativeRegionEntry
    {
        /// <summary>Creates an authoritative region entry.</summary>
        /// <remarks>
        /// Pre: regionIndex &gt;= 0; tier &gt;= 0; hops &gt;= 0; themeId non-empty.
        /// Post: immutable struct initialized.
        /// Side effects: none.
        /// </remarks>
        public AuthoritativeRegionEntry(int regionIndex, string themeId, string affixId, int tier, int hops)
        {
            Contract.Requires(regionIndex >= 0, "regionIndex must be >= 0");
            Contract.Requires(!string.IsNullOrWhiteSpace(themeId), "themeId is required");
            Contract.Requires(tier >= 0, "tier must be >= 0");
            Contract.Requires(hops >= 0, "hops must be >= 0");

            RegionIndex = regionIndex;
            ThemeId = themeId.Trim();
            AffixId = string.IsNullOrWhiteSpace(affixId) ? string.Empty : affixId.Trim();
            Tier = tier;
            Hops = hops;
        }

        /// <summary>Zero-based region index in the planet graph.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RegionIndex { get; }

        /// <summary>Region theme identifier.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string ThemeId { get; }

        /// <summary>Optional region affix identifier, or empty.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string AffixId { get; }

        /// <summary>Danger tier (0..2).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Tier { get; }

        /// <summary>Graph hop distance from landing region.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Hops { get; }
    }

    /// <summary>Discrete creature spawn entry in an authoritative run plan.</summary>
    /// <remarks>Pre: regionIndex &gt;= 0; creatureId non-empty. Post: immutable value struct. Side effects: none.</remarks>
    public readonly struct AuthoritativeSpawnEntry
    {
        /// <summary>Creates an authoritative spawn entry.</summary>
        /// <remarks>
        /// Pre: spawnIndex &gt;= 0; regionIndex &gt;= 0; groupIndex &gt;= 0; creatureId non-empty; roleCode &gt;= 0.
        /// Post: immutable struct initialized.
        /// Side effects: none.
        /// </remarks>
        public AuthoritativeSpawnEntry(int spawnIndex, int regionIndex, int groupIndex, int roleCode, string creatureId)
        {
            Contract.Requires(spawnIndex >= 0, "spawnIndex must be >= 0");
            Contract.Requires(regionIndex >= 0, "regionIndex must be >= 0");
            Contract.Requires(groupIndex >= 0, "groupIndex must be >= 0");
            Contract.Requires(roleCode >= 0, "roleCode must be >= 0");
            Contract.Requires(!string.IsNullOrWhiteSpace(creatureId), "creatureId is required");

            SpawnIndex = spawnIndex;
            RegionIndex = regionIndex;
            GroupIndex = groupIndex;
            RoleCode = roleCode;
            CreatureId = creatureId.Trim();
        }

        /// <summary>Deterministic spawn index.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int SpawnIndex { get; }

        /// <summary>Owning region index.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RegionIndex { get; }

        /// <summary>Spawn group index inside the region.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int GroupIndex { get; }

        /// <summary>Numeric SpawnRole enum value.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RoleCode { get; }

        /// <summary>Canonical creature species identifier.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string CreatureId { get; }
    }

    /// <summary>Authoritative discrete run plan (planDiscrete) transmitted by host when client hash drifts.</summary>
    /// <remarks>Pre: seed &gt; 0; planetTypeId and chainId non-empty; generatorVersion &gt; 0. Post: immutable with deterministic FNV-1a hash. Side effects: none.</remarks>
    public sealed class AuthoritativeDiscreteRunPlan
    {
        private readonly int[] _mainRoute;
        private readonly AuthoritativeRegionEntry[] _regions;
        private readonly AuthoritativeSpawnEntry[] _spawns;

        /// <summary>Creates an authoritative discrete run plan.</summary>
        /// <remarks>
        /// Pre: seed &gt; 0; generatorVersion &gt; 0; planetTypeId and chainId non-empty; landingRegion and bossRegion &gt;= 0.
        /// Post: defensive copies stored and PlanDiscreteHash computed deterministically.
        /// Side effects: none.
        /// </remarks>
        public AuthoritativeDiscreteRunPlan(
            ulong seed,
            int generatorVersion,
            string planetTypeId,
            string chainId,
            int landingRegion,
            int bossRegion,
            IReadOnlyList<int> mainRoute,
            IReadOnlyList<AuthoritativeRegionEntry> regions,
            IReadOnlyList<AuthoritativeSpawnEntry> spawns)
        {
            Contract.Requires(seed > 0UL, "seed must be > 0");
            Contract.Requires(generatorVersion > 0, "generatorVersion must be > 0");
            Contract.Requires(!string.IsNullOrWhiteSpace(planetTypeId), "planetTypeId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(chainId), "chainId is required");
            Contract.Requires(landingRegion >= 0, "landingRegion must be >= 0");
            Contract.Requires(bossRegion >= 0, "bossRegion must be >= 0");
            Contract.Requires(mainRoute != null, "mainRoute is required");
            Contract.Requires(regions != null, "regions is required");
            Contract.Requires(spawns != null, "spawns is required");

            Seed = seed;
            GeneratorVersion = generatorVersion;
            PlanetTypeId = planetTypeId.Trim();
            ChainId = chainId.Trim();
            LandingRegion = landingRegion;
            BossRegion = bossRegion;

            _mainRoute = CopyArray(mainRoute);
            _regions = CopyArray(regions);
            _spawns = CopyArray(spawns);
            PlanDiscreteHash = ComputePlanDiscreteHash();
        }

        /// <summary>Authoritative 64-bit planet seed.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public ulong Seed { get; }

        /// <summary>Authoritative world generator version.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int GeneratorVersion { get; }

        /// <summary>Authoritative planet type identifier.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string PlanetTypeId { get; }

        /// <summary>Authoritative quest chain identifier.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string ChainId { get; }

        /// <summary>Landing region index.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int LandingRegion { get; }

        /// <summary>Boss region index.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int BossRegion { get; }

        /// <summary>Ordered region indices along the main route.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<int> MainRoute => _mainRoute;

        /// <summary>Discrete regions in the planet plan.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<AuthoritativeRegionEntry> Regions => _regions;

        /// <summary>Discrete creature spawns in the planet plan.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<AuthoritativeSpawnEntry> Spawns => _spawns;

        /// <summary>Deterministic 64-bit FNV-1a hash of the discrete run plan.</summary>
        /// <remarks>Pre: none. Post: identical plans always yield the same hash. Side effects: none.</remarks>
        public ulong PlanDiscreteHash { get; }

        /// <summary>Recomputes the deterministic 64-bit FNV-1a hash of this plan.</summary>
        /// <remarks>Pre: none. Post: returns identical value to PlanDiscreteHash. Side effects: none.</remarks>
        public ulong ComputePlanDiscreteHash()
        {
            ulong h = AuthoritativeWorldSyncHasher.OffsetBasis64;
            h = AuthoritativeWorldSyncHasher.MixUInt64(h, Seed);
            h = AuthoritativeWorldSyncHasher.MixInt32(h, GeneratorVersion);
            h = AuthoritativeWorldSyncHasher.MixString(h, PlanetTypeId);
            h = AuthoritativeWorldSyncHasher.MixString(h, ChainId);
            h = AuthoritativeWorldSyncHasher.MixInt32(h, LandingRegion);
            h = AuthoritativeWorldSyncHasher.MixInt32(h, BossRegion);
            h = AuthoritativeWorldSyncHasher.MixInt32(h, _mainRoute.Length);
            for (int i = 0; i < _mainRoute.Length; i++)
            {
                h = AuthoritativeWorldSyncHasher.MixInt32(h, _mainRoute[i]);
            }

            h = AuthoritativeWorldSyncHasher.MixInt32(h, _regions.Length);
            for (int i = 0; i < _regions.Length; i++)
            {
                AuthoritativeRegionEntry r = _regions[i];
                h = AuthoritativeWorldSyncHasher.MixInt32(h, r.RegionIndex);
                h = AuthoritativeWorldSyncHasher.MixString(h, r.ThemeId);
                h = AuthoritativeWorldSyncHasher.MixString(h, r.AffixId);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, r.Tier);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, r.Hops);
            }

            h = AuthoritativeWorldSyncHasher.MixInt32(h, _spawns.Length);
            for (int i = 0; i < _spawns.Length; i++)
            {
                AuthoritativeSpawnEntry s = _spawns[i];
                h = AuthoritativeWorldSyncHasher.MixInt32(h, s.SpawnIndex);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, s.RegionIndex);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, s.GroupIndex);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, s.RoleCode);
                h = AuthoritativeWorldSyncHasher.MixString(h, s.CreatureId);
            }

            return h;
        }

        private static T[] CopyArray<T>(IReadOnlyList<T> source)
        {
            if (source.Count == 0)
            {
                return Array.Empty<T>();
            }

            var arr = new T[source.Count];
            for (int i = 0; i < source.Count; i++)
            {
                arr[i] = source[i];
            }

            return arr;
        }
    }

    /// <summary>Integer-millimeter quantized settlement piece eliminating cross-backend floating-point drift.</summary>
    /// <remarks>Pre: pieceId non-empty; footprint dimensions &gt; 0. Post: immutable struct. Side effects: none.</remarks>
    public readonly struct AuthoritativeSettlementPiece
    {
        /// <summary>Creates a quantized settlement structure or wall piece.</summary>
        /// <remarks>
        /// Pre: pieceId non-empty; pieceKind &gt;= 0; footprintWidthMm and footprintDepthMm &gt; 0.
        /// Post: yawMillideg normalized to 0..359999.
        /// Side effects: none.
        /// </remarks>
        public AuthoritativeSettlementPiece(
            string pieceId,
            int pieceKind,
            int posXMm,
            int posYMm,
            int posZMm,
            int yawMillideg,
            int footprintWidthMm,
            int footprintDepthMm)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(pieceId), "pieceId is required");
            Contract.Requires(pieceKind >= 0, "pieceKind must be >= 0");
            Contract.Requires(footprintWidthMm > 0, "footprintWidthMm must be > 0");
            Contract.Requires(footprintDepthMm > 0, "footprintDepthMm must be > 0");

            PieceId = pieceId.Trim();
            PieceKind = pieceKind;
            PosXMm = posXMm;
            PosYMm = posYMm;
            PosZMm = posZMm;
            int normalizedYaw = yawMillideg % 360000;
            YawMillideg = normalizedYaw < 0 ? normalizedYaw + 360000 : normalizedYaw;
            FootprintWidthMm = footprintWidthMm;
            FootprintDepthMm = footprintDepthMm;
        }

        /// <summary>Unique structure/prop piece identifier inside the settlement.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string PieceId { get; }

        /// <summary>Numeric structure kind (building, wall, gate, crop plot, beacon).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PieceKind { get; }

        /// <summary>Quantized world X coordinate in millimeters.</summary>
        /// <remarks>Pre: none. Post: integer millimeters. Side effects: none.</remarks>
        public int PosXMm { get; }

        /// <summary>Quantized world Y coordinate in millimeters.</summary>
        /// <remarks>Pre: none. Post: integer millimeters. Side effects: none.</remarks>
        public int PosYMm { get; }

        /// <summary>Quantized world Z coordinate in millimeters.</summary>
        /// <remarks>Pre: none. Post: integer millimeters. Side effects: none.</remarks>
        public int PosZMm { get; }

        /// <summary>Quantized yaw rotation in millidegrees (0..359999).</summary>
        /// <remarks>Pre: none. Post: in 0..359999. Side effects: none.</remarks>
        public int YawMillideg { get; }

        /// <summary>Footprint width in millimeters.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int FootprintWidthMm { get; }

        /// <summary>Footprint depth in millimeters.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int FootprintDepthMm { get; }
    }

    /// <summary>Authoritative settlement layout transmitted by host when SettlementPlanner.Hash drifts.</summary>
    /// <remarks>Pre: settlementGeneratorVersion &gt; 0; safeZoneRadiusMm &gt;= 0; pieces non-null. Post: immutable with deterministic hash. Side effects: none.</remarks>
    public sealed class AuthoritativeSettlementLayout
    {
        private readonly AuthoritativeSettlementPiece[] _pieces;

        /// <summary>Creates an authoritative settlement layout payload.</summary>
        /// <remarks>
        /// Pre: settlementGeneratorVersion &gt; 0; safeZoneRadiusMm &gt;= 0; pieces non-null.
        /// Post: AllowPvpInSafeZone defaults to true per multiplayer.md; SettlementLayoutHash computed deterministically.
        /// Side effects: none.
        /// </remarks>
        public AuthoritativeSettlementLayout(
            int settlementGeneratorVersion,
            int regionIndex,
            int safeZoneRadiusMm,
            bool allowPvpInSafeZone,
            IReadOnlyList<AuthoritativeSettlementPiece> pieces)
        {
            Contract.Requires(settlementGeneratorVersion > 0, "settlementGeneratorVersion must be > 0");
            Contract.Requires(regionIndex >= 0, "regionIndex must be >= 0");
            Contract.Requires(safeZoneRadiusMm >= 0, "safeZoneRadiusMm must be >= 0");
            Contract.Requires(pieces != null, "pieces is required");

            SettlementGeneratorVersion = settlementGeneratorVersion;
            RegionIndex = regionIndex;
            SafeZoneRadiusMm = safeZoneRadiusMm;
            AllowPvpInSafeZone = allowPvpInSafeZone;

            if (pieces.Count == 0)
            {
                _pieces = Array.Empty<AuthoritativeSettlementPiece>();
            }
            else
            {
                _pieces = new AuthoritativeSettlementPiece[pieces.Count];
                for (int i = 0; i < pieces.Count; i++)
                {
                    _pieces[i] = pieces[i];
                }
            }

            SettlementLayoutHash = ComputeSettlementHash();
        }

        /// <summary>SettlementPlanner generator version (aligned with SettlementPlanner.GeneratorVersion).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int SettlementGeneratorVersion { get; }

        /// <summary>Region index hosting this settlement.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RegionIndex { get; }

        /// <summary>Safe zone radius in integer millimeters.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int SafeZoneRadiusMm { get; }

        /// <summary>Whether PvP arena duels are permitted inside settlement safe zones (true per multiplayer.md).</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool AllowPvpInSafeZone { get; }

        /// <summary>Quantized settlement pieces.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<AuthoritativeSettlementPiece> Pieces => _pieces;

        /// <summary>Deterministic 64-bit FNV-1a hash corresponding to SettlementPlanner.Hash.</summary>
        /// <remarks>Pre: none. Post: stable across backends. Side effects: none.</remarks>
        public ulong SettlementLayoutHash { get; }

        /// <summary>Recomputes the deterministic 64-bit FNV-1a settlement layout hash.</summary>
        /// <remarks>Pre: none. Post: equals SettlementLayoutHash. Side effects: none.</remarks>
        public ulong ComputeSettlementHash()
        {
            ulong h = AuthoritativeWorldSyncHasher.OffsetBasis64;
            h = AuthoritativeWorldSyncHasher.MixInt32(h, SettlementGeneratorVersion);
            h = AuthoritativeWorldSyncHasher.MixInt32(h, RegionIndex);
            h = AuthoritativeWorldSyncHasher.MixInt32(h, SafeZoneRadiusMm);
            h = AuthoritativeWorldSyncHasher.MixInt32(h, AllowPvpInSafeZone ? 1 : 0);
            h = AuthoritativeWorldSyncHasher.MixInt32(h, _pieces.Length);
            for (int i = 0; i < _pieces.Length; i++)
            {
                AuthoritativeSettlementPiece p = _pieces[i];
                h = AuthoritativeWorldSyncHasher.MixString(h, p.PieceId);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, p.PieceKind);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, p.PosXMm);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, p.PosYMm);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, p.PosZMm);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, p.YawMillideg);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, p.FootprintWidthMm);
                h = AuthoritativeWorldSyncHasher.MixInt32(h, p.FootprintDepthMm);
            }

            return h;
        }
    }

    /// <summary>Post-generation hash report sent by a client to the authoritative host.</summary>
    /// <remarks>Pre: peerId &gt; 0; epoch &gt; 0. Post: immutable struct. Side effects: none.</remarks>
    public readonly struct ClientWorldHashReport
    {
        /// <summary>Creates a client world hash report.</summary>
        /// <remarks>
        /// Pre: peerId &gt; 0; epoch &gt; 0; generatorVersion &gt; 0.
        /// Post: immutable struct initialized.
        /// Side effects: none.
        /// </remarks>
        public ClientWorldHashReport(
            int peerId,
            ulong epoch,
            int generatorVersion,
            ulong clientPlanDiscreteHash,
            ulong clientSettlementLayoutHash)
        {
            Contract.Requires(peerId > 0, "peerId must be > 0");
            Contract.Requires(epoch > 0UL, "epoch must be > 0");
            Contract.Requires(generatorVersion > 0, "generatorVersion must be > 0");

            PeerId = peerId;
            Epoch = epoch;
            GeneratorVersion = generatorVersion;
            ClientPlanDiscreteHash = clientPlanDiscreteHash;
            ClientSettlementLayoutHash = clientSettlementLayoutHash;
        }

        /// <summary>Sender peer identifier.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int PeerId { get; }

        /// <summary>World generation epoch identifier.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public ulong Epoch { get; }

        /// <summary>Client world generator version.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int GeneratorVersion { get; }

        /// <summary>Client-computed planDiscrete hash.</summary>
        /// <remarks>Pre: none. Post: 64-bit hash. Side effects: none.</remarks>
        public ulong ClientPlanDiscreteHash { get; }

        /// <summary>Client-computed SettlementPlanner.Hash.</summary>
        /// <remarks>Pre: none. Post: 64-bit hash. Side effects: none.</remarks>
        public ulong ClientSettlementLayoutHash { get; }
    }

    /// <summary>Host response packet carrying disposition and selective authoritative overrides.</summary>
    /// <remarks>Pre: epoch &gt; 0; disposition defined. Post: immutable packet. Side effects: none.</remarks>
    public sealed class AuthoritativeWorldSyncPacket
    {
        /// <summary>Creates an authoritative world sync response packet.</summary>
        /// <remarks>
        /// Pre: epoch &gt; 0; disposition defined; override payloads match disposition requirements.
        /// Post: immutable packet initialized.
        /// Side effects: none.
        /// </remarks>
        public AuthoritativeWorldSyncPacket(
            ulong epoch,
            WorldSyncDisposition disposition,
            ulong authoritativePlanHash,
            ulong authoritativeSettlementHash,
            AuthoritativeDiscreteRunPlan planOverride = null,
            AuthoritativeSettlementLayout settlementOverride = null)
        {
            Contract.Requires(epoch > 0UL, "epoch must be > 0");
            Contract.Requires(Enum.IsDefined(typeof(WorldSyncDisposition), disposition), "disposition must be defined");

            Epoch = epoch;
            Disposition = disposition;
            AuthoritativePlanHash = authoritativePlanHash;
            AuthoritativeSettlementHash = authoritativeSettlementHash;
            PlanOverride = planOverride;
            SettlementOverride = settlementOverride;
        }

        /// <summary>Authoritative world epoch.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public ulong Epoch { get; }

        /// <summary>Sync disposition (MatchedLocal or selective Override*).</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public WorldSyncDisposition Disposition { get; }

        /// <summary>Host authoritative planDiscrete hash.</summary>
        /// <remarks>Pre: none. Post: 64-bit hash. Side effects: none.</remarks>
        public ulong AuthoritativePlanHash { get; }

        /// <summary>Host authoritative SettlementPlanner.Hash.</summary>
        /// <remarks>Pre: none. Post: 64-bit hash. Side effects: none.</remarks>
        public ulong AuthoritativeSettlementHash { get; }

        /// <summary>Non-null when Disposition includes plan override.</summary>
        /// <remarks>Pre: none. Post: null or authoritative run plan. Side effects: none.</remarks>
        public AuthoritativeDiscreteRunPlan PlanOverride { get; }

        /// <summary>Non-null when Disposition includes settlement override.</summary>
        /// <remarks>Pre: none. Post: null or authoritative settlement layout. Side effects: none.</remarks>
        public AuthoritativeSettlementLayout SettlementOverride { get; }
    }

    /// <summary>Deterministic 64-bit FNV-1a hasher shared across world-plan and snapshot contracts.</summary>
    /// <remarks>Pre: none. Post: endian-independent deterministic mixing functions. Side effects: none.</remarks>
    public static class AuthoritativeWorldSyncHasher
    {
        /// <summary>FNV-1a 64-bit offset basis.</summary>
        /// <remarks>Pre: none. Post: constant 14695981039346656037UL. Side effects: none.</remarks>
        public const ulong OffsetBasis64 = 14695981039346656037UL;

        /// <summary>FNV-1a 64-bit prime.</summary>
        /// <remarks>Pre: none. Post: constant 1099511628211UL. Side effects: none.</remarks>
        public const ulong Prime64 = 1099511628211UL;

        /// <summary>Mixes a 32-bit signed integer into an FNV-1a hash in little-endian byte order.</summary>
        /// <remarks>Pre: none. Post: deterministic updated hash. Side effects: none.</remarks>
        public static ulong MixInt32(ulong hash, int value)
        {
            unchecked
            {
                uint u = (uint)value;
                hash = (hash ^ (u & 0xFFU)) * Prime64;
                hash = (hash ^ ((u >> 8) & 0xFFU)) * Prime64;
                hash = (hash ^ ((u >> 16) & 0xFFU)) * Prime64;
                hash = (hash ^ ((u >> 24) & 0xFFU)) * Prime64;
                return hash;
            }
        }

        /// <summary>Mixes a 64-bit unsigned integer into an FNV-1a hash in little-endian byte order.</summary>
        /// <remarks>Pre: none. Post: deterministic updated hash. Side effects: none.</remarks>
        public static ulong MixUInt64(ulong hash, ulong value)
        {
            unchecked
            {
                for (int shift = 0; shift < 64; shift += 8)
                {
                    hash = (hash ^ ((value >> shift) & 0xFFUL)) * Prime64;
                }

                return hash;
            }
        }

        /// <summary>Mixes a UTF-8 string (length-prefixed) into an FNV-1a hash.</summary>
        /// <remarks>Pre: none. Post: deterministic updated hash. Side effects: none.</remarks>
        public static ulong MixString(ulong hash, string value)
        {
            string s = value ?? string.Empty;
            byte[] bytes = Encoding.UTF8.GetBytes(s);
            hash = MixInt32(hash, bytes.Length);
            return MixBytes(hash, bytes, 0, bytes.Length);
        }

        /// <summary>Mixes a slice of raw bytes into an FNV-1a hash.</summary>
        /// <remarks>Pre: data non-null; offset and count within bounds. Post: deterministic updated hash. Side effects: none.</remarks>
        public static ulong MixBytes(ulong hash, byte[] data, int offset, int count)
        {
            Contract.Requires(data != null, "data is required");
            Contract.Requires(offset >= 0 && count >= 0 && offset + count <= data.Length, "slice out of range");

            unchecked
            {
                for (int i = 0; i < count; i++)
                {
                    hash = (hash ^ data[offset + i]) * Prime64;
                }

                return hash;
            }
        }
    }

    /// <summary>Fail-closed binary wire codec for <see cref="AuthoritativeWorldSyncPacket"/>.</summary>
    /// <remarks>
    /// Pre: encoded packets respect strict element and byte caps.
    /// Post: TryDecode never throws on malformed, truncated, oversized, or tampered buffers.
    /// Side effects: none.
    /// </remarks>
    public static class AuthoritativeWorldSyncCodec
    {
        /// <summary>Wire magic "CCWS" (Cosmos Chimera World Sync).</summary>
        /// <remarks>Pre: none. Post: constant 0x43435753U. Side effects: none.</remarks>
        public const uint WireMagic = 0x43435753U;

        /// <summary>Current wire format version.</summary>
        /// <remarks>Pre: none. Post: constant 1. Side effects: none.</remarks>
        public const ushort WireVersion = 1;

        /// <summary>Maximum allowed encoded packet size in bytes (aligned with dedicated-server-config max_packet_bytes ceiling).</summary>
        /// <remarks>Pre: none. Post: constant 65536. Side effects: none.</remarks>
        public const int MaxWireBytes = 65536;

        /// <summary>Maximum allowed collection entries per array during decode to prevent OOM DoS.</summary>
        /// <remarks>Pre: none. Post: constant 512. Side effects: none.</remarks>
        public const int MaxCollectionEntries = 512;

        /// <summary>Maximum allowed UTF-8 string byte length per field.</summary>
        /// <remarks>Pre: none. Post: constant 128. Side effects: none.</remarks>
        public const int MaxStringBytes = 128;

        /// <summary>Encodes an authoritative world sync packet into a length-bounded, checksummed byte array.</summary>
        /// <remarks>
        /// Pre: packet is non-null.
        /// Post: returned bytes start with WireMagic and end with 8-byte FNV-1a checksum; length &lt;= MaxWireBytes.
        /// Side effects: none.
        /// </remarks>
        public static byte[] Encode(AuthoritativeWorldSyncPacket packet)
        {
            Contract.Requires(packet != null, "packet is required");

            var buf = new List<byte>(256);
            WriteUInt32(buf, WireMagic);
            WriteUInt16(buf, WireVersion);
            buf.Add((byte)packet.Disposition);
            byte flags = 0;
            if (packet.PlanOverride != null) flags |= 1;
            if (packet.SettlementOverride != null) flags |= 2;
            buf.Add(flags);

            WriteUInt64(buf, packet.Epoch);
            WriteUInt64(buf, packet.AuthoritativePlanHash);
            WriteUInt64(buf, packet.AuthoritativeSettlementHash);

            if (packet.PlanOverride != null)
            {
                AuthoritativeDiscreteRunPlan plan = packet.PlanOverride;
                WriteUInt64(buf, plan.Seed);
                WriteInt32(buf, plan.GeneratorVersion);
                WriteString(buf, plan.PlanetTypeId);
                WriteString(buf, plan.ChainId);
                WriteInt32(buf, plan.LandingRegion);
                WriteInt32(buf, plan.BossRegion);

                WriteInt32(buf, plan.MainRoute.Count);
                for (int i = 0; i < plan.MainRoute.Count; i++) WriteInt32(buf, plan.MainRoute[i]);

                WriteInt32(buf, plan.Regions.Count);
                for (int i = 0; i < plan.Regions.Count; i++)
                {
                    AuthoritativeRegionEntry r = plan.Regions[i];
                    WriteInt32(buf, r.RegionIndex);
                    WriteString(buf, r.ThemeId);
                    WriteString(buf, r.AffixId);
                    WriteInt32(buf, r.Tier);
                    WriteInt32(buf, r.Hops);
                }

                WriteInt32(buf, plan.Spawns.Count);
                for (int i = 0; i < plan.Spawns.Count; i++)
                {
                    AuthoritativeSpawnEntry s = plan.Spawns[i];
                    WriteInt32(buf, s.SpawnIndex);
                    WriteInt32(buf, s.RegionIndex);
                    WriteInt32(buf, s.GroupIndex);
                    WriteInt32(buf, s.RoleCode);
                    WriteString(buf, s.CreatureId);
                }
            }

            if (packet.SettlementOverride != null)
            {
                AuthoritativeSettlementLayout layout = packet.SettlementOverride;
                WriteInt32(buf, layout.SettlementGeneratorVersion);
                WriteInt32(buf, layout.RegionIndex);
                WriteInt32(buf, layout.SafeZoneRadiusMm);
                buf.Add(layout.AllowPvpInSafeZone ? (byte)1 : (byte)0);
                WriteInt32(buf, layout.Pieces.Count);
                for (int i = 0; i < layout.Pieces.Count; i++)
                {
                    AuthoritativeSettlementPiece p = layout.Pieces[i];
                    WriteString(buf, p.PieceId);
                    WriteInt32(buf, p.PieceKind);
                    WriteInt32(buf, p.PosXMm);
                    WriteInt32(buf, p.PosYMm);
                    WriteInt32(buf, p.PosZMm);
                    WriteInt32(buf, p.YawMillideg);
                    WriteInt32(buf, p.FootprintWidthMm);
                    WriteInt32(buf, p.FootprintDepthMm);
                }
            }

            byte[] payloadArr = buf.ToArray();
            ulong checksum = AuthoritativeWorldSyncHasher.MixBytes(
                AuthoritativeWorldSyncHasher.OffsetBasis64,
                payloadArr,
                0,
                payloadArr.Length);
            WriteUInt64(buf, checksum);

            byte[] finalBytes = buf.ToArray();
            Contract.Ensures(finalBytes.Length <= MaxWireBytes, "encoded world sync packet exceeded MaxWireBytes");
            return finalBytes;
        }

        /// <summary>Attempts to decode a wire buffer into an <see cref="AuthoritativeWorldSyncPacket"/> without throwing.</summary>
        /// <remarks>
        /// Pre: none (raw may be null, empty, truncated, or fuzzed).
        /// Post: returns true and non-null packet iff magic, version, bounds, and checksum all pass.
        /// Side effects: none.
        /// </remarks>
        public static bool TryDecode(byte[] raw, out AuthoritativeWorldSyncPacket packet)
        {
            packet = null;
            if (raw == null || raw.Length < 40 || raw.Length > MaxWireBytes)
            {
                return false;
            }

            int bodyLen = raw.Length - 8;
            ulong expectedChecksum = ReadUInt64Unchecked(raw, bodyLen);
            ulong actualChecksum = AuthoritativeWorldSyncHasher.MixBytes(
                AuthoritativeWorldSyncHasher.OffsetBasis64,
                raw,
                0,
                bodyLen);
            if (expectedChecksum != actualChecksum)
            {
                return false;
            }

            int cursor = 0;
            if (!TryReadUInt32(raw, bodyLen, ref cursor, out uint magic) || magic != WireMagic) return false;
            if (!TryReadUInt16(raw, bodyLen, ref cursor, out ushort version) || version != WireVersion) return false;
            if (!TryReadByte(raw, bodyLen, ref cursor, out byte dispByte)) return false;
            if (!TryReadByte(raw, bodyLen, ref cursor, out byte flags)) return false;
            if ((flags & ~3) != 0) return false;

            if (!Enum.IsDefined(typeof(WorldSyncDisposition), (int)dispByte)) return false;
            var disposition = (WorldSyncDisposition)dispByte;

            if (!TryReadUInt64(raw, bodyLen, ref cursor, out ulong epoch) || epoch == 0UL) return false;
            if (!TryReadUInt64(raw, bodyLen, ref cursor, out ulong authPlanHash)) return false;
            if (!TryReadUInt64(raw, bodyLen, ref cursor, out ulong authSettlementHash)) return false;

            AuthoritativeDiscreteRunPlan planOverride = null;
            if ((flags & 1) != 0)
            {
                if (!TryReadRunPlan(raw, bodyLen, ref cursor, out planOverride)) return false;
            }

            AuthoritativeSettlementLayout settlementOverride = null;
            if ((flags & 2) != 0)
            {
                if (!TryReadSettlement(raw, bodyLen, ref cursor, out settlementOverride)) return false;
            }

            if (cursor != bodyLen)
            {
                return false;
            }

            packet = new AuthoritativeWorldSyncPacket(
                epoch,
                disposition,
                authPlanHash,
                authSettlementHash,
                planOverride,
                settlementOverride);
            return true;
        }

        private static bool TryReadRunPlan(byte[] raw, int limit, ref int cursor, out AuthoritativeDiscreteRunPlan plan)
        {
            plan = null;
            if (!TryReadUInt64(raw, limit, ref cursor, out ulong seed) || seed == 0UL) return false;
            if (!TryReadInt32(raw, limit, ref cursor, out int genVer) || genVer <= 0) return false;
            if (!TryReadString(raw, limit, ref cursor, out string planetType) || string.IsNullOrWhiteSpace(planetType)) return false;
            if (!TryReadString(raw, limit, ref cursor, out string chainId) || string.IsNullOrWhiteSpace(chainId)) return false;
            if (!TryReadInt32(raw, limit, ref cursor, out int landing) || landing < 0) return false;
            if (!TryReadInt32(raw, limit, ref cursor, out int boss) || boss < 0) return false;

            if (!TryReadInt32(raw, limit, ref cursor, out int routeCount) || routeCount < 0 || routeCount > MaxCollectionEntries) return false;
            var route = new int[routeCount];
            for (int i = 0; i < routeCount; i++)
            {
                if (!TryReadInt32(raw, limit, ref cursor, out int idx) || idx < 0) return false;
                route[i] = idx;
            }

            if (!TryReadInt32(raw, limit, ref cursor, out int regionCount) || regionCount < 0 || regionCount > MaxCollectionEntries) return false;
            var regions = new AuthoritativeRegionEntry[regionCount];
            for (int i = 0; i < regionCount; i++)
            {
                if (!TryReadInt32(raw, limit, ref cursor, out int rIdx) || rIdx < 0) return false;
                if (!TryReadString(raw, limit, ref cursor, out string theme) || string.IsNullOrWhiteSpace(theme)) return false;
                if (!TryReadString(raw, limit, ref cursor, out string affix)) return false;
                if (!TryReadInt32(raw, limit, ref cursor, out int tier) || tier < 0) return false;
                if (!TryReadInt32(raw, limit, ref cursor, out int hops) || hops < 0) return false;
                regions[i] = new AuthoritativeRegionEntry(rIdx, theme, affix, tier, hops);
            }

            if (!TryReadInt32(raw, limit, ref cursor, out int spawnCount) || spawnCount < 0 || spawnCount > MaxCollectionEntries) return false;
            var spawns = new AuthoritativeSpawnEntry[spawnCount];
            for (int i = 0; i < spawnCount; i++)
            {
                if (!TryReadInt32(raw, limit, ref cursor, out int sIdx) || sIdx < 0) return false;
                if (!TryReadInt32(raw, limit, ref cursor, out int rIdx) || rIdx < 0) return false;
                if (!TryReadInt32(raw, limit, ref cursor, out int grp) || grp < 0) return false;
                if (!TryReadInt32(raw, limit, ref cursor, out int role) || role < 0) return false;
                if (!TryReadString(raw, limit, ref cursor, out string creatureId) || string.IsNullOrWhiteSpace(creatureId)) return false;
                spawns[i] = new AuthoritativeSpawnEntry(sIdx, rIdx, grp, role, creatureId);
            }

            plan = new AuthoritativeDiscreteRunPlan(seed, genVer, planetType, chainId, landing, boss, route, regions, spawns);
            return true;
        }

        private static bool TryReadSettlement(byte[] raw, int limit, ref int cursor, out AuthoritativeSettlementLayout layout)
        {
            layout = null;
            if (!TryReadInt32(raw, limit, ref cursor, out int genVer) || genVer <= 0) return false;
            if (!TryReadInt32(raw, limit, ref cursor, out int regionIdx) || regionIdx < 0) return false;
            if (!TryReadInt32(raw, limit, ref cursor, out int safeRadius) || safeRadius < 0) return false;
            if (!TryReadByte(raw, limit, ref cursor, out byte pvpByte) || pvpByte > 1) return false;
            if (!TryReadInt32(raw, limit, ref cursor, out int pieceCount) || pieceCount < 0 || pieceCount > MaxCollectionEntries) return false;

            var pieces = new AuthoritativeSettlementPiece[pieceCount];
            for (int i = 0; i < pieceCount; i++)
            {
                if (!TryReadString(raw, limit, ref cursor, out string pieceId) || string.IsNullOrWhiteSpace(pieceId)) return false;
                if (!TryReadInt32(raw, limit, ref cursor, out int kind) || kind < 0) return false;
                if (!TryReadInt32(raw, limit, ref cursor, out int x)) return false;
                if (!TryReadInt32(raw, limit, ref cursor, out int y)) return false;
                if (!TryReadInt32(raw, limit, ref cursor, out int z)) return false;
                if (!TryReadInt32(raw, limit, ref cursor, out int yaw)) return false;
                if (!TryReadInt32(raw, limit, ref cursor, out int w) || w <= 0) return false;
                if (!TryReadInt32(raw, limit, ref cursor, out int d) || d <= 0) return false;
                pieces[i] = new AuthoritativeSettlementPiece(pieceId, kind, x, y, z, yaw, w, d);
            }

            layout = new AuthoritativeSettlementLayout(genVer, regionIdx, safeRadius, pvpByte == 1, pieces);
            return true;
        }

        private static void WriteUInt16(List<byte> buf, ushort v)
        {
            buf.Add((byte)(v & 0xFF));
            buf.Add((byte)((v >> 8) & 0xFF));
        }

        private static void WriteInt32(List<byte> buf, int v) => WriteUInt32(buf, (uint)v);

        private static void WriteUInt32(List<byte> buf, uint v)
        {
            buf.Add((byte)(v & 0xFF));
            buf.Add((byte)((v >> 8) & 0xFF));
            buf.Add((byte)((v >> 16) & 0xFF));
            buf.Add((byte)((v >> 24) & 0xFF));
        }

        private static void WriteUInt64(List<byte> buf, ulong v)
        {
            for (int s = 0; s < 64; s += 8)
            {
                buf.Add((byte)((v >> s) & 0xFFUL));
            }
        }

        private static void WriteString(List<byte> buf, string s)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(s ?? string.Empty);
            Contract.Requires(bytes.Length <= MaxStringBytes, "string exceeds MaxStringBytes");
            WriteUInt16(buf, (ushort)bytes.Length);
            for (int i = 0; i < bytes.Length; i++) buf.Add(bytes[i]);
        }

        private static bool TryReadByte(byte[] raw, int limit, ref int cursor, out byte v)
        {
            v = 0;
            if (cursor + 1 > limit) return false;
            v = raw[cursor++];
            return true;
        }

        private static bool TryReadUInt16(byte[] raw, int limit, ref int cursor, out ushort v)
        {
            v = 0;
            if (cursor + 2 > limit) return false;
            v = (ushort)(raw[cursor] | (raw[cursor + 1] << 8));
            cursor += 2;
            return true;
        }

        private static bool TryReadInt32(byte[] raw, int limit, ref int cursor, out int v)
        {
            v = 0;
            if (!TryReadUInt32(raw, limit, ref cursor, out uint u)) return false;
            v = (int)u;
            return true;
        }

        private static bool TryReadUInt32(byte[] raw, int limit, ref int cursor, out uint v)
        {
            v = 0;
            if (cursor + 4 > limit) return false;
            v = (uint)(raw[cursor]
                | (raw[cursor + 1] << 8)
                | (raw[cursor + 2] << 16)
                | (raw[cursor + 3] << 24));
            cursor += 4;
            return true;
        }

        private static bool TryReadUInt64(byte[] raw, int limit, ref int cursor, out ulong v)
        {
            v = 0;
            if (cursor + 8 > limit) return false;
            v = ReadUInt64Unchecked(raw, cursor);
            cursor += 8;
            return true;
        }

        private static ulong ReadUInt64Unchecked(byte[] raw, int offset)
        {
            ulong v = 0;
            for (int i = 0; i < 8; i++)
            {
                v |= ((ulong)raw[offset + i]) << (i * 8);
            }

            return v;
        }

        private static bool TryReadString(byte[] raw, int limit, ref int cursor, out string s)
        {
            s = string.Empty;
            if (!TryReadUInt16(raw, limit, ref cursor, out ushort len) || len > MaxStringBytes || cursor + len > limit)
            {
                return false;
            }

            for (int i = 0; i < len; i++)
            {
                byte b = raw[cursor + i];
                if (b < 0x20 || b == 0x7F)
                {
                    return false;
                }
            }

            s = Encoding.UTF8.GetString(raw, cursor, len);
            cursor += len;
            return true;
        }
    }
}
