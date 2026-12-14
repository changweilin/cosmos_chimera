using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>The five seafloor underwater feature kinds (P3-23).</summary>
    /// <remarks>REQ: docs/design/underwater.md#5. Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum UnderwaterFeatureKind
    {
        /// <summary>Shallow reef (2–12 m depth): harvestable Water/Wood materials and pearl ore; Water/Light habitat.</summary>
        CoralReef = 0,
        /// <summary>Hydrothermal vent (&gt; 8 m or lava/ocean planet): oxygen bubble column + 15 s thermal eruption (8% HP).</summary>
        DeepSeaVent = 1,
        /// <summary>Rare deep-sea whale skeleton (ocean or R &gt;= 960, 1–2/planet): 2★–3★ Bone/Shadow harvestable.</summary>
        WhaleFall = 2,
        /// <summary>Era-styled sunken vessel (1–3/planet): 1 underwater treasure chest + 1 guardian elite.</summary>
        Shipwreck = 3,
        /// <summary>Underwater tall kelp (2–10 m depth): grants stealth cover like surface tall grass.</summary>
        KelpForest = 4,
    }

    /// <summary>One placed seafloor feature in the ocean (P3-23).</summary>
    /// <remarks>REQ: docs/design/underwater.md#5. Pre: built by <see cref="UnderwaterPlanner"/> or tests. Post: immutable. Side effects: none.</remarks>
    public readonly struct UnderwaterFeature
    {
        /// <summary>Creates an underwater seafloor feature record.</summary>
        /// <remarks>
        /// Pre: id &gt;= 0; kind defined; center unit; radiusM &gt; 0; depthM &gt; 0; phaseOffsetMs &gt;= 0; region &gt;= 0.
        /// Post: properties return the arguments unchanged.
        /// Side effects: none.
        /// </remarks>
        public UnderwaterFeature(int id, UnderwaterFeatureKind kind, float3 center, float radiusM, float depthM,
            int phaseOffsetMs, WorldEra era, int region)
        {
            Contract.Requires(id >= 0, "id must be >= 0");
            Contract.Requires(kind >= UnderwaterFeatureKind.CoralReef && kind <= UnderwaterFeatureKind.KelpForest,
                "undefined UnderwaterFeatureKind");
            Contract.Requires(math.all(math.isfinite(center)) && math.abs(math.length(center) - 1f) < 1e-2f, "center must be unit");
            Contract.Requires(math.isfinite(radiusM) && radiusM > 0f, "radiusM must be > 0");
            Contract.Requires(math.isfinite(depthM) && depthM > 0f, "depthM must be > 0");
            Contract.Requires(phaseOffsetMs >= 0, "phaseOffsetMs must be >= 0");
            Contract.Requires(region >= 0, "region must be >= 0");

            Id = id;
            Kind = kind;
            Center = center;
            RadiusM = radiusM;
            DepthM = depthM;
            PhaseOffsetMs = phaseOffsetMs;
            Era = era;
            Region = region;
        }

        /// <summary>Stable 0-based index within <see cref="UnderwaterLayout.Features"/>.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Id { get; }

        /// <summary>Seafloor feature kind.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="UnderwaterFeatureKind"/>. Side effects: none.</remarks>
        public UnderwaterFeatureKind Kind { get; }

        /// <summary>Unit direction from planet center to the seafloor feature center.</summary>
        /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
        public float3 Center { get; }

        /// <summary>Footprint radius in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>Water depth at the feature center in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float DepthM { get; }

        /// <summary>Deterministic eruption cycle offset in ms for <see cref="UnderwaterFeatureKind.DeepSeaVent"/>.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PhaseOffsetMs { get; }

        /// <summary>Planet era used to style <see cref="UnderwaterFeatureKind.Shipwreck"/>.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public WorldEra Era { get; }

        /// <summary>Owning region index.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Region { get; }
    }

    /// <summary>
    /// Rule-layer constants and deterministic geometry/phase queries for underwater exploration and seafloor features.
    /// REQ: docs/design/underwater.md.
    /// </summary>
    /// <remarks>Pre: none. Post: pure and deterministic across peers. Side effects: none.</remarks>
    public static class UnderwaterRules
    {
        /// <summary>Water depth threshold (m) above which diving &amp; oxygen consumption begin.</summary>
        /// <remarks>Pre: none. Post: 1f. Side effects: none.</remarks>
        public const float SubmergedDepthThresholdM = 1f;

        /// <summary>Minimum seafloor depth (m) for spawning underwater features.</summary>
        /// <remarks>Pre: none. Post: 2f. Side effects: none.</remarks>
        public const float FeatureMinDepthM = 2f;

        /// <summary>Base maximum oxygen duration in ms (90 s).</summary>
        /// <remarks>Pre: none. Post: 90000. Side effects: none.</remarks>
        public const int BaseMaxOxygenMs = 90_000;

        /// <summary>Oxygen drain rate multiplier (permille) when party has Dive (0.5x = 180 s effective).</summary>
        /// <remarks>Pre: none. Post: 500. Side effects: none.</remarks>
        public const int DiveDrainPermille = 500;

        /// <summary>Oxygen recovery rate in ms of oxygen per second (30 s/s).</summary>
        /// <remarks>Pre: none. Post: 30000. Side effects: none.</remarks>
        public const int RecoveryMsPerSec = 30_000;

        /// <summary>Hypoxia HP loss per second in permille of MaxHP (5%).</summary>
        /// <remarks>Pre: none. Post: 50. Side effects: none.</remarks>
        public const int HypoxiaDamagePermillePerS = 50;

        /// <summary>Upward emergency buoyancy speed (m/s) applied while hypoxic.</summary>
        /// <remarks>Pre: none. Post: 1.5f. Side effects: none.</remarks>
        public const float HypoxiaBuoyancyMps = 1.5f;

        /// <summary>Low-oxygen HUD warning threshold in permille (25%).</summary>
        /// <remarks>Pre: none. Post: 250. Side effects: none.</remarks>
        public const int LowOxygenWarningPermille = 250;

        /// <summary>Underwater third-person camera distance scale (0.85x).</summary>
        /// <remarks>Pre: none. Post: 0.85f. Side effects: none.</remarks>
        public const float CameraDistanceScale = 0.85f;

        /// <summary>Underwater move speed scale (permille) for non-aquatic terrestrial creatures (0.85x).</summary>
        /// <remarks>Pre: none. Post: 850. Side effects: none.</remarks>
        public const int TerrestrialMoveSpeedPermille = 850;

        /// <summary>Underwater Fire move power scale in permille (-30%).</summary>
        /// <remarks>Pre: none. Post: 700. Side effects: none.</remarks>
        public const int FirePowerPermille = 700;

        /// <summary>Underwater Thunder move hit-volume expansion in percent (+15%).</summary>
        /// <remarks>Pre: none. Post: 15. Side effects: none.</remarks>
        public const int ThunderRangeBonusPercent = 15;

        /// <summary>Underwater Thunder Shock/Conductive ailment buildup multiplier in permille (+25%).</summary>
        /// <remarks>Pre: none. Post: 1250. Side effects: none.</remarks>
        public const int ThunderAilmentBuildupPermille = 1250;

        /// <summary>DeepSeaVent eruption cycle in ms (15 s, matching P3-22 Geyser).</summary>
        /// <remarks>Pre: none. Post: 15000. Side effects: none.</remarks>
        public const int VentCycleMs = 15_000;

        /// <summary>DeepSeaVent dormant duration in ms (10 s).</summary>
        /// <remarks>Pre: none. Post: 10000. Side effects: none.</remarks>
        public const int VentDormantMs = 10_000;

        /// <summary>DeepSeaVent telegraph duration in ms (2 s).</summary>
        /// <remarks>Pre: none. Post: 2000. Side effects: none.</remarks>
        public const int VentWarningMs = 2000;

        /// <summary>DeepSeaVent active eruption duration in ms (3 s).</summary>
        /// <remarks>Pre: none. Post: 3000. Side effects: none.</remarks>
        public const int VentEruptMs = 3000;

        /// <summary>DeepSeaVent thermal eruption Fire/Water damage in permille of MaxHP (8%).</summary>
        /// <remarks>Pre: none. Post: 80. Side effects: none.</remarks>
        public const int VentDamagePermille = 80;

        /// <summary>Surface arc distance in metres from <paramref name="direction"/> to <paramref name="f"/>'s center.</summary>
        /// <remarks>Pre: direction unit; planetRadiusM &gt; 0. Post: &gt;= 0. Side effects: none.</remarks>
        public static float DistanceM(in UnderwaterFeature f, float3 direction, float planetRadiusM)
        {
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be > 0");
            float dot = math.clamp(math.dot(f.Center, direction), -1f, 1f);
            return math.acos(dot) * planetRadiusM;
        }

        /// <summary>Whether <paramref name="direction"/> (plus optional radius) overlaps <paramref name="f"/>.</summary>
        /// <remarks>Pre: direction unit; planetRadiusM &gt; 0; extraRadiusM &gt;= 0. Post: bool. Side effects: none.</remarks>
        public static bool Contains(in UnderwaterFeature f, float3 direction, float planetRadiusM, float extraRadiusM = 0f)
        {
            Contract.Requires(extraRadiusM >= 0f && math.isfinite(extraRadiusM), "extraRadiusM must be >= 0");
            return DistanceM(f, direction, planetRadiusM) <= f.RadiusM + extraRadiusM;
        }

        /// <summary>Deterministic thermal cycle phase of a <see cref="UnderwaterFeatureKind.DeepSeaVent"/> at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: nowMs &gt;= 0.
        /// Post: returns Dormant/Warning/Erupting for DeepSeaVent; Dormant for all other kinds.
        /// Side effects: none.
        /// </remarks>
        public static GeothermalPhase VentPhaseAt(in UnderwaterFeature f, long nowMs, out long cycleIndex)
        {
            Contract.Requires(nowMs >= 0L, "nowMs must be >= 0");
            if (f.Kind != UnderwaterFeatureKind.DeepSeaVent)
            {
                cycleIndex = 0L;
                return GeothermalPhase.Dormant;
            }

            long shifted = nowMs + f.PhaseOffsetMs;
            cycleIndex = shifted / VentCycleMs;
            long t = shifted % VentCycleMs;
            if (t < VentDormantMs) return GeothermalPhase.Dormant;
            return t < VentDormantMs + VentWarningMs ? GeothermalPhase.Warning : GeothermalPhase.Erupting;
        }
    }

    /// <summary>All seafloor features placed for one run (P3-23).</summary>
    /// <remarks>REQ: docs/design/underwater.md#5. Pre: built by <see cref="UnderwaterPlanner"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class UnderwaterLayout
    {
        /// <summary>Creates an underwater layout from placed features and their snapshot hash.</summary>
        /// <remarks>Pre: features non-null. Post: properties expose inputs. Side effects: none.</remarks>
        public UnderwaterLayout(IReadOnlyList<UnderwaterFeature> features, ulong hash)
        {
            Contract.Requires(features != null, "features must not be null");
            Features = features;
            Hash = hash;
        }

        /// <summary>All placed underwater seafloor features, indexed by <see cref="UnderwaterFeature.Id"/>.</summary>
        /// <remarks>Pre: none. Post: non-null; never mutated. Side effects: none.</remarks>
        public IReadOnlyList<UnderwaterFeature> Features { get; }

        /// <summary>FNV-1a snapshot hash of discrete seafloor feature attributes.</summary>
        /// <remarks>Pre: none. Post: deterministic across peers. Side effects: none.</remarks>
        public ulong Hash { get; }

        /// <summary>Empty layout for planets without oceans.</summary>
        /// <remarks>Pre: none. Post: Features.Count == 0. Side effects: none.</remarks>
        public static UnderwaterLayout Empty { get; } = new UnderwaterLayout(Array.Empty<UnderwaterFeature>(), 0UL);

        /// <summary>True when <paramref name="direction"/> lies inside any <see cref="UnderwaterFeatureKind.KelpForest"/>.</summary>
        /// <remarks>Pre: direction unit; planetRadiusM &gt; 0. Post: bool. Side effects: none.</remarks>
        public bool IsInKelpForest(float3 direction, float planetRadiusM)
        {
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be > 0");
            for (int i = 0; i < Features.Count; i++)
            {
                UnderwaterFeature f = Features[i];
                if (f.Kind == UnderwaterFeatureKind.KelpForest && UnderwaterRules.Contains(f, direction, planetRadiusM))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when <paramref name="direction"/> lies inside any <see cref="UnderwaterFeatureKind.DeepSeaVent"/> oxygen bubble column.</summary>
        /// <remarks>Pre: direction unit; planetRadiusM &gt; 0. Post: bool. Side effects: none.</remarks>
        public bool IsInVentBubbleColumn(float3 direction, float planetRadiusM)
        {
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be > 0");
            for (int i = 0; i < Features.Count; i++)
            {
                UnderwaterFeature f = Features[i];
                if (f.Kind == UnderwaterFeatureKind.DeepSeaVent && UnderwaterRules.Contains(f, direction, planetRadiusM))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
