using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>Role classification for road and wilderness camp NPCs (P3-18).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum RoadCampNpcKind
    {
        /// <summary>Wayfarer patrolling back and forth along a surface road.</summary>
        RoadTraveler = 0,
        /// <summary>Itinerant merchant stationed at a wilderness camp.</summary>
        CampMerchant = 1,
        /// <summary>Field healer stationed at a wilderness camp.</summary>
        CampHealer = 2,
        /// <summary>Traveler resting at a wilderness camp.</summary>
        CampTraveler = 3,
    }

    /// <summary>A wilderness camp site placed away from settlements and roads (P3-18).</summary>
    /// <remarks>Pre: produced by <see cref="RoadCampNpcPlanner"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct RoadCampSite
    {
        /// <summary>Creates a camp site descriptor.</summary>
        /// <remarks>Pre: campIndex &gt;= 0; center and facing unit-like; region &gt;= 0. Post: normalized. Side effects: none.</remarks>
        public RoadCampSite(int campIndex, float3 center, float3 facing, int region)
        {
            Contract.Requires(campIndex >= 0, "campIndex must be >= 0");
            Contract.Requires(math.lengthsq(center) > 1e-6f && math.lengthsq(facing) > 1e-6f, "center and facing required");
            Contract.Requires(region >= 0, "region must be >= 0");
            CampIndex = campIndex;
            Center = math.normalize(center);
            Facing = math.normalize(facing - Center * math.dot(facing, Center));
            Region = region;
        }

        /// <summary>0-based camp index.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CampIndex { get; }

        /// <summary>Unit surface direction of the camp campfire center.</summary>
        /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
        public float3 Center { get; }

        /// <summary>Unit tangent facing of the camp tent entrance.</summary>
        /// <remarks>Pre: none. Post: unit tangent orthogonal to Center. Side effects: none.</remarks>
        public float3 Facing { get; }

        /// <summary>Region index containing the camp.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Region { get; }
    }

    /// <summary>Immutable descriptor for one road traveler or wilderness camp NPC (P3-18).</summary>
    /// <remarks>Pre: produced by <see cref="RoadCampNpcPlanner"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct RoadCampNpc
    {
        /// <summary>Creates a road or camp NPC descriptor.</summary>
        /// <remarks>
        /// Pre: id &gt;= 0; homeDirection and facing non-zero; walkSpeedMs &gt;= 0.
        /// Post: normalized directions; waypoints defensively copied when provided.
        /// Side effects: allocates waypoint copy if non-null.
        /// </remarks>
        public RoadCampNpc(
            int id,
            RoadCampNpcKind kind,
            NpcRace race,
            NpcRole role,
            NpcSex sex,
            ulong seed,
            float3 homeDirection,
            float3 facing,
            int roadIndex,
            int campIndex,
            float walkSpeedMs,
            IReadOnlyList<float3> waypoints)
        {
            Contract.Requires(id >= 0, "id must be >= 0");
            Contract.Requires(math.lengthsq(homeDirection) > 1e-6f && math.lengthsq(facing) > 1e-6f, "directions required");
            Contract.Requires(walkSpeedMs >= 0f && math.isfinite(walkSpeedMs), "walkSpeedMs must be >= 0");

            Id = id;
            Kind = kind;
            Race = race;
            Role = role;
            Sex = sex;
            Seed = seed;
            HomeDirection = math.normalize(homeDirection);
            float3 tan = facing - HomeDirection * math.dot(facing, HomeDirection);
            Facing = math.lengthsq(tan) > 1e-6f ? math.normalize(tan) : PlanetFrame.FromUp(HomeDirection).North;
            RoadIndex = roadIndex;
            CampIndex = campIndex;
            WalkSpeedMs = walkSpeedMs;

            if (waypoints != null && waypoints.Count >= 2)
            {
                var copy = new float3[waypoints.Count];
                for (int i = 0; i < waypoints.Count; i++)
                {
                    copy[i] = math.normalize(waypoints[i]);
                }

                Waypoints = Array.AsReadOnly(copy);
            }
            else
            {
                Waypoints = Array.Empty<float3>();
            }
        }

        /// <summary>Stable 0-based NPC index within <see cref="RunRoadCampNpcs.Npcs"/>.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Id { get; }

        /// <summary>Road traveler or camp specialist kind.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public RoadCampNpcKind Kind { get; }

        /// <summary>Race matching the planet's populace.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public NpcRace Race { get; }

        /// <summary>Trade role used for appearance and interaction.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public NpcRole Role { get; }

        /// <summary>Body frame.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public NpcSex Sex { get; }

        /// <summary>Appearance and dialogue seed.</summary>
        /// <remarks>Pre: none. Post: deterministic. Side effects: none.</remarks>
        public ulong Seed { get; }

        /// <summary>Initial or camp resting unit direction.</summary>
        /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
        public float3 HomeDirection { get; }

        /// <summary>Initial or camp resting unit tangent facing.</summary>
        /// <remarks>Pre: none. Post: unit tangent. Side effects: none.</remarks>
        public float3 Facing { get; }

        /// <summary>Road index for road travelers, or -1 for camp NPCs.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int RoadIndex { get; }

        /// <summary>Camp index for camp NPCs, or -1 for road travelers.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int CampIndex { get; }

        /// <summary>Patrol walk speed along road waypoints (m/s), 0 for stationary camp NPCs.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float WalkSpeedMs { get; }

        /// <summary>Ordered unit directions along the road route (empty for camp NPCs).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<float3> Waypoints { get; }
    }

    /// <summary>Runtime state of all road travelers and wilderness camp NPCs for one planet run (P3-18).</summary>
    /// <remarks>
    /// Pre: produced by <see cref="RoadCampNpcPlanner.Generate"/>.
    /// Post: deterministic positions at any <c>nowMs</c> across all clients.
    /// Side effects: flee state mutates on <see cref="TriggerFlee"/>.
    /// </remarks>
    public sealed class RunRoadCampNpcs
    {
        private readonly float _planetRadius;
        private readonly RoadCampNpc[] _npcs;
        private readonly float[] _routeLengthsM;
        private readonly long[] _fleeUntilMs;

        internal RunRoadCampNpcs(float planetRadius, RoadCampSite[] camps, RoadCampNpc[] npcs, ulong hash)
        {
            _planetRadius = planetRadius;
            Camps = Array.AsReadOnly(camps);
            _npcs = npcs;
            Npcs = Array.AsReadOnly(npcs);
            DeterministicHash = hash;
            _routeLengthsM = new float[npcs.Length];
            _fleeUntilMs = new long[npcs.Length];

            for (int i = 0; i < npcs.Length; i++)
            {
                IReadOnlyList<float3> wp = npcs[i].Waypoints;
                float len = 0f;
                for (int j = 1; j < wp.Count; j++)
                {
                    len += math.acos(math.clamp(math.dot(wp[j - 1], wp[j]), -1f, 1f)) * planetRadius;
                }

                _routeLengthsM[i] = len;
            }
        }

        /// <summary>All generated wilderness camps.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<RoadCampSite> Camps { get; }

        /// <summary>All generated road travelers and camp NPCs.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<RoadCampNpc> Npcs { get; }

        /// <summary>Deterministic 64-bit FNV-1a digest of camps and NPC placements.</summary>
        /// <remarks>Pre: none. Post: identical for identical inputs. Side effects: none.</remarks>
        public ulong DeterministicHash { get; }

        /// <summary>Evaluates the deterministic surface direction and facing of NPC <paramref name="index"/> at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= index &lt; Npcs.Count; nowMs &gt;= 0.
        /// Post: direction is unit length; facing is unit tangent orthogonal to direction.
        /// Side effects: none.
        /// </remarks>
        public void SamplePose(int index, long nowMs, out float3 direction, out float3 facing)
        {
            Contract.Requires(index >= 0 && index < _npcs.Length, "npc index out of range");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");

            RoadCampNpc npc = _npcs[index];
            float totalM = _routeLengthsM[index];
            if (npc.Kind != RoadCampNpcKind.RoadTraveler || npc.Waypoints.Count < 2 || totalM <= 0.1f || npc.WalkSpeedMs <= 0f)
            {
                direction = npc.HomeDirection;
                facing = npc.Facing;
                return;
            }

            // Ping-pong along the road polyline from the simulation clock so every client sees the exact same position.
            float cycleM = totalM * 2f;
            float phaseOffsetM = (npc.Seed % 1000UL) * 0.001f * cycleM;
            float traveled = (phaseOffsetM + (nowMs * 0.001f) * npc.WalkSpeedMs) % cycleM;
            bool reverse = traveled > totalM;
            float distAlong = reverse ? cycleM - traveled : traveled;

            IReadOnlyList<float3> wp = npc.Waypoints;
            float acc = 0f;
            for (int i = 1; i < wp.Count; i++)
            {
                float segM = math.acos(math.clamp(math.dot(wp[i - 1], wp[i]), -1f, 1f)) * _planetRadius;
                if (acc + segM >= distAlong || i == wp.Count - 1)
                {
                    float t = segM > 1e-4f ? math.clamp((distAlong - acc) / segM, 0f, 1f) : 0f;
                    direction = math.normalize(math.lerp(wp[i - 1], wp[i], t));
                    float3 target = reverse ? wp[i - 1] : wp[i];
                    float3 delta = target - direction * math.dot(target, direction);
                    if (math.lengthsq(delta) <= 1e-6f)
                    {
                        float3 other = reverse ? wp[i] : wp[i - 1];
                        delta = -(other - direction * math.dot(other, direction));
                    }

                    facing = math.lengthsq(delta) > 1e-6f ? math.normalize(delta) : PlanetFrame.FromUp(direction).North;
                    return;
                }

                acc += segM;
            }

            direction = npc.HomeDirection;
            facing = npc.Facing;
        }

        /// <summary>Marks NPC <paramref name="index"/> as startled/fleeing until nowMs + <see cref="RunPopulace.FleeDurationMs"/>.</summary>
        /// <remarks>Pre: 0 &lt;= index &lt; Npcs.Count; nowMs &gt;= 0. Post: IsFleeing true for FleeDurationMs. Side effects: mutates flee timer.</remarks>
        public void TriggerFlee(int index, long nowMs)
        {
            Contract.Requires(index >= 0 && index < _npcs.Length, "npc index out of range");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            _fleeUntilMs[index] = nowMs + RunPopulace.FleeDurationMs;
        }

        /// <summary>Whether NPC <paramref name="index"/> is currently startled/fleeing at <paramref name="nowMs"/>.</summary>
        /// <remarks>Pre: 0 &lt;= index &lt; Npcs.Count; nowMs &gt;= 0. Post: pure. Side effects: none.</remarks>
        public bool IsFleeing(int index, long nowMs)
        {
            Contract.Requires(index >= 0 && index < _npcs.Length, "npc index out of range");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            return nowMs < _fleeUntilMs[index];
        }
    }

    /// <summary>
    /// Deterministic pure-C# planner for road travelers and wilderness camp NPCs (P3-18).
    /// </summary>
    /// <remarks>
    /// Uses a dedicated PCG32 stream ("RCNP") so existing settlement/populace/scatter snapshots remain untouched.
    /// Pre: valid planet, plan, layout. Post: zero UnityEngine dependency, bit-reproducible per seed. Side effects: none.
    /// </remarks>
    public static class RoadCampNpcPlanner
    {
        /// <summary>Bump whenever road/camp NPC generation changes for the same inputs.</summary>
        /// <remarks>Pre: none. Post: constant &gt;= 1. Side effects: none.</remarks>
        public const int GeneratorVersion = 1;

        /// <summary>Dedicated PCG32 stream ID ("RCNP").</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const ulong StreamId = 0x52434E50UL;

        private const int MaxRoadTravelers = 6;
        private const float RoadTravelerSpeedMs = 2.0f;
        private const float CampClearanceFromSettlementM = 28f;
        private const float CampClearanceFromCampM = 60f;

        /// <summary>Plans road travelers along surface roads and wilderness camp NPCs on clear land.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; plan and layout non-null.
        /// Post: deterministic <see cref="RunRoadCampNpcs"/> with all camps on standable ground outside settlements.
        /// Side effects: none.
        /// </remarks>
        public static RunRoadCampNpcs Generate(
            in PlanetConfig planet,
            RunPlan plan,
            RunLayout layout,
            RunPopulace populace,
            Func<float3, bool> isStandable = null)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(plan != null && layout != null, "plan and layout are required");

            ulong seed = plan.Seed ^ ((ulong)(uint)GeneratorVersion * 0x517CC1B727220A95UL);
            var rng = new Pcg32(seed, StreamId);

            NpcRace primaryRace = populace != null ? populace.PrimaryRace : NpcRace.Human;
            NpcRace secondaryRace = populace != null ? populace.SecondaryRace : NpcRace.Elf;

            var npcs = new List<RoadCampNpc>(12);
            var camps = new List<RoadCampSite>(4);

            // 1. Road travelers along surface roads (max 1 per road, capped by MaxRoadTravelers).
            int roadCount = math.min(layout.Roads.Count, MaxRoadTravelers);
            for (int r = 0; r < layout.Roads.Count && npcs.Count < roadCount; r++)
            {
                RunRoad road = layout.Roads[r];
                if (road.Points == null || road.Points.Count < 2)
                {
                    continue;
                }

                // Skip roads whose midpoint is underwater when a standable predicate is supplied.
                float3 mid = road.Points[road.Points.Count / 2];
                if (isStandable != null && !isStandable(mid))
                {
                    continue;
                }

                NpcRace race = rng.NextUInt(100) < 70 ? primaryRace : secondaryRace;
                NpcRole role = rng.NextUInt(100) < 40 ? NpcRole.Merchant : NpcRole.Forager;
                NpcSex sex = rng.NextUInt(2) == 0 ? NpcSex.Male : NpcSex.Female;
                ulong npcSeed = rng.NextUInt() | ((ulong)rng.NextUInt() << 32);
                float3 startDir = math.normalize(road.Points[0]);
                float3 nextDir = math.normalize(road.Points[1]);
                float3 facing = nextDir - startDir * math.dot(nextDir, startDir);
                if (math.lengthsq(facing) <= 1e-6f)
                {
                    facing = PlanetFrame.FromUp(startDir).North;
                }

                npcs.Add(new RoadCampNpc(
                    npcs.Count,
                    RoadCampNpcKind.RoadTraveler,
                    race,
                    role,
                    sex,
                    npcSeed,
                    startDir,
                    math.normalize(facing),
                    r,
                    -1,
                    RoadTravelerSpeedMs,
                    road.Points));
            }

            // 2. Wilderness camps: 1..3 sites scaled by planet radius, away from settlements and landing.
            int targetCamps = math.clamp((int)math.floor(planet.Radius / 420f), 1, 3);
            for (int slot = 0; slot < targetCamps; slot++)
            {
                for (int attempt = 0; attempt < 24; attempt++)
                {
                    float3 dir = RandomDirection(ref rng);
                    if (isStandable != null && !isStandable(dir))
                    {
                        continue;
                    }

                    if (!IsClearForCamp(dir, planet.Radius, plan.LandingDirection, layout, camps))
                    {
                        continue;
                    }

                    int campIdx = camps.Count;
                    int region = RunPlanner.RegionAt(plan, dir);
                    PlanetFrame frame = PlanetFrame.FromUp(dir);
                    float az = rng.NextFloat() * (2f * math.PI);
                    float3 facing = math.normalize(frame.East * math.cos(az) + frame.North * math.sin(az));
                    camps.Add(new RoadCampSite(campIdx, dir, facing, region));

                    // Place 2 NPCs per camp: first camp guarantees a Merchant + Healer; others mix Traveler + specialist.
                    int countInCamp = 2;
                    for (int k = 0; k < countInCamp; k++)
                    {
                        RoadCampNpcKind kind;
                        NpcRole role;
                        if (campIdx == 0 && k == 0)
                        {
                            kind = RoadCampNpcKind.CampMerchant;
                            role = NpcRole.Merchant;
                        }
                        else if (k == 1)
                        {
                            kind = RoadCampNpcKind.CampHealer;
                            role = NpcRole.Healer;
                        }
                        else
                        {
                            kind = RoadCampNpcKind.CampTraveler;
                            role = NpcRole.Forager;
                        }

                        float sideSign = k == 0 ? -1f : 1f;
                        float3 right = math.normalize(math.cross(dir, facing));
                        float3 offset = (facing * 2.2f + right * (sideSign * 1.8f)) / planet.Radius;
                        float3 npcDir = math.normalize(dir + offset);
                        float3 lookAtFire = dir - npcDir * math.dot(dir, npcDir);
                        float3 npcFacing = math.lengthsq(lookAtFire) > 1e-6f ? math.normalize(lookAtFire) : facing;

                        NpcRace race = rng.NextUInt(100) < 65 ? primaryRace : secondaryRace;
                        NpcSex sex = rng.NextUInt(2) == 0 ? NpcSex.Male : NpcSex.Female;
                        ulong npcSeed = rng.NextUInt() | ((ulong)rng.NextUInt() << 32);
                        npcs.Add(new RoadCampNpc(
                            npcs.Count,
                            kind,
                            race,
                            role,
                            sex,
                            npcSeed,
                            npcDir,
                            npcFacing,
                            -1,
                            campIdx,
                            0f,
                            null));
                    }

                    break;
                }
            }

            ulong hash = ComputeHash(seed, camps, npcs);
            return new RunRoadCampNpcs(planet.Radius, camps.ToArray(), npcs.ToArray(), hash);
        }

        private static bool IsClearForCamp(float3 dir, float radius, float3 landingDir, RunLayout layout, List<RoadCampSite> camps)
        {
            if (ArcM(dir, landingDir, radius) < 35f)
            {
                return false;
            }

            for (int i = 0; i < layout.Settlements.Count; i++)
            {
                RunSettlement s = layout.Settlements[i];
                float estRadiusM = s.Kind switch
                {
                    SettlementKind.CityState => 52f,
                    SettlementKind.City => 44f,
                    SettlementKind.Town => 34f,
                    _ => 26f,
                };
                if (ArcM(dir, s.Center, radius) < estRadiusM + CampClearanceFromSettlementM)
                {
                    return false;
                }
            }

            for (int i = 0; i < camps.Count; i++)
            {
                if (ArcM(dir, camps[i].Center, radius) < CampClearanceFromCampM)
                {
                    return false;
                }
            }

            return true;
        }

        private static float ArcM(float3 a, float3 b, float radius) =>
            math.acos(math.clamp(math.dot(a, b), -1f, 1f)) * radius;

        private static float3 RandomDirection(ref Pcg32 rng)
        {
            float z = rng.NextFloat() * 1.6f - 0.8f; // Avoid extreme poles for camp comfort
            float theta = rng.NextFloat() * (2f * math.PI);
            float r = math.sqrt(math.max(0f, 1f - z * z));
            return new float3(r * math.cos(theta), z, r * math.sin(theta));
        }

        private static ulong ComputeHash(ulong seed, List<RoadCampSite> camps, List<RoadCampNpc> npcs)
        {
            ulong h = 14695981039346656037UL ^ seed;
            h = Mix(h, (ulong)camps.Count);
            h = Mix(h, (ulong)npcs.Count);
            for (int i = 0; i < npcs.Count; i++)
            {
                RoadCampNpc n = npcs[i];
                h = Mix(h, (ulong)(int)n.Kind);
                h = Mix(h, (ulong)(int)n.Race);
                h = Mix(h, (ulong)(int)n.Role);
                h = Mix(h, n.Seed);
            }

            return h;
        }

        private static ulong Mix(ulong h, ulong v)
        {
            h ^= v;
            h *= 1099511628211UL;
            return h;
        }
    }
}
