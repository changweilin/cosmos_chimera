using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using UnityEngine;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Low-polygon silhouette a scatter item is drawn with beyond the near field.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum FarShape
    {
        /// <summary>Not drawn in the distance (small rocks, logs, undergrowth).</summary>
        None = -1,
        Conifer = 0,
        Broadleaf = 1,
        Umbrella = 2,
        Snag = 3,
        Mushroom = 4,


        /// <summary>Upright column: cactus, basalt columns.</summary>
        Column = 5,
        Spire = 6,
        Boulder = 7,
        Crystal = 8,
        Cypress = 9,
        Birch = 10,
        Palm = 11,
        BareBroadleaf = 12,
        BareBirch = 13,
        BareWillow = 14,
        Willow = 15,
    }


    /// <summary>
    /// Silhouette meshes of the far scenery layer (P1-15): 20–55 triangles per item, merged many to a mesh.
    /// REQ: vision.md#美術投資 第 5 項 (遠景 LOD／impostor); phase-1.md P1-15 (90 m 外仍看得到樹與建築輪廓).
    /// </summary>
    /// <remarks>
    /// Real geometry rather than camera-facing cards: on a small planet the camera sees distant trees from above as
    /// often as from the side, and flat colour under fog needs no baked texture to read as the same tree.
    /// Proportions follow the rule layer's placeholder volumes (ScatterItem.VolumeL), like the near meshes do.
    /// Each shape is unit height (or unit width for boulders), standing on y = 0, +Y up.
    /// PA-20: Clash Royale sculptural stepped silhouettes (ridges, spires, canopies), Wave 16–17 crease alignment
    /// (FacetCos = 0.65f), and top-ridge warm sunlit vertex highlights (0 extra Shader Pass / VRAM).
    /// Note: This class appends geometry into caller-owned buffers; runtime Mesh.UploadMeshData(true) is applied by
    /// the caller when finalizing the merged Unity Mesh.
    /// Pre: main thread not required; shapes are built once. Post: pure. Side effects: none after type initialisation.
    /// </remarks>
    public static class FarSceneryMeshes
    {
        private sealed class Template
        {
            public readonly List<Vector3> Positions = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            // 0 = accent (trunk, stalk); otherwise body, blended toward the top colour by this share (1..255 → 0..1).
            public readonly List<byte> Paint = new List<byte>();
            public readonly List<int> Triangles = new List<int>();
        }


        private const int Sides = 5;
        private const int VariantCount = 4;
        // Aligned with Wave 16–17 Clash Royale crease threshold (~49.5°): smooth sculpted blobs vs crisp stepped ridges.
        private const float FacetCos = 0.65f;
        private static readonly Template[][] Variants = BuildAllVariants();
        private static readonly Template[] Templates = Variants[0];

        // Variants deform positions and normals but share the same paint order. Zero marks wood.
        internal static IReadOnlyList<byte> CrownPaint(FarShape shape) =>
            shape is FarShape.Broadleaf or FarShape.Umbrella or FarShape.Willow
                ? Templates[(int)shape].Paint : null;


        /// <summary>Number of vertices <see cref="Append"/> adds for <paramref name="shape"/>.</summary>
        /// <remarks>Pre: shape is not None. Post: &gt; 0. Side effects: none.</remarks>
        public static int VertexCount(FarShape shape)
        {
            Contract.Requires(shape > FarShape.None && (int)shape < Templates.Length, "shape must be a drawable far shape");
            return Templates[(int)shape].Positions.Count;
        }


        /// <summary>Appends one item's silhouette to mesh buffers.</summary>
        /// <remarks>
        /// Pre: shape is not None; all lists non-null and (the four vertex lists) of equal length; scale components &gt; 0.
        /// Post: VertexCount(shape) vertices appended to each vertex list, their triangles to triangles; every new
        ///       anchor equals origin (the point the far layer's shader shrinks the item toward); colours are accent on
        ///       the trunk and body shading into top on upward faces, alpha 255 (ToonScenery: no accent mask).
        /// Side effects: mutates the lists.
        /// </remarks>
        public static void Append(FarShape shape, List<Vector3> vertices, List<Vector3> normals, List<Color32> colors,
            List<Vector3> anchors, List<int> triangles, Vector3 origin, Quaternion rotation, Vector3 scale, Color body,
            Color accent, Color top, uint variantHash = 0u)
        {
            Contract.Requires(shape > FarShape.None && (int)shape < Templates.Length, "shape must be a drawable far shape");
            Contract.Requires(vertices != null && normals != null && colors != null && anchors != null && triangles != null,
                "buffers are required");
            Contract.Requires(vertices.Count == normals.Count && vertices.Count == colors.Count && vertices.Count == anchors.Count,
                "vertex buffers must be the same length");
            Contract.Requires(scale.x > 0f && scale.y > 0f && scale.z > 0f, "scale must be positive");
            Template t = Variants[(int)(variantHash % (uint)VariantCount)][(int)shape];
            bool canopy = shape is FarShape.Broadleaf or FarShape.Conifer or FarShape.Cypress
                or FarShape.Umbrella or FarShape.Birch or FarShape.Willow or FarShape.Palm;
            int first = vertices.Count;
            var inverse = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            for (int i = 0; i < t.Positions.Count; i++)
            {
                vertices.Add(origin + rotation * Vector3.Scale(t.Positions[i], scale));
                // Normals transform by the inverse scale, or a squashed crown would be lit like a sphere.
                normals.Add(rotation * Vector3.Scale(t.Normals[i], inverse).normalized);
                byte paint = t.Paint[i];
                Color c = paint == 0 ? accent : Color.Lerp(body, top, paint / 255f);
                // PA-04 + PA-20: Zero-cost atmospheric depth, cool base AO, and Clash top-ridge warm sunlit highlight
                float hNorm = Mathf.Clamp01(t.Positions[i].y);
                float baseAo = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.34f, hNorm));
                Color coolShadow = new Color(c.r * 0.74f, c.g * 0.80f, Mathf.Min(1f, c.b * 0.93f + 0.04f), 1f);
                c = Color.Lerp(coolShadow, c, baseAo);
                float ny = t.Normals[i].y;
                if (ny > 0.1f)
                {
                    float sunLift = Mathf.Clamp01((ny - 0.1f) / 0.9f) * (0.14f + 0.10f * hNorm);
                    c = Color.Lerp(c, new Color(Mathf.Min(1f, c.r * 1.14f + 0.05f), Mathf.Min(1f, c.g * 1.12f + 0.04f), Mathf.Min(1f, c.b * 1.04f + 0.01f), 1f), sunLift);
                    // Top-ridge warm sunlight rim boost aligned with FacetCos (0.65f) for distant ridge/spire/canopy pop
                    float ridgeMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, FacetCos, ny)) *
                                      Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.92f, hNorm));
                    if (ridgeMask > 0f)
                    {
                        float ridgeBoost = ridgeMask * 0.26f;
                        c = Color.Lerp(c, new Color(
                            Mathf.Min(1f, c.r * 1.22f + 0.09f),
                            Mathf.Min(1f, c.g * 1.16f + 0.06f),
                            Mathf.Min(1f, c.b * 1.02f + 0.01f), 1f), ridgeBoost);
                    }
                }
                else if (ny < -0.1f)
                {
                    float underShade = Mathf.Clamp01((-ny - 0.1f) / 0.9f) * 0.24f;
                    c = Color.Lerp(c, new Color(c.r * 0.72f, c.g * 0.78f, Mathf.Min(1f, c.b * 0.95f + 0.05f), 1f), underShade);
                }
                // Bake a cool lower tier and a warm crown into the existing vertex colours.
                if (canopy && paint != 0)
                {
                    // Paint resets at overlapping skirts, keeping a shadow seam between boughs.
                    float tier = Mathf.Clamp01((hNorm - 0.44f) * 1.25f + ny * 0.24f + paint / 640f);
                    c.r *= 0.62f + 0.61f * tier;
                    c.g *= 0.72f + 0.41f * tier;
                    c.b += 0.052f * (1f - tier);
                    // Leave headroom for the sky wash that follows toon lighting on the far layer.
                    if (shape is FarShape.Broadleaf or FarShape.Umbrella or FarShape.Birch)
                        c *= 0.54f + 0.16f * tier;
                }
                c.a = 1f;
                colors.Add(c);
                anchors.Add(origin);
            }


            foreach (int index in t.Triangles)
            {
                triangles.Add(first + index);
            }
        }


        private static Template[][] BuildAllVariants()
        {
            var allVariants = new Template[VariantCount][];
            allVariants[0] = BuildTemplates();
            for (int v = 1; v < VariantCount; v++)
            {
                var set = new Template[allVariants[0].Length];
                for (int s = 0; s < set.Length; s++)
                {
                    var shape = (FarShape)s;
                    Template source = shape is FarShape.Broadleaf or FarShape.Umbrella
                        ? BranchedCrown(shape, v) : allVariants[0][s];
                    set[s] = PerturbTemplate(source, shape, v);
                }
                allVariants[v] = set;
            }
            return allVariants;
        }

        // Same-topology deterministic perturbation so VertexCount(shape) stays invariant across variants.
        private static Template PerturbTemplate(Template src, FarShape shape, int variant)
        {
            var dst = new Template();
            dst.Triangles.AddRange(src.Triangles);
            dst.Paint.AddRange(src.Paint);
            float seedA = variant * 2.13f + (int)shape * 1.37f;
            float leanX = Mathf.Sin(seedA) * (shape is FarShape.Boulder or FarShape.Column or FarShape.Mushroom ? 0.03f : 0.07f);
            float leanZ = Mathf.Cos(seedA * 1.3f) * (shape is FarShape.Boulder or FarShape.Column or FarShape.Mushroom ? 0.03f : 0.07f);
            float sx = 0.88f + 0.22f * (0.5f + 0.5f * Mathf.Sin(seedA * 0.9f));
            float sz = 0.88f + 0.22f * (0.5f + 0.5f * Mathf.Cos(seedA * 1.1f));
            float sy = 0.94f + 0.06f * Mathf.Sin(seedA * 1.7f);
            float invX = 1f / sx, invY = 1f / sy, invZ = 1f / sz;
            bool bareOrSnag = shape is FarShape.Snag or FarShape.BareBroadleaf or FarShape.BareBirch or FarShape.BareWillow;
            bool willow = shape is FarShape.Willow or FarShape.BareWillow;
            // A full crown needs less shear to keep its shoulder highlights continuous.
            float sweep = shape == FarShape.BareWillow ? 0.27f : 0.10f;
            float sweepX = sweep * Mathf.Cos(seedA);
            float sweepZ = sweep * Mathf.Sin(seedA);

            for (int i = 0; i < src.Positions.Count; i++)
            {
                Vector3 p = src.Positions[i];
                Vector3 n = src.Normals[i];
                float h = Mathf.Clamp01(p.y);
                if (!bareOrSnag)
                {
                    float sway = h * h;
                    float radial = Mathf.Sqrt(p.x * p.x + p.z * p.z);
                    float ang = Mathf.Atan2(p.z, p.x);
                    float wobble = 1f + 0.12f * Mathf.Sin(ang * 3f + seedA + h * 4f);
                    if (radial > 0.09f)
                    {
                        p.x *= sx * wobble;
                        p.z *= sz * wobble;
                    }
                    else
                    {
                        p.x *= sx;
                        p.z *= sz;
                    }
                    p.x += leanX * sway;
                    p.z += leanZ * sway;
                    p.y *= sy;
                    n = new Vector3(n.x * invX, n.y * invY, n.z * invZ).normalized;
                }
                else
                {
                    p.x = p.x * (0.94f + 0.12f * Mathf.Sin(seedA)) + leanX * 0.45f * h;
                    p.z = p.z * (0.94f + 0.12f * Mathf.Cos(seedA)) + leanZ * 0.45f * h;
                    p.y *= 0.96f + 0.04f * Mathf.Cos(seedA * 1.4f);
                }

                if (willow)
                {
                    // Tilt the arch and stretch its raised side, keeping the trunk base fixed.
                    float stretch = 1f + p.x * sweepX + p.z * sweepZ;
                    // Inverse transpose of the stretch followed by the horizontal shear.
                    n.y /= stretch;
                    n.x -= sweepX * p.y * n.y;
                    n.z -= sweepZ * p.y * n.y;
                    p.y *= stretch;
                    p.x += sweepX * p.y;
                    p.z += sweepZ * p.y;
                    n.y -= sweepX * n.x + sweepZ * n.z;
                    n.Normalize();
                }
                dst.Positions.Add(p);
                dst.Normals.Add(n);
            }

            return dst;
        }

        // Keep the three lobes in paint order, but change which boughs share the skyline.
        private static Template BranchedCrown(FarShape shape, int variant)
        {
            bool umbrella = shape == FarShape.Umbrella;
            var tree = new Template();
            Prism(tree, 0.075f, umbrella ? 0.05f : 0.047f, 0f, umbrella ? 0.8f : 0.58f, 0, sides: 3);
            float lift = umbrella ? 0.15f : 0f;
            switch (variant)
            {
                case 1: // Twin leaders with a low rear bough.
                    CrownLobe(tree, 0.167f, -0.041f, 0.208f, 0.39f + lift, 1f, 0.61f);
                    CrownLobe(tree, -0.169f, 0.026f, 0.217f, 0.37f + lift, 0.967f, 2.4f);
                    CrownLobe(tree, -0.031f, -0.145f, 0.19f, 0.29f + lift, 0.68f + lift, 4.1f);
                    break;
                case 2: // A narrow leader above two staggered shoulders.
                    CrownLobe(tree, -0.035f, 0.048f, 0.193f, 0.41f + lift, 1f, 1.13f);
                    CrownLobe(tree, 0.148f, -0.065f, 0.178f, 0.31f + lift, 0.735f + lift, 3.1f);
                    CrownLobe(tree, -0.122f, -0.109f, 0.182f, 0.21f + lift, 0.556f + lift, 5.2f);
                    break;
                default: // Windswept crown with an extended trailing limb.
                    CrownLobe(tree, 0.115f, 0.032f, 0.236f, 0.43f + lift, 1f, 0.83f);
                    CrownLobe(tree, -0.063f, -0.147f, 0.228f, 0.38f + lift, 0.89f, 1.56f);
                    CrownLobe(tree, 0.256f, 0.131f, 0.211f, 0.31f + lift, 0.71f + lift, 3.8f);
                    break;
            }
            FitCrown(tree, umbrella ? 1.25f : 1.34f, 1f);
            return tree;
        }

        private static Template[] BuildTemplates()
        {
            var all = new Template[(int)FarShape.Willow + 1];

            var cypress = new Template();
            Prism(cypress, 0.046f, 0.032f, 0f, 0.32f, 0);
            ScallopedTier(cypress, 0.13f, 0.095f, 0.21f, 0.56f, 0f, 0.16f, 24, 114);
            ScallopedTier(cypress, 0.134f, 0.068f, 0.43f, 0.82f, Mathf.PI / 6f, 0.17f, 62, 178);
            ScallopedTier(cypress, 0.096f, 0f, 0.70f, 1f, Mathf.PI / 3f, 0.14f, 116, 234);
            all[(int)FarShape.Cypress] = cypress;

            var birch = new Template();
            Prism(birch, 0.042f, 0.024f, 0f, 0.62f, 0);
            ScallopedTier(birch, 0.175f, 0.11f, 0.42f, 0.63f, 0f, 0.18f, 40, 95);
            ScallopedTier(birch, 0.155f, 0.085f, 0.61f, 0.84f, Mathf.PI / 6f, 0.19f, 78, 165,
                new Vector3(-0.023f, 0f, 0.014f));
            ScallopedTier(birch, 0.11f, 0f, 0.81f, 1.00f, 0.5f * Mathf.PI / 6f, 0.18f, 138, 225,
                new Vector3(-0.068f, 0f, 0.022f));
            ScallopedTier(birch, 0.133f, 0f, 0.54f, 0.77f, 0.32f, 0.16f, 54, 191,
                new Vector3(0.084f, 0f, -0.029f));
            ScallopedTier(birch, 0.145f, 0f, 0.28f, 0.57f, 0.22f, 0.18f, 16, 124,
                new Vector3(0.076f, 0f, 0.021f));
            all[(int)FarShape.Birch] = birch;

            // Leave sky between the drooping fronds instead of capping the whole trunk.
            var palm = new Template();
            Prism(palm, 0.055f, 0.034f, 0f, 0.94f, 0);
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI * 2f / 9f;
                var ray = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var side = new Vector3(-ray.z, 0f, ray.x) * 0.091f;
                Vector3 shoulder = ray * 0.22f + new Vector3(0, 0.96f, 0);
                int first = palm.Positions.Count;
                palm.Positions.Add(new Vector3(0, 0.99f, 0));
                palm.Positions.Add(shoulder - side);
                palm.Positions.Add(shoulder + side);
                palm.Positions.Add(ray * (i % 2 == 0 ? 0.46f : 0.37f) + new Vector3(0, 0.69f + i % 3 * 0.07f, 0));
                palm.Triangles.AddRange(new[] { first, first + 2, first + 1, first + 1, first + 2, first + 3 });
                palm.Paint.AddRange(new byte[] { 182, 100, 142, 44 });
                for (int j = 0; j < 4; j++)
                    palm.Normals.Add((ray * (j == 3 ? 1.5f : 0.25f) + new Vector3(0, 1, 0)).normalized);
            }
            all[(int)FarShape.Palm] = palm;


            // Sturdy trunk + three jagged scalloped spruce skirts (41 tris total <= 60).
            var conifer = new Template();
            Prism(conifer, 0.075f, 0.055f, 0f, 0.28f, 0);
            ScallopedTier(conifer, 0.34f, 0.10f, 0.20f, 0.54f, 0f, 0.22f, 35, 90);
            ScallopedTier(conifer, 0.27f, 0.055f, 0.47f, 0.78f, Mathf.PI / 6f, 0.24f, 95, 155);
            ScallopedTier(conifer, 0.18f, 0f, 0.71f, 1f, 0.5f * Mathf.PI / 6f, 0.22f, 175, 235);
            all[(int)FarShape.Conifer] = conifer;


            // Three overlapping boughs share a trunk. Offset the high points across both axes.
            var broadleaf = new Template();
            Prism(broadleaf, 0.075f, 0.047f, 0f, 0.58f, 0, sides: 3);
            CrownLobe(broadleaf, 0.103f, -0.068f, 0.229f, 0.48f, 1f, 0.32f);
            CrownLobe(broadleaf, -0.127f, 0.012f, 0.242f, 0.34f, 0.828f, 1.87f);
            CrownLobe(broadleaf, 0.061f, 0.166f, 0.201f, 0.24f, 0.675f, 3.6f);
            all[(int)FarShape.Broadleaf] = broadleaf;

            // Offset the two fans above the hanging curtains so the willow reads against the sky.
            var willow = new Template();
            Prism(willow, 0.079f, 0.05f, 0f, 0.59f, 0);
            CrownLobe(willow, 0.117f, -0.041f, 0.345f, 0.43f, 0.94f, 0.28f);
            CrownLobe(willow, -0.147f, 0.052f, 0.328f, 0.36f, 0.79f, 1.61f);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * (Mathf.PI / 4f);
                var ray = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var side = new Vector3(-ray.z, 0f, ray.x);
                Vector3 shoulder = ray * (0.29f + 0.08f * Mathf.Abs(ray.x))
                    + new Vector3(0f, 0.54f + 0.072f * ray.x, 0f);
                int first = willow.Positions.Count;
                willow.Positions.Add(shoulder - side * 0.11f);
                willow.Positions.Add(shoulder + side * 0.11f);
                willow.Positions.Add(ray * 0.46f + new Vector3(0f, 0.14f + 0.12f * (i % 3), 0f));
                willow.Triangles.AddRange(new[] { first, first + 1, first + 2 });
                willow.Normals.AddRange(new[] { ray, ray, ray });
                willow.Paint.AddRange(new byte[] { 87, 68, 24 });
            }
            all[(int)FarShape.Willow] = willow;


            // A higher, wider canopy keeps the umbrella profile distinct.
            var umbrella = new Template();
            Prism(umbrella, 0.075f, 0.05f, 0f, 0.8f, 0, sides: 3);
            CrownLobe(umbrella, 0.166f, -0.115f, 0.277f, 0.56f, 1f, 0.15f);
            CrownLobe(umbrella, -0.203f, 0.012f, 0.296f, 0.47f, 0.835f, 1.82f);
            CrownLobe(umbrella, 0.077f, 0.219f, 0.245f, 0.39f, 0.731f, 3.62f);
            all[(int)FarShape.Umbrella] = umbrella;


            // Chunky two-step weathered snag silhouette (paint = 0 preserves accent/wood colour).
            var snag = new Template();
            Prism(snag, 0.065f, 0.038f, 0f, 0.58f, 0);
            Prism(snag, 0.038f, 0.018f, 0.58f, 0.87f, 0);
            Prism(snag, 0.032f, 0f, 0.39f, 0.55f, 0, new Vector3(0.24f, 0, 0.08f));
            Prism(snag, 0.028f, 0f, 0.52f, 0.72f, 0, new Vector3(-0.19f, 0, 0.14f));
            Prism(snag, 0.025f, 0f, 0.62f, 0.77f, 0, new Vector3(-0.03f, 0, -0.21f));
            all[(int)FarShape.Snag] = snag;


            // Flared stalk base + chunky stalk + terraced mushroom cap.
            var mushroom = new Template();
            Prism(mushroom, 0.11f, 0.075f, 0f, 0.28f, 0);
            Prism(mushroom, 0.075f, 0.068f, 0.26f, 0.74f, 0);
            Ellipsoid(mushroom, 0.8f, 0.38f, 0.16f, 0.38f, 0.09f);
            all[(int)FarShape.Mushroom] = mushroom;


            // Grounded pedestal + sturdy column shaft + 1-step beveled crown collar + sunlit apex.
            var column = new Template();
            Prism(column, 0.18f, 0.145f, 0f, 0.22f, 20);
            Prism(column, 0.145f, 0.125f, 0.22f, 0.88f, 45);
            Prism(column, 0.14f, 0.105f, 0.88f, 0.96f, 140);
            Prism(column, 0.105f, 0f, 0.96f, 1f, 225);
            all[(int)FarShape.Column] = column;


            // Three-tier chunky stepped rock spire / distant mountain ridge peak.
            var spire = new Template();
            Prism(spire, 0.28f, 0.18f, 0f, 0.36f, 20);
            Prism(spire, 0.20f, 0.095f, 0.34f, 0.78f, 75);
            Prism(spire, 0.11f, 0f, 0.76f, 1f, 215);
            all[(int)FarShape.Spire] = spire;


            // Sculpted ridge boulder with terraced shoulders and a stepped upper crest.
            var boulder = new Template();
            Ellipsoid(boulder, 0.22f, 0.52f, 0.34f, 0.44f, 0.11f);
            Prism(boulder, 0.32f, 0f, 0.44f, 0.57f, 205);
            all[(int)FarShape.Boulder] = boulder;


            // Grounded crystal plinth + flared chunky crystal prism + crisp sunlit pyramid apex.
            var crystal = new Template();
            Prism(crystal, 0.12f, 0.105f, 0f, 0.18f, 40);
            Prism(crystal, 0.105f, 0.165f, 0.18f, 0.70f, 85);
            Prism(crystal, 0.165f, 0f, 0.70f, 1f, 245);
            all[(int)FarShape.Crystal] = crystal;
            // Fit the mean near-variant footprint before age and health scale both LODs.
            FitCrown(broadleaf, 1.34f, 1f);
            FitCrown(umbrella, 1.03f, 1f);
            FitCrown(conifer, 1.28f, 1f);
            FitCrown(cypress, 1.42f, 1f);
            FitCrown(birch, 1.24f, 1f);
            FitCrown(palm, 1f, 0.88f);

            // V11: Species-distinct bare winter skeletons (paint = 0 preserves bark color per species).
            var bareBroadleaf = new Template();
            Prism(bareBroadleaf, 0.072f, 0.046f, 0f, 0.56f, 0);
            Prism(bareBroadleaf, 0.040f, 0.012f, 0.48f, 0.94f, 0, new Vector3(0.28f, 0f, 0.14f));
            Prism(bareBroadleaf, 0.038f, 0.012f, 0.52f, 0.96f, 0, new Vector3(-0.26f, 0f, 0.16f));
            Prism(bareBroadleaf, 0.036f, 0.012f, 0.46f, 0.90f, 0, new Vector3(0.08f, 0f, -0.30f));
            Prism(bareBroadleaf, 0.034f, 0.010f, 0.54f, 0.98f, 0, new Vector3(-0.18f, 0f, -0.22f));
            // Low spreading limbs break up the upright winter forks at silhouette scale.
            Prism(bareBroadleaf, 0.046f, 0f, 0.36f, 0.65f, 0, new Vector3(-0.37f, 0f, 0.08f));
            Prism(bareBroadleaf, 0.043f, 0f, 0.41f, 0.73f, 0, new Vector3(0.27f, 0f, -0.26f));
            all[(int)FarShape.BareBroadleaf] = bareBroadleaf;

            var bareBirch = new Template();
            Prism(bareBirch, 0.044f, 0.020f, 0f, 0.96f, 0);
            Prism(bareBirch, 0.022f, 0.008f, 0.46f, 0.86f, 0, new Vector3(0.14f, 0f, 0.05f));
            Prism(bareBirch, 0.020f, 0.008f, 0.54f, 0.92f, 0, new Vector3(-0.12f, 0f, 0.08f));
            Prism(bareBirch, 0.018f, 0.006f, 0.62f, 0.94f, 0, new Vector3(-0.02f, 0f, -0.13f));
            Prism(bareBirch, 0.027f, 0f, 0.34f, 0.61f, 0, new Vector3(0.17f, 0f, -0.09f));
            Prism(bareBirch, 0.024f, 0f, 0.41f, 0.69f, 0, new Vector3(-0.13f, 0f, 0.14f));
            all[(int)FarShape.BareBirch] = bareBirch;

            var bareWillow = new Template();
            Prism(bareWillow, 0.078f, 0.054f, 0f, 0.52f, 0);
            // Four double-sided profiles plus trunk fit in 58 triangles.
            for (int i = 0; i < 4; i++)
            {
                float angle = i * Mathf.PI * 0.5f;
                var ray = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var normal = new Vector3(-ray.z, 0f, ray.x);
                var start = new Vector3(0f, 0.36f, 0f);
                var shoulder = ray * 0.41f + new Vector3(0f, 0.56f, 0f);
                var tip = ray * 0.42f + new Vector3(0f, 0.16f + i * 0.04f, 0f);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    int first = bareWillow.Positions.Count;
                    void Ring(float t, Vector3 width)
                    {
                        Vector3 centre = SceneryMeshes.WillowArch(start, shoulder, 0.345f, t);
                        bareWillow.Positions.Add(centre - width * sign);
                        bareWillow.Positions.Add(centre + width * sign);
                    }

                    bareWillow.Positions.Add(start);
                    Ring(0.30f, ray * 0.030f - new Vector3(0f, 0.016f, 0f));
                    Ring(0.56f, new Vector3(0f, -0.024f, 0f));
                    Ring(0.82f, -ray * 0.015f - new Vector3(0f, 0.012f, 0f));
                    bareWillow.Positions.Add(tip);
                    for (int j = first; j < first + 8; j++)
                    {
                        bareWillow.Normals.Add(normal * sign);
                        bareWillow.Paint.Add(0);
                    }
                    // Alternate winding across the strip, tapering both ends to a single point.
                    for (int j = 0; j < 6; j++)
                    {
                        bareWillow.Triangles.Add(first + j + 1 - j % 2);
                        bareWillow.Triangles.Add(first + j + j % 2);
                        bareWillow.Triangles.Add(first + j + 2);
                    }
                }
            }
            all[(int)FarShape.BareWillow] = bareWillow;
            return all;
        }

        private static void FitCrown(Template tree, float width, float height)
        {
            var scale = new Vector3(width, height, width);
            var inverse = new Vector3(1f / width, 1f / height, 1f / width);
            for (int i = 0; i < tree.Positions.Count; i++)
            {
                tree.Positions[i] = Vector3.Scale(tree.Positions[i], scale);
                tree.Normals[i] = Vector3.Scale(tree.Normals[i], inverse).normalized;
            }
        }


        // Shared shoulder vertices blend the lighting across faces. Stagger the rings so
        // neither the hem nor the sunlit shoulder forms a horizontal band at grazing angles.
        private static void CrownLobe(Template t, float x, float z, float radius, float bottom, float top, float phase)
        {
            // A half-step between rings breaks the radial creases without adding a third ring.
            // Three 18-triangle lobes leave six triangles for the trunk.
            const int sectors = 6;
            const float step = 2f * Mathf.PI / sectors;
            int tip = t.Positions.Count;
            t.Positions.Add(new Vector3(x, top, z));
            t.Normals.Add(Vector3.up);
            t.Paint.Add(187);
            for (int i = 0; i < sectors; i++)
            {
                float a = phase + i * step;
                float b = a + 0.5f * step;
                var upper = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b));
                var ray = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float wave = Mathf.Sin(2f * a + phase);
                int rim = tip + 1 + i * 2;
                int next = tip + 1 + ((i + 1) % sectors) * 2;
                float y = Mathf.Lerp(bottom, top, 0.12f + wave * 0.12f);
                t.Positions.Add(new Vector3(x, y, z) + ray * (radius * (0.96f - wave * 0.08f)));
                t.Normals.Add((ray - Vector3.up * 0.24f).normalized);
                t.Paint.Add(26);
                float roll = Mathf.Sin(2f * b + phase);
                float shoulder = Mathf.Lerp(bottom, top, 0.73f - roll * 0.12f);
                t.Positions.Add(new Vector3(x, shoulder, z) + upper * (radius * (0.69f + roll * 0.06f)));
                t.Normals.Add((upper + Vector3.up * 1.14f).normalized);
                t.Paint.Add((byte)(144 - roll * 28));
                t.Triangles.AddRange(new[] { rim, rim + 1, next, next, rim + 1, next + 1, rim + 1, tip, next + 1 });
            }
        }

        // Axis-centered open frustum/cone with alternating radial lobes so crowns stay scalloped and outward-facing.
        private static void ScallopedTier(Template t, float r0, float r1, float y0, float y1, float phase,
            float lobeAmp, byte paintLow, byte paintHigh, Vector3 offset = default)
        {
            const int sides = 6;
            for (int s = 0; s < sides; s++)
            {
                float a0 = phase + s * Mathf.PI * 2f / sides;
                float a1 = phase + (s + 1) * Mathf.PI * 2f / sides;
                float k0 = (s & 1) == 0 ? 1f + lobeAmp : 1f - lobeAmp;
                float k1 = (s & 1) == 0 ? 1f - lobeAmp : 1f + lobeAmp;
                float yj0 = (s & 1) == 0 ? 0f : -0.08f * (y1 - y0);
                float yj1 = (s & 1) == 0 ? -0.08f * (y1 - y0) : 0f;
                var d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                var d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Vector3 b0 = offset + d0 * (r0 * k0) + Vector3.up * (y0 + yj0);
                Vector3 b1 = offset + d1 * (r0 * k1) + Vector3.up * (y0 + yj1);
                Vector3 c0 = offset + d0 * (r1 * k0) + Vector3.up * y1;
                Vector3 c1 = offset + d1 * (r1 * k1) + Vector3.up * y1;
                Vector3 normal = Vector3.Cross(c0 - b0, b1 - b0).normalized;
                if (r1 == 0f) normal = (normal + Vector3.up * 0.45f).normalized;
                int first = t.Positions.Count;
                t.Positions.Add(b0);
                t.Positions.Add(b1);
                t.Positions.Add(c0);
                t.Triangles.Add(first);
                t.Triangles.Add(first + 2);
                t.Triangles.Add(first + 1);
                t.Normals.Add(normal); t.Paint.Add(paintLow);
                t.Normals.Add(normal); t.Paint.Add(paintLow);
                t.Normals.Add(normal); t.Paint.Add(paintHigh);
                if (r1 > 0f)
                {
                    t.Positions.Add(c1);
                    t.Triangles.Add(first + 1);
                    t.Triangles.Add(first + 2);
                    t.Triangles.Add(first + 3);
                    t.Normals.Add(normal); t.Paint.Add(paintHigh);
                }
            }
        }

        // Open frustum (a cone when r1 == 0) with flat-shaded sides: a facet per side keeps the silhouette crisp.
        private static void Prism(Template t, float r0, float r1, float y0, float y1, byte paint, Vector3 offset = default, int sides = Sides)
        {
            for (int s = 0; s < sides; s++)
            {
                float a0 = s * Mathf.PI * 2f / sides;
                float a1 = (s + 1) * Mathf.PI * 2f / sides;
                var d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                var d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Vector3 b0 = d0 * r0 + Vector3.up * y0;
                Vector3 b1 = d1 * r0 + Vector3.up * y0;
                Vector3 c0 = d0 * r1 + Vector3.up * y1 + offset;
                Vector3 c1 = d1 * r1 + Vector3.up * y1 + offset;
                Vector3 normal = Vector3.Cross(c0 - b0, b1 - b0).normalized;
                int first = t.Positions.Count;
                t.Positions.Add(b0);
                t.Positions.Add(b1);
                t.Positions.Add(c0);
                t.Triangles.Add(first);
                t.Triangles.Add(first + 2);
                t.Triangles.Add(first + 1);
                int corners = 3;
                if (r1 > 0f)
                {
                    t.Positions.Add(c1);
                    t.Triangles.Add(first + 1);
                    t.Triangles.Add(first + 2);
                    t.Triangles.Add(first + 3);
                    corners = 4;
                }


                for (int k = 0; k < corners; k++)
                {
                    t.Normals.Add(normal);
                    t.Paint.Add(paint);
                }
            }
        }


        // Octahedron subdivided once (18 vertices, 32 triangles) with subtle Clash sculptural upper-crown terracing.
        private static void Ellipsoid(Template t, float centreY, float rx, float ry, float rz, float terrace = 0.08f)
        {
            var unit = new List<Vector3>
            {
                Vector3.up, Vector3.down, Vector3.right, Vector3.forward, Vector3.left, Vector3.back,
            };
            var faces = new List<int>();
            var midpoints = new Dictionary<(int, int), int>();


            int Mid(int a, int b)
            {
                (int, int) key = a < b ? (a, b) : (b, a);
                if (!midpoints.TryGetValue(key, out int m))
                {
                    m = unit.Count;
                    unit.Add((unit[a] + unit[b]).normalized);
                    midpoints[key] = m;
                }


                return m;
            }


            for (int s = 0; s < 4; s++)
            {
                int a = 2 + s;
                int b = 2 + (s + 1) % 4;
                foreach ((int p, int q, int r) in new[] { (0, b, a), (1, a, b) })
                {
                    int pq = Mid(p, q), qr = Mid(q, r), rp = Mid(r, p);
                    faces.AddRange(new[] { p, pq, rp, q, qr, pq, r, rp, qr, pq, qr, rp });
                }
            }


            int first = t.Positions.Count;
            foreach (Vector3 u in unit)
            {
                // Chunky Clash crown plateau: widen upper shoulder ring and gently flatten top cap for crisp sunlight catch.
                float radialScale = 1f;
                float yScale = 1f;
                if (u.y > 0.5f && u.y < 0.95f)
                {
                    radialScale = 1f + terrace;
                }
                else if (u.y >= 0.95f)
                {
                    yScale = 1f - terrace * 0.45f;
                }
                else if (Mathf.Abs(u.y) < 0.1f)
                {
                    // Subtle alternating sculptural faceting around the equator without adding vertices.
                    radialScale = Mathf.Abs(u.x) > 0.9f || Mathf.Abs(u.z) > 0.9f ? 1f + terrace * 0.35f : 1f - terrace * 0.25f;
                }


                t.Positions.Add(new Vector3(u.x * rx * radialScale, centreY + u.y * ry * yScale, u.z * rz * radialScale));
                Vector3 n = new Vector3(u.x / rx, u.y / ry, u.z / rz).normalized;
                // Lift upper-shoulder normals toward +Y above FacetCos so the terraced crown catches warm ridge sunlight.
                if (u.y > 0.5f && n.y < FacetCos)
                {
                    n = Vector3.Lerp(n, Vector3.up, 0.35f).normalized;
                }


                t.Normals.Add(n);
                // Sunlit top tone on upward faces, as the near meshes' accent mask does; never 0 (that means trunk).
                float topShare = Mathf.Clamp01(u.y);
                if (u.y > 0.5f)
                {
                    topShare = Mathf.Clamp01(topShare * 1.15f);
                }


                t.Paint.Add((byte)(1 + Mathf.RoundToInt(topShare * 175f)));
            }


            foreach (int index in faces)
            {
                t.Triangles.Add(first + index);
            }
        }
    }
}
