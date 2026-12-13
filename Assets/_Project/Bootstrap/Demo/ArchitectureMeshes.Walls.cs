using System;
using System.Collections.Generic;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    // REQ: docs/design/settlement-structures.md#城牆 (Q-W55–Q-W58) — stone walls with merlons (the era's material),
    // log palisades, hedge fences and broken ruin walls; gate towers or posts beside each opening.
    public static partial class ArchitectureMeshes
    {
        /// <summary>Colours of a settlement's wall: body, caps, posts and metal, lit seams.</summary>
        /// <remarks>Pre: kind defined. Post: opaque colours. Side effects: none.</remarks>
        internal static (Color body, Color cap, Color trim, Color glow) WallColors(WallKind kind, in ArchPalette palette) => kind switch
        {
            WallKind.Palisade => (Hex(0x7A5A3A), Hex(0x5E4430), Hex(0x4A3A2C), palette.Glow),
            WallKind.Hedge => (Hex(0x4E7A36), Hex(0x5F8C42), Hex(0x6E5034), palette.Glow),
            WallKind.Ruin => (Color.Lerp(palette.Wall, Hex(0x8A8478), 0.5f), Hex(0x7A766C), Hex(0x6A665E), palette.Glow),
            _ => (palette.Wall, palette.Roof, palette.Trim, palette.Glow),
        };

        /// <summary>Builds one settlement's walls and gate dressing as a single mesh around <paramref name="origin"/>.</summary>
        /// <remarks>
        /// Pre: walls[first..end) belong to one settlement and share its kind; gates are that settlement's; ground gives
        ///      the terrain altitude (m) of a unit direction; main thread.
        /// Post: SubMeshCount sub-meshes (body, caps, trim/metal, glow); vertices are world positions minus origin; every
        ///       vertex of segment i carries (i − first + 1, 0) in UV1 and gate dressing (0, 0); the same inputs give the
        ///       same mesh. Each segment stands from 0.3 m below the ground at its ends to its height above it.
        /// Side effects: allocates a Mesh the caller owns.
        /// </remarks>
        internal static Mesh BuildWalls(in PlanetConfig planet, IReadOnlyList<RunWall> walls, int first, int end,
            IReadOnlyList<RunGate> gates, Func<float3, float> ground, float3 origin, ArchEra era)
        {
            var g = new Geo[SubMeshCount];
            for (int i = 0; i < g.Length; i++)
            {
                g[i] = new Geo();
            }

            WallKind kind = walls[first].Kind;
            for (int i = first; i < end; i++)
            {
                int[] mark = Count(g);
                WallSegment(g, planet, walls[i], i, ground, origin, era);
                Tag(g, mark, i - first + 1);
            }

            foreach (RunGate gate in gates)
            {
                float height = walls[first].HeightM;
                GateDressing(g, planet, kind, gate, height, ground, origin, era);
            }

            var data = new SceneryMeshes.MeshData(SubMeshCount);
            // PA-03 (P0): Bake wall-foot cool stone AO, parapet warm sunlit top lift & arch-underside shadow (+0% cost).
            for (int s = 0; s < SubMeshCount; s++)
            {
                if (s == GlowSubMesh)
                {
                    data.EmitFaceted(g[s].Part, s, FacetCos, null);
                    continue;
                }

                data.EmitFaceted(g[s].Part, s, FacetCos, (p, n, c) =>
                {
                    float groundBand = math.smoothstep(-0.25f, 0.05f, p.y);
                    float foot = groundBand * (1f - math.smoothstep(0.05f, 1.15f, p.y));
                    float topLift = math.smoothstep(0.45f, 0.95f, n.y);
                    float under = math.smoothstep(-0.20f, -0.85f, n.y);
                    // PA-17: Warm chamfered-parapet bevel catch on merlon crowns & gate tower roofs (+0% cost).
                    float bevel = math.smoothstep(0.20f, 0.72f, n.y) * (1f - math.smoothstep(0.86f, 0.99f, n.y));
                    float ao = (1f - foot * 0.18f - under * 0.16f) + topLift * 0.06f + bevel * 0.055f;
                    float cool = math.saturate(foot + under * 0.7f);
                    c.r = math.min(c.r * ao * (1f - cool * 0.04f + topLift * 0.03f + bevel * 0.03f), 1.25f);
                    c.g = math.min(c.g * ao * (1f - cool * 0.015f + topLift * 0.015f + bevel * 0.016f), 1.25f);
                    c.b = math.min(c.b * ao * (1f + cool * 0.05f - topLift * 0.025f - bevel * 0.016f), 1.25f);
                    return (n, c);
                });
            }

            Mesh mesh = data.ToMesh("Walls_" + kind);
            // PA-17: Release CPU mesh copy at runtime; keep readable in EditMode tests.
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }

            return mesh;
        }

        private static int[] Count(Geo[] g)
        {
            var counts = new int[g.Length];
            for (int s = 0; s < g.Length; s++) counts[s] = g[s].Part.P.Count;
            return counts;
        }

        private static void Tag(Geo[] g, int[] from, int tag)
        {
            for (int s = 0; s < g.Length; s++)
            {
                List<float2> w = g[s].Part.W;
                for (int v = from[s]; v < w.Count; v++) w[v] = new float2(tag, 0f);
            }
        }

        // A segment's frame at one end: foot on the ground, its own up, the run along the ring and across it.
        private readonly struct End
        {
            public End(in PlanetConfig planet, float3 dir, float3 along, Func<float3, float> ground, float3 origin)
            {
                Up = dir;
                Across = math.normalize(math.cross(dir, along));
                Foot = planet.ToWorld(dir, ground(dir)) - origin;
            }

            public End(float3 foot, float3 up, float3 across)
            {
                Foot = foot;
                Up = up;
                Across = across;
            }

            public float3 Up { get; }
            public float3 Across { get; }
            public float3 Foot { get; }
        }

        private static void WallSegment(Geo[] g, in PlanetConfig planet, in RunWall w, int index, Func<float3, float> ground,
            float3 origin, ArchEra era)
        {
            float3 along = math.normalize(w.B - w.A);
            var a = new End(planet, w.A, along, ground, origin);
            var b = new End(planet, w.B, along, ground, origin);
            float half = 0.5f * w.ThicknessM;
            float lengthM = math.distance(w.A, w.B) * planet.Radius;
            switch (w.Kind)
            {
                case WallKind.Palisade:
                {
                    // Sharpened logs side by side and one rail on the inside, a log's width apart.
                    int logs = math.max(2, (int)math.round(lengthM / 0.3f));
                    for (int k = 0; k < logs; k++)
                    {
                        float t = (k + 0.5f) / logs;
                        float lean = 0.06f * math.sin(index * 7.1f + k * 2.3f);
                        Column(g[WallSubMesh], Lerp(a, b, t), along, 0.5f * lengthM / logs * 0.92f, half * 0.9f,
                            w.HeightM + 0.15f * lean, true);
                    }

                    Slab(g[TrimSubMesh], a, b, -half - 0.06f, 0.08f, w.HeightM * 0.55f, w.HeightM * 0.65f);
                    break;
                }
                case WallKind.Hedge:
                {
                    // A clipped hedge on a low wattle, a post at every segment start.
                    float rise = 0.12f * math.sin(index * 3.7f);
                    Slab(g[WallSubMesh], a, b, -half - 0.12f, half * 2f + 0.24f, -0.3f, w.HeightM - 0.15f + rise);
                    Column(g[TrimSubMesh], Lerp(a, b, 0f), along, 0.07f, 0.07f, w.HeightM + 0.1f, false);
                    break;
                }
                case WallKind.Ruin:
                {
                    // Broken courses: the top steps down unevenly and a fallen block lies at the foot of some stretches.
                    float ha = w.HeightM * (0.85f + 0.15f * math.sin(index * 5.3f));
                    float hb = w.HeightM * (0.85f + 0.15f * math.sin(index * 5.3f + 1.7f));
                    Hexa(g[WallSubMesh], Ring(a, b, half, -0.3f, ha, hb), 0.8f, 1f, true, false);
                    if (((uint)index * 2654435761u) >> 29 == 0)
                    {
                        End f = Lerp(a, b, 0.5f);
                        Column(g[CapIndex], new End(f.Foot + f.Across * (half + 0.6f), f.Up, f.Across), along, 0.35f, 0.45f, 0.5f, false);
                    }

                    break;
                }
                default:
                {
                    // Mixed eras alternate segment by segment, as WorldObjects.WallSubstance assigns the materials.
                    bool metal = (era == ArchEra.Industrial || era == ArchEra.Steampunk || era == ArchEra.Wasteland) && (index & 1) == 1;
                    Hexa(metal ? g[TrimSubMesh] : g[WallSubMesh], Ring(a, b, half, -0.3f, w.HeightM, w.HeightM), 0.8f, 1f, true, false);
                    if (era == ArchEra.Future)
                    {
                        // No battlements: a lit seam along the outer top edge.
                        Slab(g[GlowSubMesh], a, b, half - 0.02f, 0.06f, w.HeightM - 0.3f, w.HeightM - 0.18f);
                    }
                    else
                    {
                        // A merlon on the outer half of every segment, with a PA-17 1-step Clash-style chamfered coping cap.
                        End m0 = Lerp(a, b, 0.25f), m1 = Lerp(a, b, 0.75f);
                        float shaftTop = w.HeightM + 0.56f;
                        float capTop = w.HeightM + 0.7f;
                        Hexa(g[CapIndex], Ring(m0, m1, half, w.HeightM - 0.02f, shaftTop, shaftTop, 0f), 0.9f, 0.98f, false, false);
                        End c0 = Lerp(m0, m1, 0.14f), c1 = Lerp(m0, m1, 0.86f);
                        float3[] baseRing = Ring(m0, m1, half, shaftTop, shaftTop, shaftTop, 0f);
                        float3[] topRing = Ring(c0, c1, half * 0.84f, capTop, capTop, capTop, half * 0.16f);
                        Hexa(g[CapIndex], new[]
                        {
                            baseRing[0], baseRing[1], baseRing[2], baseRing[3],
                            topRing[4], topRing[5], topRing[6], topRing[7],
                        }, 1f, 1.07f, true, false);
                    }

                    break;
                }
            }
        }

        private const int CapIndex = RoofSubMesh;

        private static void GateDressing(Geo[] g, in PlanetConfig planet, WallKind kind, in RunGate gate, float wallHeightM,
            Func<float3, float> ground, float3 origin, ArchEra era)
        {
            if (kind == WallKind.Ruin)
            {
                return;
            }

            float halfOpen = 0.5f * gate.WidthM;
            float post = kind == WallKind.Stone ? 1.3f : kind == WallKind.Palisade ? 0.25f : 0.1f;
            float height = kind == WallKind.Stone ? wallHeightM + 2f : kind == WallKind.Palisade ? wallHeightM + 0.8f : wallHeightM + 0.6f;
            var feet = new End[2];
            for (int s = 0; s < 2; s++)
            {
                float3 dir = math.normalize(gate.Direction + gate.Along * ((s == 0 ? -1f : 1f) * (halfOpen + post) / planet.Radius));
                feet[s] = new End(planet, dir, gate.Along, ground, origin);
                Column(kind == WallKind.Stone ? g[WallSubMesh] : g[TrimSubMesh], feet[s], gate.Along, post, post, height, false);
                if (kind == WallKind.Stone)
                {
                    if (era == ArchEra.Future)
                    {
                        Column(g[GlowSubMesh], new End(feet[s].Foot + feet[s].Up * height, feet[s].Up, feet[s].Across), gate.Along,
                            post * 0.5f, post * 0.5f, 0.25f, false);
                    }
                    else
                    {
                        // A pyramid cap on each gate tower.
                        Column(g[CapIndex], new End(feet[s].Foot + feet[s].Up * height, feet[s].Up, feet[s].Across), gate.Along,
                            post * 1.1f, post * 1.1f, 1.4f, true, 0.05f);
                    }
                }
            }

            if (kind != WallKind.Stone)
            {
                // A lintel over the road, high enough for anyone to walk under.
                float y = height - 0.25f;
                float3 p0 = feet[0].Foot + feet[0].Up * y, p1 = feet[1].Foot + feet[1].Up * y;
                Beam(g[TrimSubMesh], p0, p1, 0.18f, 0.22f, feet[0].Up, 0.9f, 0.9f);
            }
        }

        private static End Lerp(in End a, in End b, float t) =>
            new End(math.lerp(a.Foot, b.Foot, t), math.normalize(math.lerp(a.Up, b.Up, t)), math.normalize(math.lerp(a.Across, b.Across, t)));

        // Eight corners from end a to end b: the outer face at +half across, the inner at −half (or at innerAt, so a
        // merlon stands on the outer half only), foot at y0, tops at ya / yb above the ground.
        private static float3[] Ring(in End a, in End b, float half, float y0, float ya, float yb, float innerAt = -1f)
        {
            float inner = innerAt < 0f ? -half : innerAt;
            return new[]
            {
                a.Foot + a.Across * half + a.Up * y0, b.Foot + b.Across * half + b.Up * y0,
                b.Foot + b.Across * inner + b.Up * y0, a.Foot + a.Across * inner + a.Up * y0,
                a.Foot + a.Across * half + a.Up * ya, b.Foot + b.Across * half + b.Up * yb,
                b.Foot + b.Across * inner + b.Up * yb, a.Foot + a.Across * inner + a.Up * ya,
            };
        }

        // A thin band along the segment between `from` and `from + width` across, from y0 to y1 above the ground.
        private static void Slab(Geo geo, in End a, in End b, float from, float width, float y0, float y1)
        {
            float3[] c =
            {
                a.Foot + a.Across * (from + width) + a.Up * y0, b.Foot + b.Across * (from + width) + b.Up * y0,
                b.Foot + b.Across * from + b.Up * y0, a.Foot + a.Across * from + a.Up * y0,
                a.Foot + a.Across * (from + width) + a.Up * y1, b.Foot + b.Across * (from + width) + b.Up * y1,
                b.Foot + b.Across * from + b.Up * y1, a.Foot + a.Across * from + a.Up * y1,
            };
            Hexa(geo, c, 0.85f, 1f, true, false);
        }

        // An upright square post on its own up from 0.3 m below the foot; `pointed` tapers its last 30 % to a tip.
        private static void Column(Geo geo, in End at, float3 along, float halfAlong, float halfAcross, float height, bool pointed,
            float tip = 0.25f)
        {
            float3 u = at.Up, x = at.Across * halfAcross, z = math.normalize(along - u * math.dot(along, u)) * halfAlong;
            float shaft = pointed ? height * 0.7f : height;
            float3 f = at.Foot - u * 0.3f, s = at.Foot + u * shaft;
            Hexa(geo, new[] { f - x - z, f + x - z, f + x + z, f - x + z, s - x - z, s + x - z, s + x + z, s - x + z }, 0.8f, 1f,
                !pointed, false);
            if (pointed)
            {
                float3 t = at.Foot + u * height;
                float3 tx = x * tip, tz = z * tip;
                Hexa(geo, new[] { s - x - z, s + x - z, s + x + z, s - x + z, t - tx - tz, t + tx - tz, t + tx + tz, t - tx + tz }, 1f,
                    1.05f, true, false);
            }
        }
    }
}
