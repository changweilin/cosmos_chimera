using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Demo
{
    // REQ: docs/design/settlement-structures.md#工廠 (Q-W59) — every era has its own place of work on the factory lot:
    // open workshop, water mill, foundry, brick works, boiler house, automated plant, half-wrecked works.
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
                Box(wall, new float3(-side * (hx - 3f), fnd, -hz + 2.5f), 1.1f, 1.1f, 1.2f + rng.NextFloat(), 0.7f, 0.85f);
                return;
            }

            switch (spec.Era)
            {
                case ArchEra.Primal:
                    // Open workshop: two clay kilns out in the yard before the door and a drying rack along the side.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Lathe(wall, new float3(s * (hx - 2.2f), fnd, hz + 1.1f),
                            new[] { new float2(0.9f, 0f), new float2(0.85f, 0.8f), new float2(0.55f, 1.4f), new float2(0.18f, 1.6f) },
                            9, 0f, i => 0.85f + 0.05f * i, null, null);
                    }

                    // A shallow lot (depth <= 4 m) would collapse the rail to zero length, and Beam normalizes it to NaN.
                    float rackInset = math.min(2f, hz * 0.5f);
                    for (int k = 0; k < 4; k++)
                    {
                        float z = -hz + rackInset + k * (spec.DepthM - 2f * rackInset) / 3f;
                        Beam(trim, new float3(hx + 0.6f, fnd, z), new float3(hx + 0.6f, fnd + 2.1f, z), 0.14f, 0.14f, new float3(1f, 0f, 0f), 0.8f, 0.9f);
                    }

                    Beam(trim, new float3(hx + 0.6f, fnd + 1.9f, -hz + rackInset), new float3(hx + 0.6f, fnd + 1.9f, hz - rackInset), 0.1f, 0.1f,
                        new float3(0f, 1f, 0f), 0.9f, 0.9f);
                    break;
                case ArchEra.Agrarian:
                    WaterWheel(trim, new float3(-hx - 0.7f, fnd, 0f), 2.3f);
                    break;
                case ArchEra.Mercantile:
                    // Foundry: one squat brick stack over the furnace and the furnace mouth glowing at its foot.
                    Box(wall, corner, 1.1f, 1.1f, top + 4.5f - fnd, 0.8f, 1f, 0.7f);
                    Box(trim, corner + new float3(0f, top + 4.5f - fnd, 0f), 0.85f, 0.85f, 0.4f, 1f, 1f);
                    Panel(glow, new float3(0f, 0f, 1f), new float3(1f, 0f, 0f), hz, 0f, fnd + 0.2f, 1.4f, 0.9f, -0.05f, 0.08f, 1f, 1f);
                    break;
                case ArchEra.Industrial:
                    // Brick works: two tall round stacks with banded tops.
                    Stack(wall, trim, corner, 0.75f, top + 9f, 3, true);
                    Stack(wall, trim, corner + new float3(-side * 2.6f, 0f, 0f), 0.6f, top + 7f, 2, true);
                    break;
                case ArchEra.Steampunk:
                    // Boiler house: an upright boiler against the side wall, a pipe over into the wall and a flared stack.
                    float3 boiler = new float3(side * (hx + 1.1f), fnd, 0f);
                    Lathe(trim, boiler, new[] { new float2(1f, 0f), new float2(1f, 3.2f), new float2(0.7f, 3.7f), new float2(0.15f, 3.9f) },
                        12, 0f, i => 0.85f + 0.06f * i, null, null);
                    float3 riser = boiler + new float3(0f, 3.8f, 0f), elbow = riser + new float3(0f, 0.9f, 0f);
                    Beam(trim, riser, elbow, 0.24f, 0.24f, new float3(1f, 0f, 0f), 0.9f, 0.9f);
                    Beam(trim, elbow, new float3(side * (hx - 0.2f), elbow.y, 0f), 0.24f, 0.24f, new float3(0f, 1f, 0f), 0.9f, 0.9f);
                    Stack(wall, trim, corner, 0.6f, top + 6f, 2, true);
                    Lathe(trim, corner + new float3(0f, top + 6f - fnd, 0f),
                        new[] { new float2(0.45f, 0f), new float2(0.85f, 0.6f), new float2(0.8f, 0.7f) }, 10, 0f, i => 1f, null, null);
                    break;
                case ArchEra.Future:
                    // Automated plant: no smoke; intake drums in the back yard, a lit band round the walls at the door head.
                    for (int k = -1; k <= 1; k += 2)
                    {
                        Lathe(wall, new float3(k * hx * 0.5f, fnd, -hz - 1.1f),
                            new[] { new float2(1f, 0f), new float2(1f, 2.4f), new float2(0.8f, 2.6f) }, 14, 0f, i => 1f, null, null);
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
                    Box(trim, new float3(side * (hx + 0.8f), fnd, hz * 0.3f), 0.7f, hz * 0.4f, 2.2f, 0.75f, 0.85f, 0.8f);
                    break;
            }

            // A loading door wide enough for carts on every working factory's front.
            Panel(trim, new float3(0f, 0f, 1f), new float3(1f, 0f, 0f), hz, -spec.WidthM * 0.25f, fnd, 3f, 2.6f, -0.02f, 0.06f, 0.7f, 0.75f);
        }

        // A round stack from the ground: `bands` darker rings near the top (iron straps or a brick course).
        private static void Stack(Geo wall, Geo trim, float3 foot, float radius, float topY, int bands, bool taper)
        {
            float h = topY - foot.y;
            float r1 = taper ? radius * 0.75f : radius;
            Lathe(wall, foot, new[] { new float2(radius, 0f), new float2(r1, h), new float2(r1 * 0.7f, h) }, 10, 0f,
                i => i == 0 ? 0.8f : 1f, null, null);
            for (int b = 0; b < bands; b++)
            {
                float y = h - 0.6f - b * 0.9f;
                float r = math.lerp(radius, r1, y / h) + 0.06f;
                Lathe(trim, foot + new float3(0f, y, 0f), new[] { new float2(r, 0f), new float2(r, 0.25f), new float2(r - 0.08f, 0.25f) },
                    10, 0f, i => 0.9f, null, null);
            }
        }

        // A mill wheel standing in the YZ plane at `hub.x`, its foot on the ground: rim, eight spokes and paddles.
        private static void WaterWheel(Geo trim, float3 foot, float radius)
        {
            float3 hub = foot + new float3(0f, radius, 0f);
            const int Spokes = 8;
            float3 across = new float3(1f, 0f, 0f);
            for (int k = 0; k < Spokes; k++)
            {
                float a0 = k * math.PI * 2f / Spokes, a1 = (k + 1) * math.PI * 2f / Spokes;
                float3 p0 = hub + new float3(0f, math.sin(a0), math.cos(a0)) * radius;
                float3 p1 = hub + new float3(0f, math.sin(a1), math.cos(a1)) * radius;
                Beam(trim, p0, p1, 0.16f, 0.5f, across, 0.85f, 0.85f);
                Beam(trim, hub, p0, 0.12f, 0.2f, across, 0.95f, 0.95f);
                Beam(trim, p0, hub + new float3(0f, math.sin(a0), math.cos(a0)) * (radius + 0.35f), 0.08f, 0.55f, across, 0.8f, 0.8f);
            }
        }
    }
}
