using System;
using Cosmimera.Core.Random;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public static partial class NpcMeshes
    {
        // ---- geometry ------------------------------------------------------------------------------------------

        private readonly struct Ring
        {
            public readonly float3 Centre;
            public readonly float Rx, Rz;
            public readonly Color Tone;

            // How far the ring drops at its sides (±X) below the centre: a poncho's hem hangs lower over the arms.
            public readonly float Dip;

            public Ring(float3 centre, float rx, float rz, Color tone, float dip = 0f)
            {
                Centre = centre;
                Rx = rx;
                Rz = rz;
                Tone = tone;
                Dip = dip;
            }
        }

        // Same bounded normal as ArchitectureMeshes.Gauss: no log or sqrt whose last bit could differ between clients.
        private static float Gauss(ref Pcg32 rng) =>
            (rng.NextFloat() + rng.NextFloat() + rng.NextFloat() + rng.NextFloat() - 2f) * 1.7320508f;

        private static Color Hex(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);

        private static Color Shade(Color c, float f) => new Color(c.r * f, c.g * f, c.b * f, 1f);

        private static float Value(Color c) => math.max(c.r, math.max(c.g, c.b));

        // Hue rotation and saturation in HSV keep a dye recognisable; an RGB multiply would grey or clip it.
        private static Color Retint(Color c, float hueShift, float satScale, float valueShift)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            Color o = Color.HSVToRGB(math.frac(h + hueShift + 1f), math.saturate(s * satScale), math.saturate(v * (1f + valueShift)));
            o.a = 1f;
            return o;
        }

        // Temporary UV1 construction tags consumed by ResidentStride and stripped before returning the mesh.
        internal const int ZoneDefault = 0;
        // Leg tags are consumed by ResidentStride (±1 = leg, ±2 = foot); PA-25 RaceArt tags calf fins with them.
        internal const int ZoneLegL = -1;
        internal const int ZoneLegR = 1;
        internal const int ZoneArmL = -3;
        internal const int ZoneArmR = 3;
        internal const int ZoneHandL = -4;
        internal const int ZoneHandR = 4;
        internal const int ZoneSpine = 5;
        internal const int ZoneHead = 10;

        /// <summary>One sub-mesh under construction; every face is wound by the direction it must look.</summary>
        private sealed class Fig
        {
            public readonly SceneryMeshes.Part Part = new SceneryMeshes.Part();

            internal int Leg;
            internal int Zone;
            internal float ClothHipWidth;

            internal float2 CurrentTag()
            {
                if (ClothHipWidth > 0f) return new float2(0f, 0.7f);
                int tag = Leg != 0 ? Leg : Zone;
                return new float2(tag, 1f);
            }

            private int V(float3 p, Color c)
            {
                c.a = 1f;
                float side = ClothHipWidth > 0f ? math.clamp(p.x / ClothHipWidth, -1f, 1f) : (Leg != 0 ? Leg : Zone);
                return Part.Add(p, c, new float2(side, ClothHipWidth > 0f ? 0.7f : 1f));
            }

            private void Tri(int a, int b, int c, float3 outward)
            {
                float3 n = math.cross(Part.P[b] - Part.P[a], Part.P[c] - Part.P[a]);
                if (math.lengthsq(n) < 1e-12f)
                {
                    return;
                }

                if (math.dot(n, outward) < 0f)
                {
                    (b, c) = (c, b);
                }

                Part.T.Add(a);
                Part.T.Add(b);
                Part.T.Add(c);
            }

            // A tapered limb between two points, closed at both ends.
            public void Tube(float3 from, float3 to, float r0, float r1, Color c0, Color c1, int sides)
            {
                float3 axis = to - from;
                float length = math.length(axis);
                if (length < 1e-5f)
                {
                    return;
                }

                axis /= length;
                // Six sides meet at exactly the 60° crease limit and shade as flat facets; eight read as one round limb.
                sides = math.max(sides, 8);
                float3 u = math.normalize(math.cross(axis, math.abs(axis.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f)));
                float3 v = math.cross(axis, u);
                int first = Part.P.Count;
                for (int end = 0; end < 2; end++)
                {
                    for (int k = 0; k < sides; k++)
                    {
                        float a = k * math.PI * 2f / sides;
                        float3 radial = u * math.cos(a) + v * math.sin(a);
                        V((end == 0 ? from : to) + radial * (end == 0 ? r0 : r1), end == 0 ? c0 : c1);
                    }
                }

                int capA = V(from, c0), capB = V(to, c1);
                for (int k = 0; k < sides; k++)
                {
                    int n = (k + 1) % sides;
                    float a = (k + 0.5f) * math.PI * 2f / sides;
                    float3 radial = u * math.cos(a) + v * math.sin(a);
                    Tri(first + k, first + n, first + sides + n, radial);
                    Tri(first + k, first + sides + n, first + sides + k, radial);
                    Tri(capA, first + k, first + n, -axis);
                    Tri(capB, first + sides + k, first + sides + n, axis);
                }
            }

            // An ellipsoid; with cut > −1 everything below that latitude (−1..1) is flattened onto it (caps, helmets, soles).
            public void Ball(float3 centre, float3 radii, Color tone, int slices, int stacks, float cut = -1f)
            {
                slices = math.max(slices, 8);
                stacks = math.max(stacks, 5);
                int first = Part.P.Count;
                Color low = Shade(tone, 0.82f), high = Shade(tone, 1.04f);
                for (int i = 0; i <= stacks; i++)
                {
                    float lat = math.PI * (i / (float)stacks - 0.5f);
                    float y = math.max(math.sin(lat), cut), ring = math.cos(lat);
                    for (int k = 0; k < slices; k++)
                    {
                        float a = k * math.PI * 2f / slices;
                        V(centre + new float3(math.cos(a) * ring, y, math.sin(a) * ring) * radii, Color.Lerp(low, high, y * 0.5f + 0.5f));
                    }
                }

                for (int i = 0; i < stacks; i++)
                {
                    for (int k = 0; k < slices; k++)
                    {
                        int n = (k + 1) % slices;
                        int a = first + i * slices + k, b = first + i * slices + n, c = first + (i + 1) * slices + n, d = first + (i + 1) * slices + k;
                        float3 outward = (Part.P[a] + Part.P[b] + Part.P[c] + Part.P[d]) * 0.25f - centre;
                        // The flattened part is a floor facing down, wherever it sits relative to the centre.
                        if (math.sin(math.PI * ((i + 1) / (float)stacks - 0.5f)) <= cut)
                        {
                            outward = new float3(0f, -1f, 0f);
                        }
                        Tri(a, b, c, outward);
                        Tri(a, c, d, outward);
                    }
                }
            }

            // An ellipsoid along three orthogonal half-axes: palms and anything else that must follow a limb.
            public void Ellipsoid(float3 centre, float3 ax, float3 ay, float3 az, Color tone, int slices = 8, int stacks = 5)
            {
                int first = Part.P.Count;
                Color low = Shade(tone, 0.82f), high = Shade(tone, 1.04f);
                for (int i = 0; i <= stacks; i++)
                {
                    float lat = math.PI * (i / (float)stacks - 0.5f);
                    float y = math.sin(lat), ring = math.cos(lat);
                    for (int k = 0; k < slices; k++)
                    {
                        float a = k * math.PI * 2f / slices;
                        V(centre + ax * (math.cos(a) * ring) + ay * y + az * (math.sin(a) * ring), Color.Lerp(low, high, y * 0.5f + 0.5f));
                    }
                }

                for (int i = 0; i < stacks; i++)
                {
                    for (int k = 0; k < slices; k++)
                    {
                        int n = (k + 1) % slices;
                        int a = first + i * slices + k, b = first + i * slices + n, c = first + (i + 1) * slices + n, d = first + (i + 1) * slices + k;
                        float3 outward = (Part.P[a] + Part.P[b] + Part.P[c] + Part.P[d]) * 0.25f - centre;
                        Tri(a, b, c, outward);
                        Tri(a, c, d, outward);
                    }
                }
            }

            // Closed rows of `sides` points (bottom to top, each counter-clockwise seen from above) joined into one surface,
            // closed by a pole at each end. Winding follows the row order, so overhangs (the back of a chin) face out too.
            public void Shell(float3[] points, Color[] rowTones, int rows, int sides, float3 bottom, float3 top, Color bottomTone, Color topTone)
            {
                int first = Part.P.Count;
                bool perVertex = rowTones.Length == rows * sides;
                for (int i = 0; i < rows; i++)
                {
                    for (int k = 0; k < sides; k++)
                    {
                        V(points[i * sides + k], perVertex ? rowTones[i * sides + k] : rowTones[i]);
                    }
                }

                int poleA = V(bottom, bottomTone), poleB = V(top, topTone);
                for (int i = 0; i + 1 < rows; i++)
                {
                    for (int k = 0; k < sides; k++)
                    {
                        int n = (k + 1) % sides;
                        int a = first + i * sides + k, b = first + i * sides + n, c = first + (i + 1) * sides + n, d = first + (i + 1) * sides + k;
                        float3 outward = math.cross(Part.P[d] - Part.P[a], Part.P[b] - Part.P[a]) + math.cross(Part.P[b] - Part.P[c], Part.P[d] - Part.P[c]);
                        Tri(a, b, c, outward);
                        Tri(a, c, d, outward);
                    }
                }

                int topRow = first + (rows - 1) * sides;
                for (int k = 0; k < sides; k++)
                {
                    int n = (k + 1) % sides;
                    Tri(poleA, first + k, first + n, Part.P[first + k] + Part.P[first + n] - 2f * bottom + new float3(0f, -0.5f, 0f) * math.length(Part.P[first + k] - bottom));
                    Tri(poleB, topRow + k, topRow + n, new float3(0f, 1f, 0f));
                }
            }

            // Horizontal elliptical rings joined in order; `open` ends are left without a cap (hems, cuffs, capes).
            public void Loft(Ring[] rings, int sides, bool capBottom, bool capTop, float hemPleat = 0f, float folds = 0f)
            {
                int first = Part.P.Count;
                // Soft folds: a few broad waves that hang from the top ring and deepen toward the hem, the hem itself
                // rising and falling with them. Hard alternating pleats read as a paper cut-out at this density.
                int foldCount = math.max(3, sides / 4);
                // Rings come top-down for skirts and bottom-up for tunics; folds hang from whichever is higher.
                float topY = math.max(rings[0].Centre.y, rings[rings.Length - 1].Centre.y);
                float lowY = math.min(rings[0].Centre.y, rings[rings.Length - 1].Centre.y);
                int hemRow = rings[0].Centre.y <= rings[rings.Length - 1].Centre.y ? 0 : rings.Length - 1;
                for (int row = 0; row < rings.Length; row++)
                {
                    Ring ring = rings[row];
                    float hang = topY - lowY > 1e-4f ? math.saturate((topY - ring.Centre.y) / (topY - lowY)) : 0f;
                    for (int k = 0; k < sides; k++)
                    {
                        float a = k * math.PI * 2f / sides;
                        // Alternate folds open below the waist. Raising the inner stripe at each ridge weaves a chevron.
                        float ridge = (k & 1) == 0 ? hemPleat : 0f;
                        float flare = 1f + ridge * math.saturate(1f - row / 4f);
                        float peak = row == 1 && hemPleat > 0f && (k & 1) == 0
                            ? (rings[2].Centre.y - rings[0].Centre.y) * 0.24f : 0f;
                        float wave = math.sin(a * foldCount + 0.7f);
                        flare *= 1f + folds * wave * hang;
                        peak += row == hemRow ? folds * (ring.Rx + ring.Rz) * 0.35f * math.cos(a * foldCount + 0.7f) : 0f;
                        Color tone = folds > 0f ? Shade(ring.Tone, 1f + 0.13f * wave * hang) : ring.Tone;
                        peak -= ring.Dip * math.cos(a) * math.cos(a);
                        V(ring.Centre + new float3(math.cos(a) * ring.Rx * flare, peak, math.sin(a) * ring.Rz * flare), tone);
                    }
                }

                for (int i = 0; i + 1 < rings.Length; i++)
                {
                    float3 mid = (rings[i].Centre + rings[i + 1].Centre) * 0.5f;
                    for (int k = 0; k < sides; k++)
                    {
                        int n = (k + 1) % sides;
                        int a = first + i * sides + k, b = first + i * sides + n, c = first + (i + 1) * sides + n, d = first + (i + 1) * sides + k;
                        float3 radial = (Part.P[a] + Part.P[b] + Part.P[c] + Part.P[d]) * 0.25f - mid;
                        radial.y = 0f;
                        // A frustum's normal: sideways by its height, and up or down by how much it narrows. The
                        // centroid alone cannot tell a flat brim's top from its underside.
                        float rise = rings[i + 1].Centre.y - rings[i].Centre.y;
                        float narrows = rings[i].Rx + rings[i].Rz - rings[i + 1].Rx - rings[i + 1].Rz;
                        float3 outward = math.normalizesafe(radial) * math.abs(rise) +
                                         new float3(0f, (rise >= 0f ? 0.5f : -0.5f) * narrows, 0f);
                        Tri(a, b, c, outward);
                        Tri(a, c, d, outward);
                        if (!capBottom && i == 0 || !capTop && i + 2 == rings.Length)
                        {
                            // An open hem shows its inside: the lining is the same cloth, facing the other way.
                            Tri(a, b, c, -outward);
                            Tri(a, c, d, -outward);
                        }
                    }
                }

                for (int end = 0; end < 2; end++)
                {
                    if (end == 0 ? !capBottom : !capTop)
                    {
                        continue;
                    }

                    Ring ring = rings[end == 0 ? 0 : rings.Length - 1];
                    int centre = V(ring.Centre, ring.Tone), row = first + (end == 0 ? 0 : (rings.Length - 1) * sides);
                    for (int k = 0; k < sides; k++)
                    {
                        Tri(centre, row + k, row + (k + 1) % sides, new float3(0f, end == 0 ? -1f : 1f, 0f));
                    }
                }
            }

            // A flat torus lying level: belts, bands, halos, collars. rz defaults to a circle.
            public void Hoop(float3 centre, float radius, float thick, Color tone, float rz = -1f)
            {
                const int Sides = 10;
                rz = rz < 0f ? radius : rz;
                int first = Part.P.Count;
                for (int k = 0; k < Sides; k++)
                {
                    float a = k * math.PI * 2f / Sides;
                    var radial = new float3(math.cos(a), 0f, math.sin(a));
                    float3 p = centre + new float3(radial.x * radius, 0f, radial.z * rz);
                    V(p + radial * thick, tone);
                    V(p + new float3(0f, thick, 0f), Shade(tone, 1.06f));
                    V(p - radial * thick, Shade(tone, 0.78f));
                    V(p - new float3(0f, thick, 0f), Shade(tone, 0.78f));
                }

                for (int k = 0; k < Sides; k++)
                {
                    int n = (k + 1) % Sides;
                    float a = (k + 0.5f) * math.PI * 2f / Sides;
                    var radial = new float3(math.cos(a), 0f, math.sin(a));
                    for (int q = 0; q < 4; q++)
                    {
                        int q1 = (q + 1) & 3;
                        float3 outward = q == 0 ? radial + new float3(0f, 1f, 0f)
                            : q == 1 ? -radial + new float3(0f, 1f, 0f)
                            : q == 2 ? -radial - new float3(0f, 1f, 0f)
                            : radial - new float3(0f, 1f, 0f);
                        Tri(first + k * 4 + q, first + n * 4 + q, first + n * 4 + q1, outward);
                        Tri(first + k * 4 + q, first + n * 4 + q1, first + k * 4 + q1, outward);
                    }
                }
            }

            // A two-sided triangle: ears, fins, feathers, membranes, cape cloth.
            public void Panel(float3 a, float3 b, float3 c, Color tone)
            {
                float3 n = math.cross(b - a, c - a);
                for (int side = 0; side < 2; side++)
                {
                    // Separate vertices per side, or the crease pass would average two opposite faces to nothing.
                    int i = V(a, tone), j = V(b, tone), k = V(c, Shade(tone, 0.84f));
                    Tri(i, j, k, side == 0 ? n : -n);
                }
            }

            // PA-16-03: Solid 3-sided triangular pyramid fin replacing zero-thickness double-sided Panel on crests/plumes,
            // eliminating ToonOutlined inverted-hull black-edge flickering while keeping crisp silhouette readability.
            public void PrismFin(float3 a, float3 b, float3 tip, float halfThick, Color tone)
            {
                float3 n = math.normalizesafe(math.cross(b - a, tip - a), new float3(1f, 0f, 0f));
                float3 midBase = (a + b) * 0.5f;
                float3 thick = n * math.max(halfThick, 0.002f);
                Color baseDark = Shade(tone, 0.86f);
                Color ridgeHi = Shade(tone, 1.08f);
                Color tipCol = Shade(tone, 1.04f);
                int ia = V(a, baseDark);
                int ib = V(b, baseDark);
                int it = V(tip, tipCol);
                int ip = V(midBase + thick, ridgeHi);
                int im = V(midBase - thick, Shade(tone, 0.92f));
                // Positive-side 2-face ridge + base cap
                Tri(ia, ip, it, n);
                Tri(ip, ib, it, n);
                Tri(ia, ib, ip, midBase - tip);
                // Negative-side 2-face ridge + base cap
                Tri(ib, im, it, -n);
                Tri(im, ia, it, -n);
                Tri(ib, ia, im, midBase - tip);
            }

            // PA-16-01: 1-step chamfered slab (BevelSlab) for Clash Royale-style chunky armor plates, pauldrons,
            // bracers and buckles. The octagonal bevel catches crisp rim highlights at 6-12 m gameplay distance.
            public void BevelSlab(float3 from, float3 to, float width, float depth, Color tone, float bevel = 0.22f)
            {
                float3 axis = math.normalizesafe(to - from, new float3(0f, 1f, 0f));
                float3 across = math.abs(axis.x) < 0.9f ? new float3(1f, 0f, 0f) : new float3(0f, 0f, 1f);
                float3 w = math.normalize(across - axis * math.dot(across, axis)) * (width * 0.5f);
                float3 d = math.normalize(math.cross(axis, w)) * (depth * 0.5f);
                float b = math.clamp(bevel, 0.08f, 0.40f);
                float inner = 1f - b;
                float len = math.length(to - from);
                float3 inset = axis * math.min(len * 0.16f, math.min(width, depth) * 0.28f * b);
                Color dark = Shade(tone, 0.78f);
                Color mid = tone;
                Color bevelHi = Shade(tone, 1.10f);
                Color topHi = Shade(tone, 1.05f);

                // 4 rings along axis: bottom cap inset -> bottom full -> top full -> top cap inset
                float3[] ringPos = { from, from + inset, to - inset, to };
                float[] ringScale = { inner, 1f, 1f, inner };
                Color[] ringCol = { dark, mid, bevelHi, topHi };
                int first = Part.P.Count;
                for (int r = 0; r < 4; r++)
                {
                    float sc = ringScale[r];
                    float3 p = ringPos[r];
                    Color c = ringCol[r];
                    V(p - w * sc - d * sc, c);
                    V(p + w * sc - d * sc, c);
                    V(p + w * sc + d * sc, c);
                    V(p - w * sc + d * sc, c);
                }

                float3 centre = (from + to) * 0.5f;
                for (int r = 0; r < 3; r++)
                {
                    int r0 = first + r * 4;
                    int r1 = first + (r + 1) * 4;
                    float3 ringMid = (ringPos[r] + ringPos[r + 1]) * 0.5f;
                    for (int k = 0; k < 4; k++)
                    {
                        int n = (k + 1) & 3;
                        float3 outward = (Part.P[r0 + k] + Part.P[r0 + n] + Part.P[r1 + k] + Part.P[r1 + n]) * 0.25f - ringMid;
                        Tri(r0 + k, r0 + n, r1 + n, outward);
                        Tri(r0 + k, r1 + n, r1 + k, outward);
                    }
                }

                Tri(first, first + 1, first + 2, from - centre);
                Tri(first, first + 2, first + 3, from - centre);
                int top = first + 12;
                Tri(top, top + 1, top + 2, to - centre);
                Tri(top, top + 2, top + 3, to - centre);
            }

            // A box between two points with the given width (across) and depth (toward the viewer's Z or up).
            public void Slab(float3 from, float3 to, float width, float depth, Color tone)
            {
                float3 axis = math.normalize(to - from);
                // Width runs along X wherever the slab is not itself lying along X: aprons, packs and books face the viewer.
                float3 across = math.abs(axis.x) < 0.9f ? new float3(1f, 0f, 0f) : new float3(0f, 0f, 1f);
                float3 w = math.normalize(across - axis * math.dot(across, axis)) * (width * 0.5f);
                float3 d = math.normalize(math.cross(axis, w)) * (depth * 0.5f);
                int first = Part.P.Count;
                Color dark = Shade(tone, 0.78f), hi = Shade(tone, 1.04f);
                for (int end = 0; end < 2; end++)
                {
                    float3 p = end == 0 ? from : to;
                    Color c = end == 0 ? dark : hi;
                    V(p - w - d, c);
                    V(p + w - d, c);
                    V(p + w + d, c);
                    V(p - w + d, c);
                }

                float3 centre = (from + to) * 0.5f;
                for (int k = 0; k < 4; k++)
                {
                    int n = (k + 1) & 3;
                    float3 outward = (Part.P[first + k] + Part.P[first + n]) * 0.5f - from;
                    Tri(first + k, first + n, first + 4 + n, outward);
                    Tri(first + k, first + 4 + n, first + 4 + k, outward);
                }

                Tri(first, first + 1, first + 2, from - centre);
                Tri(first, first + 2, first + 3, from - centre);
                Tri(first + 4, first + 5, first + 6, to - centre);
                Tri(first + 4, first + 6, first + 7, to - centre);
            }

            public static float3 Bezier(float3 p0, float3 p1, float3 p2, float t)
            {
                float u = 1f - t;
                return u * u * p0 + 2f * u * t * p1 + t * t * p2;
            }

            // A lock of hair, a horn or a tail: a quadratic curve swept by an ellipse that swells a little past the root
            // and closes to a point. `width` lies across the curve and across the direction to `centre`, so a lock laid
            // on a head stays flat against it; width == thick makes a round tube. Straight tubes read as pipes, the
            // curve and the swell are what read as hair.
            public void Lock(float3 p0, float3 p1, float3 p2, float3 centre, float width, float thick, Color c0, Color c1,
                int segments = 5, int sides = 6, float tipShare = 0f)
            {
                int first = Part.P.Count;
                float3 lastWide = new float3(1f, 0f, 0f);
                for (int i = 0; i <= segments; i++)
                {
                    float t = i / (float)segments;
                    float3 p = Bezier(p0, p1, p2, t);
                    float3 tangent = math.normalizesafe(2f * (1f - t) * (p1 - p0) + 2f * t * (p2 - p1), new float3(0f, -1f, 0f));
                    float3 wide = math.cross(tangent, p - centre);
                    // Where the curve points straight at the centre the cross product vanishes: keep the last good axis.
                    wide = math.lengthsq(wide) < 1e-10f ? lastWide : math.normalize(wide);
                    wide = math.normalize(wide - tangent * math.dot(wide, tangent));
                    lastWide = wide;
                    float3 deep = math.cross(wide, tangent);
                    float swell = (1f - t * t) * (0.8f + 0.4f * math.sin(math.PI * t));
                    swell = math.max(swell, tipShare * (1f - t));
                    Color tone = Color.Lerp(c0, c1, t);
                    for (int k = 0; k < sides; k++)
                    {
                        float a = k * math.PI * 2f / sides;
                        V(p + (wide * math.cos(a) * width + deep * math.sin(a) * thick) * swell, tone);
                    }
                }

                for (int i = 0; i < segments; i++)
                {
                    float3 mid = (Bezier(p0, p1, p2, i / (float)segments) + Bezier(p0, p1, p2, (i + 1) / (float)segments)) * 0.5f;
                    for (int k = 0; k < sides; k++)
                    {
                        int n = (k + 1) % sides;
                        int a = first + i * sides + k, b = first + i * sides + n, c = first + (i + 1) * sides + n, d = first + (i + 1) * sides + k;
                        float3 outward = (Part.P[a] + Part.P[b]) * 0.5f - mid;
                        Tri(a, b, c, outward);
                        Tri(a, c, d, outward);
                    }
                }

                // The root end is closed so a lock seen from inside a hood or past the ear is never hollow.
                int cap = V(p0, c0);
                for (int k = 0; k < sides; k++)
                {
                    Tri(cap, first + k, first + (k + 1) % sides, p0 - Bezier(p0, p1, p2, 0.1f));
                }
            }

            // A two-sided grid (rows × cols points, row-major): feathers, membranes and draped cloth. `front` says which
            // way the first side faces; the second side gets its own vertices and `backTones`, the lining.
            public void Sheet(float3[] pts, Color[] tones, int rows, int cols, float3 front, Color[] backTones)
            {
                for (int side = 0; side < 2; side++)
                {
                    int first = Part.P.Count;
                    Color[] t = side == 0 ? tones : backTones;
                    for (int i = 0; i < pts.Length; i++)
                    {
                        V(pts[i], t[i]);
                    }

                    float3 face = side == 0 ? front : -front;
                    for (int i = 0; i + 1 < rows; i++)
                    {
                        for (int k = 0; k + 1 < cols; k++)
                        {
                            int a = first + i * cols + k, b = a + 1, c = a + cols + 1, d = a + cols;
                            // Each quad's own normal, signed by the hint: a curled feather or a cape wrapping the shoulders
                            // turns well away from any single direction.
                            float3 n = math.cross(Part.P[b] - Part.P[a], Part.P[d] - Part.P[a]);
                            float3 outward = math.dot(n, face) >= 0f ? n : -n;
                            Tri(a, b, c, outward);
                            Tri(a, c, d, outward);
                        }
                    }
                }
            }

            // A flight feather: a pointed vane, cupped toward `back` and curved along the shaft, darker at the root.
            // `lead` narrows the leading side, which is how a primary differs from a covert at a glance.
            public void Feather(float3 root, float3 tip, float3 back, float width, float lead, Color tone, Color tipTone)
            {
                float3 along = tip - root;
                float length = math.length(along);
                if (length < 1e-4f)
                {
                    return;
                }

                float3 dir = along / length;
                float3 across = math.normalizesafe(math.cross(back, dir), new float3(1f, 0f, 0f));
                float3 up = math.normalizesafe(math.cross(dir, across), back);
                const int Rows = 4;
                float[] profile = { 0.4f, 1f, 0.82f, 0f };
                var pts = new float3[Rows * 3];
                var tones = new Color[Rows * 3];
                var backs = new Color[Rows * 3];
                for (int i = 0; i < Rows; i++)
                {
                    float t = i / (float)(Rows - 1);
                    float3 shaft = root + along * t + up * (length * 0.07f * 4f * t * (1f - t));
                    float w = width * profile[i];
                    Color c = Color.Lerp(Shade(tone, 0.76f), Color.Lerp(tone, tipTone, t), math.saturate(t * 1.6f));
                    pts[i * 3] = shaft - across * w * lead - up * w * 0.18f;
                    pts[i * 3 + 1] = shaft;
                    pts[i * 3 + 2] = shaft + across * w - up * w * 0.18f;
                    for (int k = 0; k < 3; k++)
                    {
                        tones[i * 3 + k] = k == 1 ? Shade(c, 0.90f) : c;
                        backs[i * 3 + k] = Shade(c, 0.80f);
                    }
                }

                Sheet(pts, tones, Rows, 3, up, backs);
            }
        }
    }
}
