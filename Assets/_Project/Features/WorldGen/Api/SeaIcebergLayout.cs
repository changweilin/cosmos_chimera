using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>One floating sea iceberg placed in cold/polar ocean waters (P3-28).</summary>
    /// <remarks>
    /// REQ: docs/design/planet-world.md#寒帶地形.
    /// Pre: built by <see cref="SeaIcebergPlanner"/> or tests.
    /// Post: immutable record with valid unit direction and positive physical dimensions.
    /// Side effects: none.
    /// </remarks>
    public readonly struct SeaIceberg
    {
        /// <summary>Creates a sea iceberg record.</summary>
        /// <remarks>
        /// Pre: id &gt;= 0; center finite unit vector; radiusM, crownHeightM, keelDepthM finite and &gt; 0;
        ///      yawRad finite; variant &gt;= 0.
        /// Post: properties return the arguments unchanged.
        /// Side effects: none.
        /// </remarks>
        public SeaIceberg(
            int id,
            float3 center,
            float radiusM,
            float crownHeightM,
            float keelDepthM,
            float yawRad,
            int variant)
        {
            Contract.Requires(id >= 0, "id must be >= 0");
            Contract.Requires(math.all(math.isfinite(center)) && math.abs(math.length(center) - 1f) < 1e-2f,
                "center must be unit");
            Contract.Requires(math.isfinite(radiusM) && radiusM > 0f, "radiusM must be > 0");
            Contract.Requires(math.isfinite(crownHeightM) && crownHeightM > 0f, "crownHeightM must be > 0");
            Contract.Requires(math.isfinite(keelDepthM) && keelDepthM > 0f, "keelDepthM must be > 0");
            Contract.Requires(math.isfinite(yawRad), "yawRad must be finite");
            Contract.Requires(variant >= 0, "variant must be >= 0");

            Id = id;
            Center = center;
            RadiusM = radiusM;
            CrownHeightM = crownHeightM;
            KeelDepthM = keelDepthM;
            YawRad = yawRad;
            Variant = variant;
        }

        /// <summary>Stable 0-based index within <see cref="SeaIcebergLayout.Icebergs"/>.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Id { get; }

        /// <summary>Unit direction from planet center to the iceberg center.</summary>
        /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
        public float3 Center { get; }

        /// <summary>Horizontal collision/footprint radius in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>Visible glacier height above sea level in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float CrownHeightM { get; }

        /// <summary>Submerged keel depth below sea level in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float KeelDepthM { get; }

        /// <summary>Heading rotation around the local up axis in radians.</summary>
        /// <remarks>Pre: none. Post: finite radians. Side effects: none.</remarks>
        public float YawRad { get; }

        /// <summary>Silhouette variant index (0: spire, 1: tabular floe, 2: twin ridge).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Variant { get; }
    }

    /// <summary>All floating sea icebergs planned for one planet run (P3-28).</summary>
    /// <remarks>
    /// REQ: docs/design/planet-world.md#寒帶地形.
    /// Pre: built by <see cref="SeaIcebergPlanner"/> or tests.
    /// Post: immutable collection with deterministic snapshot hash.
    /// Side effects: none.
    /// </remarks>
    public sealed class SeaIcebergLayout
    {
        /// <summary>Creates a sea iceberg layout from placed icebergs and their snapshot hash.</summary>
        /// <remarks>Pre: icebergs non-null. Post: properties expose inputs. Side effects: none.</remarks>
        public SeaIcebergLayout(IReadOnlyList<SeaIceberg> icebergs, ulong hash)
        {
            Contract.Requires(icebergs != null, "icebergs must not be null");
            Icebergs = icebergs;
            Hash = hash;
        }

        /// <summary>All placed sea icebergs, indexed by <see cref="SeaIceberg.Id"/>.</summary>
        /// <remarks>Pre: none. Post: non-null; never mutated. Side effects: none.</remarks>
        public IReadOnlyList<SeaIceberg> Icebergs { get; }

        /// <summary>FNV-1a snapshot hash of discrete/quantized iceberg attributes.</summary>
        /// <remarks>Pre: none. Post: deterministic across peers. Side effects: none.</remarks>
        public ulong Hash { get; }

        /// <summary>Empty layout for ice-free planets or planets without oceans.</summary>
        /// <remarks>Pre: none. Post: Icebergs.Count == 0. Side effects: none.</remarks>
        public static SeaIcebergLayout Empty { get; } = new SeaIcebergLayout(Array.Empty<SeaIceberg>(), 0UL);

        /// <summary>True when <paramref name="direction"/> (plus optional clearance) overlaps any placed iceberg.</summary>
        /// <remarks>
        /// Pre: direction finite unit vector; planetRadiusM finite and &gt; 0; extraRadiusM finite and &gt;= 0.
        /// Post: returns true if great-circle arc distance &lt;= iceberg.RadiusM + extraRadiusM for any iceberg.
        /// Side effects: none.
        /// </remarks>
        public bool Overlaps(float3 direction, float planetRadiusM, float extraRadiusM = 0f)
        {
            Contract.Requires(math.all(math.isfinite(direction)) && math.abs(math.length(direction) - 1f) < 1e-2f,
                "direction must be unit");
            Contract.Requires(math.isfinite(planetRadiusM) && planetRadiusM > 0f, "planetRadiusM must be > 0");
            Contract.Requires(math.isfinite(extraRadiusM) && extraRadiusM >= 0f, "extraRadiusM must be >= 0");

            for (int i = 0; i < Icebergs.Count; i++)
            {
                SeaIceberg ib = Icebergs[i];
                float dot = math.clamp(math.dot(ib.Center, direction), -1f, 1f);
                float distM = math.acos(dot) * planetRadiusM;
                if (distM <= ib.RadiusM + extraRadiusM)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
