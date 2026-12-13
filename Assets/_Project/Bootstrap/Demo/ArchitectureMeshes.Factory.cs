using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;


namespace Cosmimera.Bootstrap.Demo
{
    // REQ: docs/design/settlement-structures.md#工廠 (Q-W59) — every era has its own place of work on the factory lot:
    // open workshop, water mill, foundry, brick works, boiler house, automated plant, half-wrecked works.
    // PA-20: Clash Royale miniature sculptural proportions, 1-step beveled crown highlights, and warm-gold / cold-iron
    // metallic tonal contrast across water wheel, stacks, foundry/boiler crowns, and intake drums (0 extra Shader/VRAM).
    public static partial class ArchitectureMeshes
    {
        // The body (BuildLodge or BuildRuin) is already drawn; these are the era's works on and around it. Everything
        // stays within MaxOverhangM of the footprint; stacks only rise.
        private static void FactoryWorks(Geo[] g, in ArchSpec spec, bool ruin, ref Pcg32 rng)
        {
            float hx = spec.WidthM * 0.5f, hz = spec.DepthM * 0.5f, fnd = spec.FoundationM;
            float top = fnd + (ruin ? StoreyM * RuinKeep : spec.Storeys * StoreyM);
            Geo wall = g[WallSubMesh], trim = g[TrimSubMesh], glow = g[GlowSubMesh];
            // Which back corner carries the stack: a street of two factories never repeats one plan.
            float side = rng.NextUInt(2) == 0 ? -1f : 1f;
            float3 corner = new float3(side * (hx - 2f), fnd, -hz + 2f);
            if (ruin)
            {
                // A stump of the old stack and the base of a second, the brick broken off at uneven heights.
                Stack(wall, trim, corner, 0.9f, top + 1.5f + rng.NextFloat() * 2.5f, 0, false);
                Box(wall, new float3(-side * (hx - 3f), fnd, -hz + 2.5f), 1.1f, 1.1f, 1.2f + rng.NextFloat(), 0.68f, 0.90f);
                return;
            }


            switch (spec.Era)
            {
                case ArchEra.Primal:
                    // Open workshop: two chunky clay kilns with 1-step beveled crown lips and a sturdy drying rack.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Lathe(wall, new float3(s * (hx - 2.2f), fnd, hz + 1.1f),
                            new[]
                            {
                                new float2(0.92f, 0f), new float2(0.88f, 0.78f), new float2(0.60f, 1.38f),
                                new float2(0.42f, 1.56f), new float2(0.22f, 1.62f),
                            },
                            9, 0f,
                            i => i == 0 ? 0.68f : i == 1 ? 0.86f : i == 2 ? 0.98f : i == 3 ? 1.10f : 0.66f, null, null);
                    }


                    // A shallow lot (depth <= 4 m) would collapse the rail to zero length, and Beam normalizes it to NaN.
                    float rackInset = math.min(2f, hz * 0.5f);
                    for (int k = 0; k < 4; k++)
                    {
                        float z = -hz + rackInset + k * (spec.DepthM - 2f * rackInset) / 3f;
                        Beam(trim, new float3(hx + 0.6f, fnd, z), new float3(hx + 0.6f, fnd + 2.1f, z), 0.17f, 0.17f, new float3(1f, 0f, 0f), 0.72f, 0.96f);
                    }


