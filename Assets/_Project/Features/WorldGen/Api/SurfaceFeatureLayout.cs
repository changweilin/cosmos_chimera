using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>Category of deterministic 3D surface landform feature placed on general terrain (P3-45, P3-47).</summary>
    /// <remarks>REQ: docs/design/landform-identity.md. Pre: none. Post: stable integer values. Side effects: none.</remarks>
    public enum SurfaceFeatureKind
    {
        /// <summary>Solid overhanging rock ledge along a cavern_outer spring corridor (walkable underneath).</summary>
        RockShelf = 0,

        /// <summary>Shadowed ordinary cave/spring mouth arch with collapsed blocks; never triggers a dungeon.</summary>
        OrdinaryCaveMouth = 1,

        /// <summary>Stepped limestone return ramp linking a karst tiankeng floor back to the upper rim (slope &lt;= 30 deg).</summary>
        KarstReturnRamp = 2,

        /// <summary>Firm evaporative salt-crust ridge on eternal_day coasts bypassing brine pools.</summary>
        SaltCrustRidge = 3,

        /// <summary>Shallow hypersaline brine basin on eternal_day coasts where evaporation exceeds water supply.</summary>
        BrinePool = 4,

        /// <summary>Walkable shorefast/drifting sea-ice floe with pressure ridge on freezing eternal_night coasts.</summary>
        SeaIceFloe = 5,

        /// <summary>Ice-free geothermal open-water polynya on freezing eternal_night coasts with active geothermal heat.</summary>
        GeothermalPolynya = 6,
    }

    /// <summary>One deterministic general-surface landform feature placed on the sphere (P3-45, P3-47).</summary>
    /// <remarks>
    /// REQ: docs/design/landform-identity.md.
    /// Pre: built by <see cref="SurfaceFeaturePlanner"/> or tests.
    /// Post: immutable record; TriggersDungeon is always false for general surface features.
    /// Side effects: none.
    /// </remarks>
    public readonly struct SurfaceFeature
    {
        /// <summary>Creates a surface feature descriptor.</summary>
        /// <remarks>
        /// Pre: id &gt;= 0; kind defined; landformId non-empty; center and facing finite unit vectors;
        ///      radiusM &gt; 0, heightM &gt;= 0, lengthM &gt;= 0; triggersDungeon must be false for general surface features.
        /// Post: all properties populated verbatim.
        /// Side effects: none.
        /// </remarks>
        public SurfaceFeature(
            int id,
            SurfaceFeatureKind kind,
            string landformId,
            float3 center,
            float3 facing,
            float radiusM,
            float heightM,
            float lengthM,
            bool triggersDungeon,
            bool solid)
        {
            Contract.Requires(id >= 0, "id must be >= 0");
            Contract.Requires(Enum.IsDefined(typeof(SurfaceFeatureKind), kind), "kind must be defined");
            Contract.Requires(!string.IsNullOrWhiteSpace(landformId), "landformId is required");
            Contract.Requires(math.all(math.isfinite(center)) && math.abs(math.length(center) - 1f) < 1e-2f, "center must be unit");
            Contract.Requires(math.all(math.isfinite(facing)) && math.abs(math.length(facing) - 1f) < 1e-2f, "facing must be unit");
            Contract.Requires(math.isfinite(radiusM) && radiusM > 0f, "radiusM must be > 0");
            Contract.Requires(math.isfinite(heightM) && heightM >= 0f, "heightM must be >= 0");
            Contract.Requires(math.isfinite(lengthM) && lengthM >= 0f, "lengthM must be >= 0");
            Contract.Requires(!triggersDungeon, "general surface features must never trigger a dungeon");

            Id = id;
            Kind = kind;
            LandformId = landformId;
            Center = center;
            Facing = facing;
            RadiusM = radiusM;
            HeightM = heightM;
            LengthM = lengthM;
            TriggersDungeon = triggersDungeon;
            Solid = solid;
        }

        /// <summary>Stable 0-based index within <see cref="SurfaceFeatureLayout.Features"/>.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Id { get; }

        /// <summary>Surface feature category.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="SurfaceFeatureKind"/>. Side effects: none.</remarks>
        public SurfaceFeatureKind Kind { get; }

        /// <summary>Canonical general-surface landform owning this feature.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string LandformId { get; }

        /// <summary>Unit direction from planet center to the feature center.</summary>
        /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
        public float3 Center { get; }

        /// <summary>Unit tangent orientation axis perpendicular to <see cref="Center"/>.</summary>
        /// <remarks>Pre: none. Post: unit tangent vector. Side effects: none.</remarks>
        public float3 Facing { get; }

        /// <summary>Footprint half-width / radius in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>Vertical height or arch clearance in metres.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float HeightM { get; }

        /// <summary>Horizontal span/ramp length in metres (0 for round pools/floes).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float LengthM { get; }

        /// <summary>Always false for general surface features (separation from dungeon entrances).</summary>
        /// <remarks>Pre: none. Post: false. Side effects: none.</remarks>
        public bool TriggersDungeon { get; }

        /// <summary>Whether presentation builds blocking/walkable solid colliders for this feature.</summary>
        /// <remarks>Pre: none. Post: deterministic bool. Side effects: none.</remarks>
        public bool Solid { get; }
    }

    /// <summary>Immutable collection of general-surface landform features planned for a run (P3-45, P3-47).</summary>
    /// <remarks>
    /// REQ: docs/design/landform-identity.md.
    /// Pre: built by <see cref="SurfaceFeaturePlanner"/> or tests.
    /// Post: deterministic query helpers with zero allocations.
    /// Side effects: none.
    /// </remarks>
    public sealed class SurfaceFeatureLayout
    {
        /// <summary>Creates a surface feature layout.</summary>
        /// <remarks>Pre: features non-null. Post: properties expose inputs verbatim. Side effects: none.</remarks>
        public SurfaceFeatureLayout(IReadOnlyList<SurfaceFeature> features, ulong hash)
        {
            Contract.Requires(features != null, "features must not be null");
            Features = features;
            Hash = hash;
        }

        /// <summary>All placed surface features indexed by <see cref="SurfaceFeature.Id"/>.</summary>
        /// <remarks>Pre: none. Post: non-null, never mutated. Side effects: none.</remarks>
        public IReadOnlyList<SurfaceFeature> Features { get; }

        /// <summary>Order-sensitive FNV-1a digest of discrete feature attributes.</summary>
        /// <remarks>Pre: none. Post: deterministic across peers for identical inputs. Side effects: none.</remarks>
        public ulong Hash { get; }

        /// <summary>Shared empty layout when no surface features apply.</summary>
        /// <remarks>Pre: none. Post: Features.Count == 0. Side effects: none.</remarks>
        public static SurfaceFeatureLayout Empty { get; } = new SurfaceFeatureLayout(Array.Empty<SurfaceFeature>(), 0UL);

        /// <summary>Returns true when any feature of <paramref name="kind"/> lies within <paramref name="radiusM"/> of <paramref name="dir"/>.</summary>
        /// <remarks>
        /// Pre: dir finite unit vector; radiusM &gt;= 0; planetRadiusM &gt; 0.
        /// Post: compares spherical chord distance plus feature footprint against radiusM.
        /// Side effects: none.
        /// </remarks>
        public bool HasFeatureNear(float3 dir, float radiusM, SurfaceFeatureKind kind, float planetRadiusM)
        {
            Contract.Requires(math.all(math.isfinite(dir)) && math.abs(math.length(dir) - 1f) < 1e-2f, "dir must be unit");
            Contract.Requires(math.isfinite(radiusM) && radiusM >= 0f, "radiusM must be >= 0");
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be > 0");

            for (int i = 0; i < Features.Count; i++)
            {
                SurfaceFeature f = Features[i];
                if (f.Kind != kind) continue;
                float reach = radiusM + math.max(f.RadiusM, f.LengthM * 0.5f);
                float d = math.acos(math.clamp(math.dot(dir, f.Center), -1f, 1f)) * planetRadiusM;
                if (d <= reach)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Returns true when <paramref name="dir"/> falls inside a geothermal open-water polynya.</summary>
        /// <remarks>
        /// Pre: dir finite unit vector; planetRadiusM &gt; 0.
        /// Post: true iff within any <see cref="SurfaceFeatureKind.GeothermalPolynya"/> footprint.
        /// Side effects: none.
        /// </remarks>
        public bool IsInPolynya(float3 dir, float planetRadiusM)
        {
            return HasFeatureNear(dir, 0f, SurfaceFeatureKind.GeothermalPolynya, planetRadiusM);
        }

        /// <summary>Returns true when <paramref name="dir"/> lies inside an evaporative salt-crust ridge or brine pool.</summary>
        /// <remarks>
        /// Pre: dir finite unit vector; planetRadiusM &gt; 0.
        /// Post: true iff within any SaltCrustRidge or BrinePool footprint.
        /// Side effects: none.
        /// </remarks>
        public bool IsInSaltZone(float3 dir, float planetRadiusM)
        {
            return HasFeatureNear(dir, 0f, SurfaceFeatureKind.BrinePool, planetRadiusM) ||
                   HasFeatureNear(dir, 0f, SurfaceFeatureKind.SaltCrustRidge, planetRadiusM);
        }
    }
}
