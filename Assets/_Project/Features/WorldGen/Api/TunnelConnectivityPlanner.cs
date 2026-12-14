using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>Reason why a planned subterranean tunnel passed or failed connectivity validation.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum TunnelFailureReason
    {
        /// <summary>Both portals are open, every segment meets clearance, and the route is connected without dead ends.</summary>
        None = 0,

        /// <summary>One or both surface portals landed on unwalkable or blocked terrain.</summary>
        PortalOnBlockedTerrain = 1,

        /// <summary>Entry and exit portals are too close together on the sphere surface.</summary>
        InsufficientPortalSeparation = 2,

        /// <summary>A portal or interior segment fell below the required minimum headroom clearance.</summary>
        InsufficientClearance = 3,

        /// <summary>An interior segment was blocked by solid rock or a cave-in obstacle.</summary>
        BlockedInteriorSegment = 4,

        /// <summary>Traversal from entry portal to exit portal could not reach the opposite mouth.</summary>
        DisconnectedPath = 5,

        /// <summary>A dead-end stub or dangling branch was detected in the tunnel graph.</summary>
        DeadEndDetected = 6,
    }

    /// <summary>Radius-derived configuration for subterranean tunnel planning (P3-16).</summary>
    /// <remarks>
    /// Pre: constructed via <see cref="TunnelConfig(int, float, float, float, float, float, float)"/> or factory methods.
    /// Post: immutable value; all distances are positive meters derived from planet radius rather than hardcoded constants.
    /// Side effects: none.
    /// </remarks>
    public readonly struct TunnelConfig
    {
        /// <summary>Creates an explicit tunnel planning configuration.</summary>
        /// <remarks>
        /// Pre: maxTunnelCount &gt;= 0; minArcLengthM &gt; 0; maxArcLengthM &gt;= minArcLengthM; minClearanceM &gt; 0;
        ///      minPortalSpacingM &gt; 0; sampleStepM &gt; 0; targetDepthM &gt; 0.
        /// Post: all properties equal the supplied arguments.
        /// Side effects: none.
        /// </remarks>
        public TunnelConfig(
            int maxTunnelCount,
            float minArcLengthM,
            float maxArcLengthM,
            float minClearanceM,
            float minPortalSpacingM,
            float sampleStepM,
            float targetDepthM)
        {
            Contract.Requires(maxTunnelCount >= 0, "maxTunnelCount must be >= 0");
            Contract.Requires(minArcLengthM > 0f && maxArcLengthM >= minArcLengthM, "arc length range invalid");
            Contract.Requires(minClearanceM > 0f, "minClearanceM must be > 0");
            Contract.Requires(minPortalSpacingM > 0f, "minPortalSpacingM must be > 0");
            Contract.Requires(sampleStepM > 0f, "sampleStepM must be > 0");
            Contract.Requires(targetDepthM > 0f, "targetDepthM must be > 0");

            MaxTunnelCount = maxTunnelCount;
            MinArcLengthM = minArcLengthM;
            MaxArcLengthM = maxArcLengthM;
            MinClearanceM = minClearanceM;
            MinPortalSpacingM = minPortalSpacingM;
            SampleStepM = sampleStepM;
            TargetDepthM = targetDepthM;
        }

        /// <summary>Maximum number of tunnels to plan on the planet.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int MaxTunnelCount { get; }

        /// <summary>Minimum surface geodesic arc length between entry and exit portals (meters).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float MinArcLengthM { get; }

        /// <summary>Maximum surface geodesic arc length between entry and exit portals (meters).</summary>
        /// <remarks>Pre: none. Post: &gt;= MinArcLengthM. Side effects: none.</remarks>
        public float MaxArcLengthM { get; }

        /// <summary>Minimum tunnel bore clearance required for passability (meters).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float MinClearanceM { get; }

        /// <summary>Minimum surface geodesic distance between portals belonging to different tunnels (meters).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float MinPortalSpacingM { get; }

        /// <summary>Sampling step length along each subterranean route (meters).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float SampleStepM { get; }

        /// <summary>Target mid-tunnel radial depth below the surface (meters).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float TargetDepthM { get; }

        /// <summary>Derives a balanced tunnel configuration from <paramref name="planet"/> radius.</summary>
        /// <remarks>
        /// Pre: planet.Radius &gt; 0.
        /// Post: tunnel count, arc lengths, spacing, and depth scale smoothly with planet.Radius.
        /// Side effects: none.
        /// </remarks>
        public static TunnelConfig ForPlanet(in PlanetConfig planet) => ForRadius(planet.Radius);

        /// <summary>Derives a balanced tunnel configuration from an explicit <paramref name="planetRadius"/>.</summary>
        /// <remarks>
        /// Pre: planetRadius &gt; 0 and finite.
        /// Post: all distances strictly bounded below planet circumference and radial limits.
        /// Side effects: none.
        /// </remarks>
        public static TunnelConfig ForRadius(float planetRadius)
        {
            Contract.Requires(planetRadius > 0f && math.isfinite(planetRadius), "planetRadius must be finite and > 0");

            int count = math.clamp((int)math.floor(planetRadius / 240f), 1, 6);
            float minArc = math.max(12f, planetRadius * 0.06f);
            float maxArc = math.max(minArc + 8f, math.min(planetRadius * 0.28f, planetRadius * math.PI * 0.45f));
            float minClearance = 3.2f;
            float minSpacing = math.max(10f, planetRadius * 0.04f);
            float sampleStep = math.clamp(minArc / 6f, 2f, 12f);
            float targetDepth = math.clamp(planetRadius * 0.03f, 4f, planetRadius * 0.20f);

            return new TunnelConfig(count, minArc, maxArc, minClearance, minSpacing, sampleStep, targetDepth);
        }
    }

    /// <summary>One surface entrance or exit mouth of a subterranean tunnel on the spherical planet.</summary>
    /// <remarks>
    /// Pre: unitDirection and inwardTangent are unit vectors orthogonal to each other.
    /// Post: immutable; local surface normal is UnitDirection (never a global Y-up axis).
    /// Side effects: none.
    /// </remarks>
    public readonly struct TunnelPortal
    {
        /// <summary>Creates a tunnel portal record.</summary>
        /// <remarks>
        /// Pre: unitDirection and inwardTangent non-zero; planetRadius &gt; 0; clearanceM &gt; 0.
        /// Post: UnitDirection and InwardTangent normalized; SurfacePosition == UnitDirection * planetRadius.
        /// Side effects: none.
        /// </remarks>
        public TunnelPortal(float3 unitDirection, float3 inwardTangent, float planetRadius, float clearanceM, int regionIndex = -1)
        {
            Contract.Requires(planetRadius > 0f && math.isfinite(planetRadius), "planetRadius must be finite and > 0");
            Contract.Requires(math.lengthsq(unitDirection) > 1e-6f, "unitDirection must be non-zero");
            Contract.Requires(math.lengthsq(inwardTangent) > 1e-6f, "inwardTangent must be non-zero");
            Contract.Requires(clearanceM > 0f && math.isfinite(clearanceM), "clearanceM must be finite and > 0");

            float3 n = math.normalize(unitDirection);
            float3 t = inwardTangent - n * math.dot(inwardTangent, n);
            if (math.lengthsq(t) <= 1e-6f)
            {
                TunnelConnectivityPlanner.BuildTangentBasis(n, out t, out _);
            }
            else
            {
                t = math.normalize(t);
            }

            UnitDirection = n;
            InwardTangent = t;
            SurfacePosition = n * planetRadius;
            ClearanceM = clearanceM;
            RegionIndex = regionIndex;
        }

        /// <summary>Unit radial direction from planet center to the portal mouth (also the local surface up).</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 UnitDirection { get; }

        /// <summary>Unit tangent vector along the great-circle pointing into the tunnel toward the opposite portal.</summary>
        /// <remarks>Pre: none. Post: unit length and orthogonal to UnitDirection. Side effects: none.</remarks>
        public float3 InwardTangent { get; }

        /// <summary>3D position on the planet surface (UnitDirection * planetRadius).</summary>
        /// <remarks>Pre: none. Post: magnitude equals planetRadius. Side effects: none.</remarks>
        public float3 SurfacePosition { get; }

        /// <summary>Opening headroom/width clearance at the portal mouth (meters).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float ClearanceM { get; }

        /// <summary>Optional region index hosting this portal (-1 if unassigned).</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int RegionIndex { get; }
    }

    /// <summary>One directed walkable segment connecting consecutive waypoints inside a tunnel.</summary>
    /// <remarks>Pre: StartNodeIndex &gt;= 0 and EndNodeIndex &gt;= 0. Post: immutable. Side effects: none.</remarks>
    public readonly struct TunnelSegment
    {
        /// <summary>Creates a tunnel interior segment.</summary>
        /// <remarks>
        /// Pre: startNodeIndex &gt;= 0; endNodeIndex &gt;= 0; startDirection and endDirection non-zero;
        ///      depthBelowSurfaceM &gt;= 0; clearanceM &gt;= 0; arcLengthM &gt;= 0.
        /// Post: directions normalized; properties preserved.
        /// Side effects: none.
        /// </remarks>
        public TunnelSegment(
            int startNodeIndex,
            int endNodeIndex,
            float3 startDirection,
            float3 endDirection,
            float depthBelowSurfaceM,
            float clearanceM,
            float arcLengthM,
            bool isPassable)
        {
            Contract.Requires(startNodeIndex >= 0 && endNodeIndex >= 0, "node indices must be >= 0");
            Contract.Requires(math.lengthsq(startDirection) > 1e-6f && math.lengthsq(endDirection) > 1e-6f, "segment directions must be non-zero");
            Contract.Requires(depthBelowSurfaceM >= 0f && math.isfinite(depthBelowSurfaceM), "depthBelowSurfaceM must be finite and >= 0");
            Contract.Requires(clearanceM >= 0f && math.isfinite(clearanceM), "clearanceM must be finite and >= 0");
            Contract.Requires(arcLengthM >= 0f && math.isfinite(arcLengthM), "arcLengthM must be finite and >= 0");

            StartNodeIndex = startNodeIndex;
            EndNodeIndex = endNodeIndex;
            StartDirection = math.normalize(startDirection);
            EndDirection = math.normalize(endDirection);
            DepthBelowSurfaceM = depthBelowSurfaceM;
            ClearanceM = clearanceM;
            ArcLengthM = arcLengthM;
            IsPassable = isPassable;
        }

        /// <summary>Graph node index at segment start (0 = entry portal).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int StartNodeIndex { get; }

        /// <summary>Graph node index at segment end (Segments.Count = exit portal in a linear chain).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int EndNodeIndex { get; }

        /// <summary>Unit radial direction at the segment start.</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 StartDirection { get; }

        /// <summary>Unit radial direction at the segment end.</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 EndDirection { get; }

        /// <summary>Radial depth below the planet surface at the midpoint of this segment (meters).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float DepthBelowSurfaceM { get; }

        /// <summary>Minimum headroom/bore clearance along this segment (meters).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float ClearanceM { get; }

        /// <summary>Surface-projected arc length of this segment (meters).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float ArcLengthM { get; }

        /// <summary>Whether the segment is open and traversable without cave-in obstruction.</summary>
        /// <remarks>Pre: none. Post: true iff passable. Side effects: none.</remarks>
        public bool IsPassable { get; }
    }

    /// <summary>Complete planned route and connectivity validation result for one subterranean tunnel.</summary>
    /// <remarks>Pre: created by <see cref="TunnelConnectivityPlanner"/> or tests. Post: immutable. Side effects: none.</remarks>
    public readonly struct TunnelPlan
    {
        /// <summary>Creates a tunnel plan record.</summary>
        /// <remarks>
        /// Pre: tunnelId &gt;= 0; segments non-null.
        /// Post: segments defensively copied behind a read-only view.
        /// Side effects: allocates read-only wrapper.
        /// </remarks>
        public TunnelPlan(
            int tunnelId,
            TunnelPortal entryPortal,
            TunnelPortal exitPortal,
            IReadOnlyList<TunnelSegment> segments,
            float totalLengthM,
            float minClearanceM,
            bool isConnected,
            bool hasDeadEnd,
            TunnelFailureReason validationReason)
        {
            Contract.Requires(tunnelId >= 0, "tunnelId must be >= 0");
            Contract.Requires(segments != null, "segments required");

            var copy = new TunnelSegment[segments.Count];
            for (int i = 0; i < segments.Count; i++)
            {
                copy[i] = segments[i];
            }

            TunnelId = tunnelId;
            EntryPortal = entryPortal;
            ExitPortal = exitPortal;
            Segments = Array.AsReadOnly(copy);
            TotalLengthM = totalLengthM;
            MinClearanceM = minClearanceM;
            IsConnected = isConnected;
            HasDeadEnd = hasDeadEnd;
            ValidationReason = validationReason;
        }

        /// <summary>Stable 0-based tunnel identifier within the planet's tunnel network.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TunnelId { get; }

        /// <summary>First surface mouth of the tunnel.</summary>
        /// <remarks>Pre: none. Post: valid portal. Side effects: none.</remarks>
        public TunnelPortal EntryPortal { get; }

        /// <summary>Opposite surface mouth of the tunnel.</summary>
        /// <remarks>Pre: none. Post: valid portal. Side effects: none.</remarks>
        public TunnelPortal ExitPortal { get; }

        /// <summary>Ordered subterranean segments linking EntryPortal to ExitPortal.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<TunnelSegment> Segments { get; }

        /// <summary>Total geodesic arc length of the tunnel (meters).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float TotalLengthM { get; }

        /// <summary>Minimum clearance observed across both portals and all segments (meters).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float MinClearanceM { get; }

        /// <summary>Whether entry and exit portals are mutually reachable through passable segments.</summary>
        /// <remarks>Pre: none. Post: true iff ValidationReason == None. Side effects: none.</remarks>
        public bool IsConnected { get; }

        /// <summary>Whether the tunnel graph contains any dead-end spur or sealed stub.</summary>
        /// <remarks>Pre: none. Post: false for all valid tunnels. Side effects: none.</remarks>
        public bool HasDeadEnd { get; }

        /// <summary>Detailed validation outcome.</summary>
        /// <remarks>Pre: none. Post: None iff valid and connected without dead ends. Side effects: none.</remarks>
        public TunnelFailureReason ValidationReason { get; }
    }

    /// <summary>Deterministic network of all validated tunnels planned for one planet run.</summary>
    /// <remarks>Pre: produced by <see cref="TunnelConnectivityPlanner"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class TunnelNetworkPlan
    {
        /// <summary>Creates an immutable tunnel network plan.</summary>
        /// <remarks>
        /// Pre: planetRadius &gt; 0; tunnels non-null.
        /// Post: Tunnels defensively copied; AllConnected and DeadEndCount reflect the tunnel list.
        /// Side effects: allocates read-only wrapper.
        /// </remarks>
        public TunnelNetworkPlan(ulong seed, int generatorVersion, float planetRadius, IReadOnlyList<TunnelPlan> tunnels)
        {
            Contract.Requires(planetRadius > 0f && math.isfinite(planetRadius), "planetRadius must be finite and > 0");
            Contract.Requires(tunnels != null, "tunnels required");

            var copy = new TunnelPlan[tunnels.Count];
            bool allConnected = true;
            int deadEnds = 0;
            for (int i = 0; i < tunnels.Count; i++)
            {
                copy[i] = tunnels[i];
                if (!copy[i].IsConnected || copy[i].ValidationReason != TunnelFailureReason.None)
                {
                    allConnected = false;
                }

                if (copy[i].HasDeadEnd)
                {
                    deadEnds++;
                }
            }

            Seed = seed;
            GeneratorVersion = generatorVersion;
            PlanetRadius = planetRadius;
            Tunnels = Array.AsReadOnly(copy);
            AllConnected = allConnected;
            DeadEndCount = deadEnds;
            DeterministicHash = TunnelConnectivityPlanner.ComputePlanHash(seed, generatorVersion, planetRadius, copy);
        }

        /// <summary>Planet seed used for planning.</summary>
        /// <remarks>Pre: none. Post: as given. Side effects: none.</remarks>
        public ulong Seed { get; }

        /// <summary>Generator version stamped into this plan.</summary>
        /// <remarks>Pre: none. Post: == TunnelConnectivityPlanner.GeneratorVersion for freshly generated plans. Side effects: none.</remarks>
        public int GeneratorVersion { get; }

        /// <summary>Planet radius (meters) used to derive every arc length and surface coordinate.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float PlanetRadius { get; }

        /// <summary>All validated tunnels planned for this planet.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<TunnelPlan> Tunnels { get; }

        /// <summary>True when every planned tunnel is connected end-to-end with zero validation errors.</summary>
        /// <remarks>Pre: none. Post: invariant over Tunnels. Side effects: none.</remarks>
        public bool AllConnected { get; }

        /// <summary>Number of tunnels flagged with a dead end (always 0 for planner output).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int DeadEndCount { get; }

        /// <summary>64-bit FNV-1a deterministic digest of the seed, version, radius, and tunnel geometry.</summary>
        /// <remarks>Pre: none. Post: identical for identical inputs across runs. Side effects: none.</remarks>
        public ulong DeterministicHash { get; }
    }

    /// <summary>
    /// Pure C# spherical tunnel planner and connectivity / no-dead-end validator (P3-16).
    /// </summary>
    /// <remarks>
    /// Determinism: uses its own dedicated stream <c>Pcg32(seed ^ VersionSalt, StreamId)</c> so planning tunnels
    /// never shifts any other WorldGen stream. All geometry is computed on the unit sphere and scaled exclusively
    /// by <see cref="PlanetConfig.Radius"/> or an explicit <c>planetRadius</c> parameter—never hardcoded.
    /// Pre: none. Post: zero engine dependency, zero global Y-up assumption. Side effects: none.
    /// </remarks>
    public static class TunnelConnectivityPlanner
    {
        /// <summary>Bump whenever tunnel planning output changes for the same inputs.</summary>
        /// <remarks>Pre: none. Post: constant &gt;= 1. Side effects: none.</remarks>
        public const int GeneratorVersion = 1;

        /// <summary>Dedicated PCG32 stream ID ("TUNL") isolated from RunPlanner and RunEcology.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const ulong StreamId = 0x54554E4CUL;

        private const int MaxAttemptsPerTunnel = 24;
        private const float MaxDepthFractionOfRadius = 0.35f;

        /// <summary>Plans a deterministic, fully connected, dead-end-free tunnel network on <paramref name="planet"/>.</summary>
        /// <remarks>
        /// Pre: planet.Radius &gt; 0; config valid.
        /// Post: every tunnel in the returned network passes <see cref="ValidateTunnel"/> with <see cref="TunnelFailureReason.None"/>;
        ///       same (planet.Radius, seed, GeneratorVersion, config) yields identical output and hash.
        /// Side effects: none.
        /// </remarks>
        public static TunnelNetworkPlan Plan(
            in PlanetConfig planet,
            ulong seed,
            TunnelConfig config,
            Func<float3, bool> isPortalWalkable = null,
            Func<float3, float, bool> isSubsurfaceSolid = null)
            => PlanForRadius(planet.Radius, seed, config, isPortalWalkable, isSubsurfaceSolid);

        /// <summary>Plans a deterministic, fully connected, dead-end-free tunnel network for <paramref name="planetRadius"/>.</summary>
        /// <remarks>
        /// Pre: planetRadius &gt; 0 and finite; config valid.
        /// Post: returned network has AllConnected == true and DeadEndCount == 0; every portal lies at radius == planetRadius.
        /// Side effects: none.
        /// </remarks>
        public static TunnelNetworkPlan PlanForRadius(
            float planetRadius,
            ulong seed,
            TunnelConfig config,
            Func<float3, bool> isPortalWalkable = null,
            Func<float3, float, bool> isSubsurfaceSolid = null)
        {
            Contract.Requires(planetRadius > 0f && math.isfinite(planetRadius), "planetRadius must be finite and > 0");

            ulong versionedSeed = MixSeedWithVersion(seed, GeneratorVersion);
            var rng = new Pcg32(versionedSeed, StreamId);

            var accepted = new List<TunnelPlan>(config.MaxTunnelCount);
            var usedPortals = new List<float3>(config.MaxTunnelCount * 2);

            float maxAllowedArc = math.min(config.MaxArcLengthM, planetRadius * math.PI * 0.85f);
            float minAllowedArc = math.min(config.MinArcLengthM, maxAllowedArc);
            float maxDepthM = math.min(config.TargetDepthM, planetRadius * MaxDepthFractionOfRadius);

            for (int slot = 0; slot < config.MaxTunnelCount; slot++)
            {
                for (int attempt = 0; attempt < MaxAttemptsPerTunnel; attempt++)
                {
                    float3 entryDir = RandomUnitSphereDirection(ref rng);
                    if (isPortalWalkable != null && !isPortalWalkable(entryDir))
                    {
                        continue;
                    }

                    if (!IsFarEnoughFromExistingPortals(entryDir, usedPortals, config.MinPortalSpacingM, planetRadius))
                    {
                        continue;
                    }

                    BuildTangentBasis(entryDir, out float3 east, out float3 north);
                    float azimuth = rng.NextFloat() * (2f * math.PI);
                    float3 travelTangent = math.normalize(east * math.cos(azimuth) + north * math.sin(azimuth));

                    float arcM = minAllowedArc + rng.NextFloat() * (maxAllowedArc - minAllowedArc);
                    float angleRad = arcM / planetRadius;
                    float3 exitDir = math.normalize(entryDir * math.cos(angleRad) + travelTangent * math.sin(angleRad));

                    if (isPortalWalkable != null && !isPortalWalkable(exitDir))
                    {
                        continue;
                    }

                    if (!IsFarEnoughFromExistingPortals(exitDir, usedPortals, config.MinPortalSpacingM, planetRadius))
                    {
                        continue;
                    }

                    // Exit inward tangent points back along the same great circle toward the entry mouth.
                    float3 exitInwardTangent = ComputeGreatCircleTangent(exitDir, entryDir);
                    float clearanceM = config.MinClearanceM + rng.NextFloat() * 1.2f;

                    var entryPortal = new TunnelPortal(entryDir, travelTangent, planetRadius, clearanceM);
                    var exitPortal = new TunnelPortal(exitDir, exitInwardTangent, planetRadius, clearanceM);

                    TunnelPlan candidate = BuildLinearTunnel(
                        accepted.Count,
                        entryPortal,
                        exitPortal,
                        planetRadius,
                        config.SampleStepM,
                        maxDepthM,
                        clearanceM,
                        isSubsurfaceSolid);

                    TunnelFailureReason check = ValidateTunnel(
                        candidate,
                        planetRadius,
                        config.MinClearanceM,
                        minAllowedArc * 0.95f,
                        isPortalWalkable,
                        isSubsurfaceSolid);

                    if (check == TunnelFailureReason.None)
                    {
                        accepted.Add(candidate);
                        usedPortals.Add(entryDir);
                        usedPortals.Add(exitDir);
                        break;
                    }
                }
            }

            var plan = new TunnelNetworkPlan(seed, GeneratorVersion, planetRadius, accepted);
            Contract.Ensures(plan.AllConnected && plan.DeadEndCount == 0, "Planned tunnel network must have zero dead ends");
            return plan;
        }

        /// <summary>Validates that a tunnel has open portals, sufficient clearance, end-to-end connectivity, and zero dead ends.</summary>
        /// <remarks>
        /// Pre: planetRadius &gt; 0; minClearanceM &gt; 0; minSeparationM &gt;= 0.
        /// Post: returns <see cref="TunnelFailureReason.None"/> iff both portals are open, separation and clearance pass,
        ///       BFS reaches exit from entry, and no dead-end spurs exist.
        /// Side effects: none.
        /// </remarks>
        public static TunnelFailureReason ValidateTunnel(
            in TunnelPlan tunnel,
            float planetRadius,
            float minClearanceM,
            float minSeparationM = 0f,
            Func<float3, bool> isPortalWalkable = null,
            Func<float3, float, bool> isSubsurfaceSolid = null)
        {
            Contract.Requires(planetRadius > 0f && math.isfinite(planetRadius), "planetRadius must be finite and > 0");
            Contract.Requires(minClearanceM > 0f && math.isfinite(minClearanceM), "minClearanceM must be finite and > 0");
            Contract.Requires(minSeparationM >= 0f && math.isfinite(minSeparationM), "minSeparationM must be finite and >= 0");

            if (isPortalWalkable != null)
            {
                if (!isPortalWalkable(tunnel.EntryPortal.UnitDirection) || !isPortalWalkable(tunnel.ExitPortal.UnitDirection))
                {
                    return TunnelFailureReason.PortalOnBlockedTerrain;
                }
            }

            float separationM = ComputeSurfaceArcMeters(tunnel.EntryPortal.UnitDirection, tunnel.ExitPortal.UnitDirection, planetRadius);
            if (separationM < minSeparationM || separationM <= 1e-3f)
            {
                return TunnelFailureReason.InsufficientPortalSeparation;
            }

            if (tunnel.EntryPortal.ClearanceM < minClearanceM || tunnel.ExitPortal.ClearanceM < minClearanceM)
            {
                return TunnelFailureReason.InsufficientClearance;
            }

            if (tunnel.Segments == null || tunnel.Segments.Count == 0)
            {
                return TunnelFailureReason.DisconnectedPath;
            }

            int maxNode = 0;
            for (int i = 0; i < tunnel.Segments.Count; i++)
            {
                TunnelSegment seg = tunnel.Segments[i];
                if (seg.ClearanceM < minClearanceM)
                {
                    return TunnelFailureReason.InsufficientClearance;
                }

                if (!seg.IsPassable)
                {
                    return TunnelFailureReason.BlockedInteriorSegment;
                }

                if (seg.DepthBelowSurfaceM >= planetRadius * MaxDepthFractionOfRadius + 1e-3f)
                {
                    return TunnelFailureReason.BlockedInteriorSegment;
                }

                if (isSubsurfaceSolid != null)
                {
                    float3 midDir = math.normalize(seg.StartDirection + seg.EndDirection);
                    if (isSubsurfaceSolid(midDir, seg.DepthBelowSurfaceM))
                    {
                        return TunnelFailureReason.BlockedInteriorSegment;
                    }
                }

                if (seg.StartNodeIndex > maxNode) maxNode = seg.StartNodeIndex;
                if (seg.EndNodeIndex > maxNode) maxNode = seg.EndNodeIndex;
            }

            // Build undirected adjacency list and degree table to verify connectivity and absence of dead-end spurs.
            int nodeCount = maxNode + 1;
            int entryNode = 0;
            int exitNode = tunnel.Segments.Count;
            if (exitNode >= nodeCount)
            {
                return TunnelFailureReason.DisconnectedPath;
            }

            var adjacency = new List<int>[nodeCount];
            for (int i = 0; i < nodeCount; i++)
            {
                adjacency[i] = new List<int>(2);
            }

            for (int i = 0; i < tunnel.Segments.Count; i++)
            {
                TunnelSegment seg = tunnel.Segments[i];
                adjacency[seg.StartNodeIndex].Add(seg.EndNodeIndex);
                adjacency[seg.EndNodeIndex].Add(seg.StartNodeIndex);
            }

            // BFS from entryNode to verify reachability of exitNode and detect isolated components.
            var visited = new bool[nodeCount];
            var queue = new Queue<int>();
            visited[entryNode] = true;
            queue.Enqueue(entryNode);

            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                List<int> neighbors = adjacency[current];
                for (int i = 0; i < neighbors.Count; i++)
                {
                    int next = neighbors[i];
                    if (!visited[next])
                    {
                        visited[next] = true;
                        queue.Enqueue(next);
                    }
                }
            }

            if (!visited[exitNode])
            {
                return TunnelFailureReason.DisconnectedPath;
            }

            // No dead-end invariant: any interior node (neither entry nor exit) with degree < 2 is a dead-end stub,
            // and any unvisited node with edges is a disconnected spur.
            for (int node = 0; node < nodeCount; node++)
            {
                int degree = adjacency[node].Count;
                if (degree == 0)
                {
                    continue;
                }

                if (!visited[node])
                {
                    return TunnelFailureReason.DisconnectedPath;
                }

                if (node != entryNode && node != exitNode && degree < 2)
                {
                    return TunnelFailureReason.DeadEndDetected;
                }
            }

            return TunnelFailureReason.None;
        }

        /// <summary>Computes the great-circle surface arc distance (meters) between two unit directions.</summary>
        /// <remarks>
        /// Pre: unitA and unitB non-zero; planetRadius &gt; 0.
        /// Post: result in [0, PI * planetRadius].
        /// Side effects: none.
        /// </remarks>
        public static float ComputeSurfaceArcMeters(float3 unitA, float3 unitB, float planetRadius)
        {
            Contract.Requires(planetRadius > 0f && math.isfinite(planetRadius), "planetRadius must be finite and > 0");
            Contract.Requires(math.lengthsq(unitA) > 1e-6f && math.lengthsq(unitB) > 1e-6f, "unit vectors required");

            float dot = math.clamp(math.dot(math.normalize(unitA), math.normalize(unitB)), -1f, 1f);
            return math.acos(dot) * planetRadius;
        }

        /// <summary>Builds a singularity-free orthonormal tangent basis for any unit normal on the sphere.</summary>
        /// <remarks>
        /// Pre: unitNormal non-zero.
        /// Post: tangentA and tangentB are unit length, mutually orthogonal, and orthogonal to normalize(unitNormal).
        /// Side effects: none. Never references a fixed global Y-up vector.
        /// </remarks>
        public static void BuildTangentBasis(float3 unitNormal, out float3 tangentA, out float3 tangentB)
        {
            Contract.Requires(math.lengthsq(unitNormal) > 1e-6f, "unitNormal must be non-zero");

            float3 n = math.normalize(unitNormal);
            float3 reference = math.abs(n.x) < 0.9f ? new float3(1f, 0f, 0f) : new float3(0f, 0f, 1f);
            tangentA = math.normalize(math.cross(reference, n));
            tangentB = math.normalize(math.cross(n, tangentA));
        }

        /// <summary>Computes a deterministic 64-bit FNV-1a digest for snapshot and cross-client comparison.</summary>
        /// <remarks>
        /// Pre: tunnels non-null.
        /// Post: identical inputs yield identical 64-bit hash.
        /// Side effects: none.
        /// </remarks>
        public static ulong ComputePlanHash(ulong seed, int generatorVersion, float planetRadius, IReadOnlyList<TunnelPlan> tunnels)
        {
            Contract.Requires(tunnels != null, "tunnels required");

            ulong hash = 14695981039346656037UL;
            hash = MixHash(hash, seed);
            hash = MixHash(hash, (ulong)(uint)generatorVersion);
            hash = MixHash(hash, (ulong)(uint)math.round(planetRadius * 100f));
            hash = MixHash(hash, (ulong)(uint)tunnels.Count);

            for (int i = 0; i < tunnels.Count; i++)
            {
                TunnelPlan t = tunnels[i];
                hash = MixHash(hash, (ulong)(uint)t.TunnelId);
                hash = MixFloat3(hash, t.EntryPortal.UnitDirection);
                hash = MixFloat3(hash, t.ExitPortal.UnitDirection);
                hash = MixHash(hash, (ulong)(uint)t.Segments.Count);
                hash = MixHash(hash, (ulong)(uint)math.round(t.TotalLengthM * 100f));
                hash = MixHash(hash, (ulong)(uint)math.round(t.MinClearanceM * 100f));
                hash = MixHash(hash, (ulong)(uint)t.ValidationReason);
            }

            return hash;
        }

        private static TunnelPlan BuildLinearTunnel(
            int tunnelId,
            TunnelPortal entryPortal,
            TunnelPortal exitPortal,
            float planetRadius,
            float sampleStepM,
            float maxDepthM,
            float clearanceM,
            Func<float3, float, bool> isSubsurfaceSolid)
        {
            float totalArcM = ComputeSurfaceArcMeters(entryPortal.UnitDirection, exitPortal.UnitDirection, planetRadius);
            int segmentCount = math.max(2, (int)math.ceil(totalArcM / sampleStepM));
            float segArcM = totalArcM / segmentCount;

            var segments = new TunnelSegment[segmentCount];
            bool allPassable = true;
            float minObservedClearance = math.min(entryPortal.ClearanceM, exitPortal.ClearanceM);

            for (int i = 0; i < segmentCount; i++)
            {
                float t0 = (float)i / segmentCount;
                float t1 = (float)(i + 1) / segmentCount;
                float3 dir0 = SlerpUnit(entryPortal.UnitDirection, exitPortal.UnitDirection, t0);
                float3 dir1 = SlerpUnit(entryPortal.UnitDirection, exitPortal.UnitDirection, t1);
                float3 midDir = math.normalize(dir0 + dir1);

                // Smooth sine arch: 0 depth at both portals, peaking at maxDepthM at the tunnel midpoint.
                float midT = 0.5f * (t0 + t1);
                float depthM = math.sin(midT * math.PI) * maxDepthM;
                bool passable = isSubsurfaceSolid == null || !isSubsurfaceSolid(midDir, depthM);
                if (!passable)
                {
                    allPassable = false;
                }

                segments[i] = new TunnelSegment(i, i + 1, dir0, dir1, depthM, clearanceM, segArcM, passable);
                if (clearanceM < minObservedClearance)
                {
                    minObservedClearance = clearanceM;
                }
            }

            TunnelFailureReason reason = allPassable ? TunnelFailureReason.None : TunnelFailureReason.BlockedInteriorSegment;
            return new TunnelPlan(
                tunnelId,
                entryPortal,
                exitPortal,
                segments,
                totalArcM,
                minObservedClearance,
                allPassable,
                false,
                reason);
        }

        private static float3 RandomUnitSphereDirection(ref Pcg32 rng)
        {
            float z = rng.NextFloat() * 2f - 1f;
            float phi = rng.NextFloat() * (2f * math.PI);
            float r = math.sqrt(math.max(0f, 1f - z * z));
            return math.normalize(new float3(r * math.cos(phi), r * math.sin(phi), z));
        }

        private static bool IsFarEnoughFromExistingPortals(float3 candidate, List<float3> existing, float minSpacingM, float planetRadius)
        {
            for (int i = 0; i < existing.Count; i++)
            {
                if (ComputeSurfaceArcMeters(candidate, existing[i], planetRadius) < minSpacingM)
                {
                    return false;
                }
            }

            return true;
        }

        private static float3 ComputeGreatCircleTangent(float3 fromUnit, float3 toUnit)
        {
            float3 projected = toUnit - fromUnit * math.dot(toUnit, fromUnit);
            if (math.lengthsq(projected) <= 1e-6f)
            {
                BuildTangentBasis(fromUnit, out float3 fallback, out _);
                return fallback;
            }

            return math.normalize(projected);
        }

        private static float3 SlerpUnit(float3 a, float3 b, float t)
        {
            float dot = math.clamp(math.dot(a, b), -1f, 1f);
            float theta = math.acos(dot);
            if (theta < 1e-4f)
            {
                return math.normalize(math.lerp(a, b, t));
            }

            float sinTheta = math.sin(theta);
            float w0 = math.sin((1f - t) * theta) / sinTheta;
            float w1 = math.sin(t * theta) / sinTheta;
            return math.normalize(a * w0 + b * w1);
        }

        private static ulong MixSeedWithVersion(ulong seed, int version)
        {
            ulong v = (ulong)(uint)version;
            return unchecked(seed ^ (v * 0x9E3779B97F4A7C15UL));
        }

        private static ulong MixHash(ulong hash, ulong value)
        {
            unchecked
            {
                hash ^= value;
                hash *= 1099511628211UL;
                return hash;
            }
        }

        private static ulong MixFloat3(ulong hash, float3 v)
        {
            hash = MixHash(hash, (ulong)(uint)(int)math.round(v.x * 10000f));
            hash = MixHash(hash, (ulong)(uint)(int)math.round(v.y * 10000f));
            hash = MixHash(hash, (ulong)(uint)(int)math.round(v.z * 10000f));
            return hash;
        }
    }
}