                    Beam(trim, new float3(hx + 0.6f, fnd + 1.9f, -hz + rackInset), new float3(hx + 0.6f, fnd + 1.9f, hz - rackInset), 0.13f, 0.13f,
                        new float3(0f, 1f, 0f), 0.94f, 1.06f);
                    break;
                case ArchEra.Agrarian:
                    WaterWheel(trim, new float3(-hx - 0.7f, fnd, 0f), 2.3f);
                    break;
                case ArchEra.Mercantile:
                    // Foundry: squat brick stack with chunky flared collar and 1-step beveled crown rim over the furnace.
                    float stackH = top + 4.5f - fnd;
                    Box(wall, corner, 1.12f, 1.12f, stackH, 0.70f, 0.98f, 0.72f);
                    Box(trim, corner + new float3(0f, stackH, 0f), 0.92f, 0.92f, 0.26f, 0.78f, 1.04f, 1.04f);
                    Box(trim, corner + new float3(0f, stackH + 0.26f, 0f), 0.96f, 0.96f, 0.22f, 1.04f, 1.14f, 0.84f);
                    Panel(glow, new float3(0f, 0f, 1f), new float3(1f, 0f, 0f), hz, 0f, fnd + 0.2f, 1.4f, 0.9f, -0.05f, 0.08f, 1f, 1f);
                    break;
                case ArchEra.Industrial:
                    // Brick works: two tall round stacks with chunky banded iron collars and beveled crowns.
                    Stack(wall, trim, corner, 0.75f, top + 9f, 3, true);
                    Stack(wall, trim, corner + new float3(-side * 2.6f, 0f, 0f), 0.6f, top + 7f, 2, true);
                    break;
                case ArchEra.Steampunk:
                    // Boiler house: chunky upright boiler with beveled dome shoulder, heavy pipework, and flared beveled crown.
                    float3 boiler = new float3(side * (hx + 1.1f), fnd, 0f);
                    Lathe(trim, boiler,
                        new[]
                        {
                            new float2(1.02f, 0f), new float2(1.02f, 0.35f), new float2(0.98f, 0.42f),
                            new float2(0.98f, 3.15f), new float2(0.76f, 3.62f), new float2(0.42f, 3.86f),
                            new float2(0.16f, 3.92f),
                        },
                        12, 0f,
                        i => i == 0 ? 0.66f : i == 1 ? 0.78f : i == 2 ? 0.84f : i == 3 ? 0.96f : i == 4 ? 1.08f : i == 5 ? 1.12f : 1.04f,
                        null, null);
                    float3 riser = boiler + new float3(0f, 3.8f, 0f), elbow = riser + new float3(0f, 0.9f, 0f);
                    Beam(trim, riser, elbow, 0.28f, 0.28f, new float3(1f, 0f, 0f), 0.78f, 1.02f);
                    Beam(trim, elbow, new float3(side * (hx - 0.2f), elbow.y, 0f), 0.28f, 0.28f, new float3(0f, 1f, 0f), 0.90f, 1.06f);
                    Stack(wall, trim, corner, 0.6f, top + 6f, 2, true);
                    Lathe(trim, corner + new float3(0f, top + 6f - fnd, 0f),
                        new[]
                        {
                            new float2(0.46f, 0f), new float2(0.90f, 0.52f), new float2(0.90f, 0.66f),
                            new float2(0.76f, 0.78f), new float2(0.56f, 0.78f),
                        }, 10, 0f,
                        i => i == 0 ? 0.72f : i == 1 ? 0.96f : i == 2 ? 1.06f : i == 3 ? 1.14f : 0.62f, null, null);
                    break;
                case ArchEra.Future:
                    // Automated plant: chunky sculpted intake drums with 1-step beveled crowns and metallic collar rings.
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float3 drumFoot = new float3(k * hx * 0.5f, fnd, -hz - 1.1f);
                        Lathe(wall, drumFoot,
                            new[]
                            {
                                new float2(1.04f, 0f), new float2(1.04f, 0.30f), new float2(0.98f, 0.38f),
                                new float2(0.98f, 2.22f), new float2(1.04f, 2.34f), new float2(0.88f, 2.58f),
                                new float2(0.62f, 2.58f),
                            }, 14, 0f,
                            i => i == 0 ? 0.66f : i == 1 ? 0.78f : i == 2 ? 0.84f : i == 3 ? 0.96f : i == 4 ? 1.06f : i == 5 ? 1.12f : 0.64f,
                            null, null);
                        Lathe(trim, drumFoot + new float3(0f, 1.24f, 0f),
                            new[]
                            {
                                new float2(0.96f, 0f), new float2(1.03f, 0.06f), new float2(1.03f, 0.24f),
                                new float2(0.96f, 0.30f),
                            }, 14, 0f,
                            i => i == 0 ? 0.68f : i == 1 ? 0.84f : i == 2 ? 0.98f : 1.10f, null, null);
                    }


