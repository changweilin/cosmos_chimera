using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>The seven volcanic and geothermal surface feature kinds (P3-22).</summary>
    /// <remarks>REQ: docs/design/planet-world.md#火山地熱. Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum GeothermalKind
    {
        /// <summary>Walkable magma strip (4–6 m wide) dealing continuous Fire damage and igniting flammables.</summary>
        LavaFlow = 0,
        /// <summary>Ash-covered patch (8–14 m radius) slowing movement and lengthening dodge-roll cooldown.</summary>
        AshPlain = 1,
        /// <summary>Mud pool (4 m radius) slowing movement and periodically erupting for Earth damage + Weighted.</summary>
        MudVolcano = 2,
        /// <summary>Thermal vent (2.5 m radius) erupting on a 15 s cycle for Fire/Water damage + upward/outward launch.</summary>
        Geyser = 3,
        /// <summary>Sulfur fume ring (5 m radius) applying continuous Toxin (Blight) and Sunder buildup.</summary>
        SulfurVent = 4,
        /// <summary>Shallow hot spring (4.5 m radius) healing out of combat and clearing Frostbite.</summary>
        HotSpring = 5,
        /// <summary>Natural gas vent (3.5 m radius) that detonates on fire/lightning/lava contact with a 30 s recharge.</summary>
        GasVent = 6,
    }

    /// <summary>Deterministic cycle state of a periodic geothermal feature (MudVolcano or Geyser).</summary>
    /// <remarks>REQ: docs/design/planet-world.md#火山地熱. Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum GeothermalPhase
    {
        /// <summary>Idle / resting phase.</summary>
        Dormant = 0,
        /// <summary>Telegraph phase immediately before eruption.</summary>
        Warning = 1,
        /// <summary>Active eruption phase dealing damage and knockback/ailments.</summary>
        Erupting = 2,
    }

    /// <summary>One placed volcanic/geothermal feature on the planet surface.</summary>
    /// <remarks>
    /// REQ: docs/design/planet-world.md#火山地熱. Pre: built by <see cref="GeothermalPlanner"/> or tests.
    /// Post: immutable value. Side effects: none.
    /// </remarks>
    public readonly struct GeothermalFeature
    {
        /// <summary>Creates a geothermal feature record.</summary>
        /// <remarks>
        /// Pre: id &gt;= 0; kind defined; center unit; along unit and orthogonal to center; radiusM &gt; 0; lengthM &gt;= 0;
        ///      phaseOffsetMs &gt;= 0; region &gt;= 0.
        /// Post: properties return the arguments unchanged.
        /// Side effects: none.
        /// </remarks>
        public GeothermalFeature(int id, GeothermalKind kind, float3 center, float3 along, float radiusM,
            float lengthM, int phaseOffsetMs, int region)
        {
            Contract.Requires(id >= 0, "id must be >= 0");
            Contract.Requires(kind >= GeothermalKind.LavaFlow && kind <= GeothermalKind.GasVent, "undefined GeothermalKind");
            Contract.Requires(math.all(math.isfinite(center)) && math.abs(math.length(center) - 1f) < 1e-2f, "center must be unit");
            Contract.Requires(math.all(math.isfinite(along)) && math.abs(math.length(along) - 1f) < 1e-2f, "along must be unit");
            Contract.Requires(math.isfinite(radiusM) && radiusM > 0f, "radiusM must be > 0");
            Contract.Requires(math.isfinite(lengthM) && lengthM >= 0f, "lengthM must be >= 0");
            Contract.Requires(phaseOffsetMs >= 0, "phaseOffsetMs must be >= 0");
            Contract.Requires(region >= 0, "region must be >= 0");

            Id = id;
            Kind = kind;
            Center = center;
            Along = along;
            RadiusM = radiusM;
            LengthM = lengthM;
            PhaseOffsetMs = phaseOffsetMs;
            Region = region;
        }

        /// <summary>Stable 0-based index within <see cref="GeothermalLayout.Features"/>.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Id { get; }

        /// <summary>Feature category.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="GeothermalKind"/>. Side effects: none.</remarks>
        public GeothermalKind Kind { get; }

        /// <summary>Unit direction from planet center to the feature midpoint.</summary>
        /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
        public float3 Center { get; }

        /// <summary>Unit tangent direction along a strip (<see cref="GeothermalKind.LavaFlow"/>) or orientation axis.</summary>
        /// <remarks>Pre: none. Post: unit tangent perpendicular to Center. Side effects: none.</remarks>
        public float3 Along { get; }

        /// <summary>Half-width in metres for <see cref="GeothermalKind.LavaFlow"/>, or circular radius for all other kinds.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>End-to-end strip length in metres for <see cref="GeothermalKind.LavaFlow"/>; 0 for circular features.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float LengthM { get; }

        /// <summary>Deterministic phase offset in ms for periodic features (MudVolcano / Geyser).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PhaseOffsetMs { get; }

        /// <summary>Region index owning this feature.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Region { get; }
    }

    /// <summary>
    /// Rule-layer constants and deterministic geometry/phase queries for volcanic geothermal features.
    /// REQ: docs/design/planet-world.md#火山地熱.
    /// </summary>
    /// <remarks>Pre: none. Post: pure and integer-deterministic across peers. Side effects: none.</remarks>
    public static class GeothermalRules
    {
        /// <summary>Lava flow damage per second in permille of MaxHP (3%).</summary>
        /// <remarks>Pre: none. Post: 30. Side effects: none.</remarks>
        public const int LavaDamagePermillePerS = 30;

        /// <summary>Ash plain movement speed multiplier (0.85x).</summary>
        /// <remarks>Pre: none. Post: 0.85f. Side effects: none.</remarks>
        public const float AshMoveSpeedScale = 0.85f;

        /// <summary>Ash plain dodge-roll cooldown multiplier (1.15x).</summary>
        /// <remarks>Pre: none. Post: 1.15f. Side effects: none.</remarks>
        public const float AshRollCooldownScale = 1.15f;

        /// <summary>Mud volcano pool radius in metres.</summary>
        /// <remarks>Pre: none. Post: 4f. Side effects: none.</remarks>
        public const float MudVolcanoRadiusM = 4f;

        /// <summary>Mud volcano movement speed multiplier (0.75x).</summary>
        /// <remarks>Pre: none. Post: 0.75f. Side effects: none.</remarks>
        public const float MudMoveSpeedScale = 0.75f;

        /// <summary>Mud volcano cycle length in ms (12 s).</summary>
        /// <remarks>Pre: none. Post: 12000. Side effects: none.</remarks>
        public const int MudCycleMs = 12_000;

        /// <summary>Mud volcano telegraph duration before eruption in ms (1.5 s).</summary>
        /// <remarks>Pre: none. Post: 1500. Side effects: none.</remarks>
        public const int MudWarningMs = 1500;

        /// <summary>Mud volcano active eruption window in ms (1.5 s).</summary>
        /// <remarks>Pre: none. Post: 1500. Side effects: none.</remarks>
        public const int MudEruptMs = 1500;

        /// <summary>Mud volcano eruption Earth damage in permille of MaxHP (6%).</summary>
        /// <remarks>Pre: none. Post: 60. Side effects: none.</remarks>
        public const int MudEruptDamagePermille = 60;

        /// <summary>Mud volcano Weighted ailment buildup applied on eruption.</summary>
        /// <remarks>Pre: none. Post: 100. Side effects: none.</remarks>
        public const int MudWeightedBuildup = 100;

        /// <summary>Geyser vent radius in metres.</summary>
        /// <remarks>Pre: none. Post: 2.5f. Side effects: none.</remarks>
        public const float GeyserRadiusM = 2.5f;

        /// <summary>Geyser cycle length in ms (15 s: 10 s dormant + 2 s warning + 3 s erupting).</summary>
        /// <remarks>Pre: none. Post: 15000. Side effects: none.</remarks>
        public const int GeyserCycleMs = 15_000;

        /// <summary>Geyser dormant duration in ms (10 s).</summary>
        /// <remarks>Pre: none. Post: 10000. Side effects: none.</remarks>
        public const int GeyserDormantMs = 10_000;

        /// <summary>Geyser warning duration in ms (2 s).</summary>
        /// <remarks>Pre: none. Post: 2000. Side effects: none.</remarks>
        public const int GeyserWarningMs = 2000;

        /// <summary>Geyser active eruption duration in ms (3 s).</summary>
        /// <remarks>Pre: none. Post: 3000. Side effects: none.</remarks>
        public const int GeyserEruptMs = 3000;

        /// <summary>Geyser eruption Fire/Water damage in permille of MaxHP (10%).</summary>
        /// <remarks>Pre: none. Post: 100. Side effects: none.</remarks>
        public const int GeyserDamagePermille = 100;

        /// <summary>Geyser upward launch speed in m/s.</summary>
        /// <remarks>Pre: none. Post: 6f. Side effects: none.</remarks>
        public const float GeyserLaunchUpMps = 6f;

        /// <summary>Geyser outward launch speed in m/s.</summary>
        /// <remarks>Pre: none. Post: 3f. Side effects: none.</remarks>
        public const float GeyserLaunchSideMps = 3f;

        /// <summary>Sulfur vent fume radius in metres.</summary>
        /// <remarks>Pre: none. Post: 5f. Side effects: none.</remarks>
        public const float SulfurVentRadiusM = 5f;

        /// <summary>Sulfur vent Toxin (Blight) buildup per second.</summary>
        /// <remarks>Pre: none. Post: 25. Side effects: none.</remarks>
        public const int SulfurToxinBuildupPerS = 25;

        /// <summary>Sulfur vent Sunder buildup per second.</summary>
        /// <remarks>Pre: none. Post: 20. Side effects: none.</remarks>
        public const int SulfurSunderBuildupPerS = 20;

        /// <summary>Hot spring pool radius in metres.</summary>
        /// <remarks>Pre: none. Post: 4.5f. Side effects: none.</remarks>
        public const float HotSpringRadiusM = 4.5f;

        /// <summary>Hot spring out-of-combat heal per second in permille of MaxHP (4%).</summary>
        /// <remarks>Pre: none. Post: 40. Side effects: none.</remarks>
        public const int HotSpringHealPermillePerS = 40;

        /// <summary>Natural gas vent mist radius in metres.</summary>
        /// <remarks>Pre: none. Post: 3.5f. Side effects: none.</remarks>
        public const float GasVentRadiusM = 3.5f;

        /// <summary>Natural gas detonation blast radius in metres.</summary>
        /// <remarks>Pre: none. Post: 6f. Side effects: none.</remarks>
        public const float GasBlastRadiusM = 6f;

        /// <summary>Natural gas recharge time after detonation in ms (30 s).</summary>
        /// <remarks>Pre: none. Post: 30000. Side effects: none.</remarks>
        public const int GasRechargeMs = 30_000;

        /// <summary>Natural gas detonation Fire damage in permille of MaxHP (18%).</summary>
        /// <remarks>Pre: none. Post: 180. Side effects: none.</remarks>
        public const int GasBlastDamagePermille = 180;

        /// <summary>Fixed simulation step interval in ms (1 s).</summary>
        /// <remarks>Pre: none. Post: 1000. Side effects: none.</remarks>
        public const int TickStepMs = 1000;

        /// <summary>Surface distance in metres from <paramref name="direction"/> to the feature's centerline or center.</summary>
        /// <remarks>
        /// Pre: direction unit; planetRadiusM &gt; 0.
        /// Post: &gt;= 0. For <see cref="GeothermalKind.LavaFlow"/> this is distance to the strip segment; for circular
        ///       kinds it is surface arc distance to <see cref="GeothermalFeature.Center"/>.
        /// Side effects: none.
        /// </remarks>
        public static float DistanceM(in GeothermalFeature f, float3 direction, float planetRadiusM)
        {
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be > 0");
            if (f.Kind == GeothermalKind.LavaFlow && f.LengthM > 0f)
            {
                // Within 30 m on R >= 320 m the sphere is flat to < 1e-3 m: tangent-plane segment distance matches QuakeCrack.
                float3 d = (direction - f.Center) * planetRadiusM;
                float along = math.dot(d, f.Along);
                float3 across = d - f.Along * along - f.Center * math.dot(d, f.Center);
                float over = math.max(0f, math.abs(along) - f.LengthM * 0.5f);
                return math.sqrt(over * over + math.lengthsq(across));
            }

            float dot = math.clamp(math.dot(f.Center, direction), -1f, 1f);
            return math.acos(dot) * planetRadiusM;
        }

        /// <summary>Whether <paramref name="direction"/> (with optional body radius) overlaps <paramref name="f"/>.</summary>
        /// <remarks>
        /// Pre: direction unit; planetRadiusM &gt; 0; extraRadiusM &gt;= 0.
        /// Post: true iff DistanceM &lt;= f.RadiusM + extraRadiusM.
        /// Side effects: none.
        /// </remarks>
        public static bool Contains(in GeothermalFeature f, float3 direction, float planetRadiusM, float extraRadiusM = 0f)
        {
            Contract.Requires(extraRadiusM >= 0f && math.isfinite(extraRadiusM), "extraRadiusM must be >= 0");
            return DistanceM(f, direction, planetRadiusM) <= f.RadiusM + extraRadiusM;
        }

        /// <summary>Deterministic cycle phase of <paramref name="f"/> at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: nowMs &gt;= 0.
        /// Post: for MudVolcano and Geyser returns Dormant/Warning/Erupting from integer modulo arithmetic;
        ///       for non-periodic kinds always returns Dormant.
        /// Side effects: none.
        /// </remarks>
        public static GeothermalPhase PhaseAt(in GeothermalFeature f, long nowMs, out long cycleIndex)
        {
            Contract.Requires(nowMs >= 0L, "nowMs must be >= 0");
            if (f.Kind == GeothermalKind.MudVolcano)
            {
                long shifted = nowMs + f.PhaseOffsetMs;
                cycleIndex = shifted / MudCycleMs;
                long t = shifted % MudCycleMs;
                long dormantMs = MudCycleMs - MudWarningMs - MudEruptMs;
                if (t < dormantMs) return GeothermalPhase.Dormant;
                return t < dormantMs + MudWarningMs ? GeothermalPhase.Warning : GeothermalPhase.Erupting;
            }

            if (f.Kind == GeothermalKind.Geyser)
            {
                long shifted = nowMs + f.PhaseOffsetMs;
                cycleIndex = shifted / GeyserCycleMs;
                long t = shifted % GeyserCycleMs;
                if (t < GeyserDormantMs) return GeothermalPhase.Dormant;
                return t < GeyserDormantMs + GeyserWarningMs ? GeothermalPhase.Warning : GeothermalPhase.Erupting;
            }

            cycleIndex = 0L;
            return GeothermalPhase.Dormant;
        }
    }

    /// <summary>All volcanic/geothermal features placed for one run.</summary>
    /// <remarks>REQ: docs/design/planet-world.md#火山地熱. Pre: built by <see cref="GeothermalPlanner"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class GeothermalLayout
    {
        /// <summary>Creates a layout from placed features and their snapshot hash.</summary>
        /// <remarks>Pre: features non-null. Post: properties expose the inputs. Side effects: none.</remarks>
        public GeothermalLayout(IReadOnlyList<GeothermalFeature> features, ulong hash)
        {
            Contract.Requires(features != null, "features must not be null");
            Features = features;
            Hash = hash;
        }

        /// <summary>All placed geothermal features, indexed by <see cref="GeothermalFeature.Id"/>.</summary>
        /// <remarks>Pre: none. Post: non-null; never mutated. Side effects: none.</remarks>
        public IReadOnlyList<GeothermalFeature> Features { get; }

        /// <summary>FNV-1a snapshot hash of discrete feature attributes (kind, region, dimensions, phase offset).</summary>
        /// <remarks>Pre: none. Post: deterministic across peers for the same seed and inputs. Side effects: none.</remarks>
        public ulong Hash { get; }

        /// <summary>Empty layout for planets/scenes without geothermal features.</summary>
        /// <remarks>Pre: none. Post: Features.Count == 0. Side effects: none.</remarks>
        public static GeothermalLayout Empty { get; } = new GeothermalLayout(Array.Empty<GeothermalFeature>(), 0UL);
    }
}