                    float band = fnd + 2.8f;
                    Panel(glow, new float3(0f, 0f, 1f), new float3(1f, 0f, 0f), hz, 0f, band, spec.WidthM - 0.4f, 0.18f, -0.02f, 0.04f, 1f, 1f);
                    Panel(glow, new float3(0f, 0f, -1f), new float3(-1f, 0f, 0f), hz, 0f, band, spec.WidthM - 0.4f, 0.18f, -0.02f, 0.04f, 1f, 1f);
                    Panel(glow, new float3(1f, 0f, 0f), new float3(0f, 0f, -1f), hx, 0f, band, spec.DepthM - 0.4f, 0.18f, -0.02f, 0.04f, 1f, 1f);
                    Panel(glow, new float3(-1f, 0f, 0f), new float3(0f, 0f, 1f), hx, 0f, band, spec.DepthM - 0.4f, 0.18f, -0.02f, 0.04f, 1f, 1f);
                    break;
                default:
                    // Wasteland: the stack snapped part way, patched sheds leaning on the side.
                    Stack(wall, trim, corner, 0.75f, top + 2f + rng.NextFloat() * 3f, 1, false);
                    Box(trim, new float3(side * (hx + 0.8f), fnd, hz * 0.3f), 0.7f, hz * 0.4f, 2.2f, 0.70f, 0.92f, 0.8f);
                    break;
            }


            // A loading door wide enough for carts on every working factory's front, crowned with a chunky lintel beam.
            Panel(trim, new float3(0f, 0f, 1f), new float3(1f, 0f, 0f), hz, -spec.WidthM * 0.25f, fnd, 3f, 2.6f, -0.02f, 0.09f, 0.66f, 0.86f);
            Panel(trim, new float3(0f, 0f, 1f), new float3(1f, 0f, 0f), hz, -spec.WidthM * 0.25f, fnd + 2.52f, 3.24f, 0.24f, -0.02f, 0.14f, 0.86f, 1.10f);
        }


        // A round stack from the ground: chunky plinth, 1-step beveled sunlit crown lip, soot throat, and beveled iron bands.
        private static void Stack(Geo wall, Geo trim, float3 foot, float radius, float topY, int bands, bool taper)
        {
            float h = topY - foot.y;
            float r1 = taper ? radius * 0.75f : radius;
            float baseH = math.min(0.45f, h * 0.15f);
            if (taper)
            {
                float crownH = math.min(0.42f, h * 0.14f);
                float bevelH = crownH * 0.45f;
                // Grounded plinth AO, tapered shaft, flared Clash crown collar, 1-step beveled warm rim, and soot inner lip.
                Lathe(wall, foot,
                    new[]
                    {
                        new float2(radius * 1.05f, 0f), new float2(radius, baseH), new float2(r1, h - crownH),
                        new float2(r1 * 1.14f, h - bevelH), new float2(r1 * 1.02f, h), new float2(r1 * 0.68f, h),
                    }, 10, 0f,
                    i => i == 0 ? 0.64f : i == 1 ? 0.80f : i == 2 ? 0.94f : i == 3 ? 1.04f : i == 4 ? 1.12f : 0.62f,
                    null, null);
            }
            else
            {
                float chipH = math.min(0.16f, h * 0.12f);
                // Broken / snapped stack with grounded base and 1-step chipped rim highlight.
                Lathe(wall, foot,
                    new[]
                    {
                        new float2(radius * 1.04f, 0f), new float2(radius, baseH), new float2(r1, h - chipH),
                        new float2(r1 * 0.94f, h), new float2(r1 * 0.68f, h),
                    }, 10, 0f,
                    i => i == 0 ? 0.64f : i == 1 ? 0.78f : i == 2 ? 0.92f : i == 3 ? 1.06f : 0.64f,
                    null, null);
            }


            for (int b = 0; b < bands; b++)
            {
                float y = h - 0.6f - b * 0.9f;
                float r = math.lerp(radius, r1, y / h) + 0.06f;
                Lathe(trim, foot + new float3(0f, y, 0f),
                    new[]
                    {
                        new float2(r - 0.05f, 0f), new float2(r + 0.04f, 0.06f),
                        new float2(r + 0.04f, 0.24f), new float2(r - 0.04f, 0.30f),
                    },
                    10, 0f, i => i == 0 ? 0.66f : i == 1 ? 0.82f : i == 2 ? 0.94f : 1.10f, null, null);
            }
        }


        // A chunky Clash-style mill wheel standing in the YZ plane at `hub.x`: axle boss, thick rim, eight spokes and paddles.
        private static void WaterWheel(Geo trim, float3 foot, float radius)
        {
            float3 hub = foot + new float3(0f, radius, 0f);
            const int Spokes = 8;
            float3 across = new float3(1f, 0f, 0f);
            float3 up = new float3(0f, 1f, 0f);
            // Chunky central axle hub and stepped outer iron boss cap for crisp silhouette readability.
            Beam(trim, hub - across * 0.36f, hub + across * 0.36f, 0.42f, 0.42f, up, 0.74f, 1.04f);
            Beam(trim, hub - across * 0.42f, hub + across * 0.42f, 0.28f, 0.28f, up, 0.68f, 1.10f);
            for (int k = 0; k < Spokes; k++)
            {
                float a0 = k * math.PI * 2f / Spokes, a1 = (k + 1) * math.PI * 2f / Spokes;
                float s0 = math.sin(a0), s1 = math.sin(a1);
                float3 radial0 = new float3(0f, s0, math.cos(a0));
                float3 p0 = hub + radial0 * radius;
                float3 p1 = hub + new float3(0f, s1, math.cos(a1)) * radius;
                // Wet cold-iron darkened lower arc rising to sunlit warm-gold upper rim (zero extra Shader/VRAM).
                float t0 = math.lerp(0.66f, 1.10f, s0 * 0.5f + 0.5f);
                float t1 = math.lerp(0.66f, 1.10f, s1 * 0.5f + 0.5f);
                Beam(trim, p0, p1, 0.22f, 0.58f, across, t0, t1);
                Beam(trim, hub, p0, 0.15f, 0.26f, across, 0.78f, t0);
                Beam(trim, p0, hub + radial0 * (radius + 0.38f), 0.13f, 0.64f, across, t0 * 0.88f, math.min(1.14f, t0 * 1.08f));
            }
        }
    }
}