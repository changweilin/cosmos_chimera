using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    // Special shields of crafting.md#製造擴充 (Q-A41). Slots follow gear-looks.md#部件槽 for 盾: 盾體, 盾心, 盾緣, 紋章.
    // Each mechanic is drawn so it reads at a glance: spikes for thorns, a polished disc for the mirror, a stand for the
    // planted pavise. The grimoire maps the same four slots onto a book: cover, centre piece, corners/edge, cover emblem.
    public static partial class GearMeshes
    {
        private enum ShieldForm
        {
            Plain,
            Spiked,
            Mirror,
            Pavise,
        }

        private static readonly Color MirrorSilver = new Color(0.86f, 0.9f, 0.95f);
        private static readonly Color PageCream = new Color(0.92f, 0.87f, 0.74f);

        private static void BuildSpikedShield(Kit g) => BuildShield(g, ShieldForm.Spiked);

        private static void BuildMirrorShield(Kit g) => BuildShield(g, ShieldForm.Mirror);

        private static void BuildPavise(Kit g) => BuildShield(g, ShieldForm.Pavise);

        private static void FaceSpikes(Kit g, float w, float hy, float z)
        {
            const int n = 8;
            for (int k = 0; k < n; k++)
            {
                float a = (k + 0.5f) * 2f * math.PI / n;
                var at = new float3(math.cos(a) * w * 0.55f, math.sin(a) * hy * 0.55f, z);
                g.Spike(at, at + Front * 0.055f, 0.012f, 4, g.Pal.Edge);
            }
        }

        // 盾心 on a mirror shield is the mirror itself and its frame.
        private static void MirrorFace(Kit g, int variant, float w, float hy, float bulge)
        {
            float r = math.min(w, hy) * 0.45f;
            var c = new float3(0f, 0f, bulge + 0.003f);
            switch (variant)
            {
                case 0: // plain disc
                    g.Tube(c, c + Front * 0.006f, r, r, 16, MirrorSilver);
                    break;
                case 1: // framed disc
                    g.Tube(c, c + Front * 0.006f, r, r, 16, MirrorSilver);
                    g.Ring(c + Front * 0.006f, Front, r, r * 0.08f, 16, g.Pal.Metal);
                    break;
                case 2: // studded frame
                    g.Tube(c, c + Front * 0.006f, r, r, 16, MirrorSilver);
                    for (int k = 0; k < 8; k++)
                        g.Ball(c + new float3(math.cos(k * math.PI / 4f), math.sin(k * math.PI / 4f), 0f) * r * 1.05f + Front * 0.006f, r * 0.07f, g.Pal.Edge);
                    break;
                case 3: // octagonal glass
                    g.Tube(c, c + Front * 0.006f, r * 1.05f, r * 1.05f, 8, MirrorSilver);
                    break;
                case 4: // sunburst rays around the disc
                    g.Tube(c, c + Front * 0.006f, r * 0.8f, r * 0.8f, 16, MirrorSilver);
                    for (int k = 0; k < 12; k++)
                    {
                        var d = new float3(math.cos(k * math.PI / 6f), math.sin(k * math.PI / 6f), 0f);
                        g.Bar(c + d * r * 0.85f + Front * 0.004f, c + d * r * 1.25f + Front * 0.004f, r * 0.04f, 0.002f, Front, g.Pal.Accent);
                    }
                    break;
                default: // concentric glass rings
                    g.Tube(c, c + Front * 0.006f, r, r, 16, MirrorSilver);
                    g.Ring(c + Front * 0.007f, Front, r * 0.6f, r * 0.05f, 14, g.Pal.Metal);
                    g.Ring(c + Front * 0.007f, Front, r * 0.3f, r * 0.04f, 12, g.Pal.Metal);
                    break;
            }
        }

        // Outlines of the six pavise bodies: a squared slab, then arched, gun-rest notched, tapered, chamfered, peaked.
        private static void PaviseOutline(int shape, float a, float w, float h, ref float x, ref float y)
        {
            float sx = math.sin(a), cy = math.cos(a);
            x = math.sign(sx) * math.pow(math.abs(sx), 0.35f) * w;
            y = math.sign(cy) * math.pow(math.abs(cy), 0.35f) * h;
            switch (shape)
            {
                case 1: if (y > 0f) y = cy * h; break;
                case 2: if (y > 0f && math.abs(x) < w * 0.3f) y -= h * 0.16f; break;
                case 3: if (y < 0f) x *= 1f + y / h * 0.3f; break;
                case 4:
                    float over = math.abs(x) / w + math.abs(y) / h - 1.6f;
                    if (over > 0f) { x *= 1f - over * 0.35f; y *= 1f - over * 0.35f; }
                    break;
                case 5: if (y > 0f) y += (1f - math.abs(x) / w) * h * 0.15f; break;
            }
        }

        // A planted pavise: a prop leg behind and two ground spikes along the bottom edge.
        private static void PaviseStand(Kit g, float w, float hy)
        {
            g.Tube(new float3(0f, hy * 0.3f, -0.03f), new float3(0f, -hy * 1.02f, -0.32f), 0.014f, 0.012f, 5, g.Pal.Wrap);
            for (int side = -1; side <= 1; side += 2)
                g.Spike(new float3(side * w * 0.6f, -hy * 0.92f, 0f), new float3(side * w * 0.6f, -hy * 1.12f, 0f), 0.014f, 4, g.Pal.Metal);
        }

        // ---------------------------------------------------------------- Grimoire: 封面, 中心飾, 書角／書口, 封面紋章

        private static void BuildGrimoire(Kit g)
        {
            GearLookSpec s = g.Spec;
            float h = g.Len * 0.5f;
            float w = h * 0.72f * s.Width;
            float t = 0.045f * s.Thickness;
            int shape = g.V(0);
            switch (shape)
            {
                case 2: w *= 0.75f; break;        // tall narrow
                case 3: w *= 1.15f; t *= 1.6f; break; // squat tome
            }

            float cover = 0.006f;
            float fz = t * 0.5f;
            // Pages inset from the covers on the three open edges; the spine runs down the -X side.
            g.Box(new float3(w * 0.02f, 0f, 0f), new float3(w * 0.96f, h * 0.95f, t * 0.5f - cover), PageCream);
            g.Box(new float3(0f, 0f, fz - cover * 0.5f), new float3(w, h, cover * 0.5f), g.Pal.Main);
            g.Box(new float3(0f, 0f, -fz + cover * 0.5f), new float3(w, h, cover * 0.5f), g.Pal.Main);
            switch (shape)
            {
                case 1: // rounded spine
                    g.Tube(new float3(-w, -h, 0f), new float3(-w, h, 0f), t * 0.55f, t * 0.55f, 8, g.Pal.Second);
                    break;
                case 4: // raised spine bands
                    g.Box(new float3(-w, 0f, 0f), new float3(cover, h, t * 0.5f), g.Pal.Second);
                    for (int k = -2; k <= 2; k++)
                        g.Box(new float3(-w - cover, k * h * 0.35f, 0f), new float3(cover, h * 0.04f, t * 0.55f), g.Pal.Metal);
                    break;
                case 5: // wallet flap folding over the fore-edge
                    g.Box(new float3(-w, 0f, 0f), new float3(cover, h, t * 0.5f), g.Pal.Second);
                    g.Box(new float3(w + cover, 0f, 0f), new float3(cover, h * 0.9f, t * 0.5f + cover), g.Pal.Second);
                    g.Box(new float3(w * 0.85f, 0f, fz + cover), new float3(w * 0.18f, h * 0.7f, cover * 0.5f), g.Pal.Second);
                    break;
                default:
                    g.Box(new float3(-w, 0f, 0f), new float3(cover, h, t * 0.5f), g.Pal.Second);
                    break;
            }

            float z = fz + 0.002f;
            GrimoireEmblem(g, g.V(3), w, h, z);
            GrimoireEdge(g, g.V(2), w, h, t);
            GrimoireCentre(g, g.V(1), w, h, z);
            Cracks(g, new Plate(new float3(0f, 0f, z), Up, new float3(1f, 0f, 0f), Front, h * 0.7f, w * 0.7f));

            // Hand strap on the back cover so it reads as held in the shield slot.
            g.Box(new float3(0f, 0f, -fz - 0.012f), new float3(w * 0.5f, 0.012f, 0.008f), g.Pal.Wrap);
        }

        private static void GrimoireCentre(Kit g, int variant, float w, float h, float z)
        {
            float r = math.min(w, h) * 0.32f;
            var c = new float3(0f, 0f, z);
            switch (variant)
            {
                case 0: // set gem
                    g.Tube(c, c + Front * 0.006f, r * 0.7f, r * 0.6f, g.Sides, g.Pal.Metal);
                    g.Gem(c + Front * 0.006f, Front, r * 0.45f, r * 0.35f, g.Pal.Accent);
                    break;
                case 1: // eye
                    g.Ellipsoid(c, new float3(r, r * 0.55f, r * 0.2f), g.Pal.Edge);
                    g.Ball(c + Front * r * 0.15f, r * 0.28f, g.Pal.Accent);
                    break;
                case 2: // metal medallion
                    g.Tube(c, c + Front * 0.005f, r, r, 12, g.Pal.Metal);
                    g.Ring(c + Front * 0.006f, Front, r * 0.7f, r * 0.06f, 12, g.Pal.Accent);
                    break;
                case 3: // clasp across the fore-edge
                    g.Bar(new float3(w * 0.35f, 0f, z), new float3(w * 1.05f, 0f, z), h * 0.06f, 0.003f, Front, g.Pal.Wrap);
                    g.Box(new float3(w * 0.35f, 0f, z + 0.006f), new float3(r * 0.35f, r * 0.45f, 0.006f), g.Pal.Metal);
                    break;
                case 4: // rune circle
                    g.Ring(c, Front, r, r * 0.05f, 16, g.Pal.Accent);
                    g.Ring(c, Front, r * 0.65f, r * 0.04f, 12, g.Pal.Accent);
                    break;
                default: // star sigil
                    for (int k = 0; k < 5; k++)
                    {
                        float a0 = k * 2f * math.PI / 5f, a1 = (k + 2) * 2f * math.PI / 5f;
                        g.Bar(c + new float3(math.sin(a0), math.cos(a0), 0f) * r, c + new float3(math.sin(a1), math.cos(a1), 0f) * r,
                            r * 0.05f, 0.002f, Front, g.Pal.Accent);
                    }
                    break;
            }
        }

        private static void GrimoireEdge(Kit g, int variant, float w, float h, float t)
        {
            float fz = t * 0.5f;
            switch (variant)
            {
                case 0: // metal corner caps
                    for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                        g.Box(new float3(sx * w * 0.9f, sy * h * 0.9f, 0f), new float3(w * 0.12f, h * 0.1f, fz + 0.003f), g.Pal.Metal);
                    break;
                case 1: // studs on the cover
                    for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                        g.Ball(new float3(sx * w * 0.8f, sy * h * 0.85f, fz), 0.008f, g.Pal.Edge);
                    break;
                case 2: // bookmark ribbons hanging below
                    for (int k = 0; k < 2; k++)
                    {
                        float x = -w * 0.3f + k * w * 0.25f;
                        g.Bar(new float3(x, -h * 0.9f, 0f), new float3(x + 0.01f, -h * 1.35f, 0f), 0.006f, 0.001f, Front, k == 0 ? g.Pal.Accent : g.Pal.Second);
                    }
                    break;
                case 3: // chain from the spine
                    Chain(g, new float3(-w, h * 0.8f, 0f), new float3(-w * 1.1f, -h * 0.6f, -0.04f), 0.008f, 8);
                    break;
                case 4: // straps wrapped round the covers
                    for (int k = -1; k <= 1; k += 2)
                        g.Box(new float3(0f, k * h * 0.5f, 0f), new float3(w * 1.02f, h * 0.05f, fz + 0.004f), g.Pal.Wrap);
                    break;
                default: // gilt page edges
                    g.Box(new float3(w * 0.98f, 0f, 0f), new float3(0.002f, h * 0.95f, fz * 0.8f), g.Pal.Accent);
                    g.Box(new float3(0f, h * 0.95f, 0f), new float3(w * 0.96f, 0.002f, fz * 0.8f), g.Pal.Accent);
                    g.Box(new float3(0f, -h * 0.95f, 0f), new float3(w * 0.96f, 0.002f, fz * 0.8f), g.Pal.Accent);
                    break;
            }
        }

        private static void GrimoireEmblem(Kit g, int variant, float w, float h, float z)
        {
            var face = new Plate(new float3(0f, 0f, z), Up, new float3(1f, 0f, 0f), Front, h * 0.75f, w * 0.75f);
            Color a = g.Pal.Accent;
            float bw = math.max(0.004f, w * 0.03f);
            switch (variant)
            {
                case 0: Engrave(g, face, g.Spec.Motif.Region, 0, a); break;
                case 1: Engrave(g, face, g.Spec.Motif.Region, 1, a); break;
                case 2: // border frame
                    g.Bar(new float3(-w * 0.82f, h * 0.85f, z), new float3(w * 0.82f, h * 0.85f, z), bw, 0.002f, Front, a);
                    g.Bar(new float3(-w * 0.82f, -h * 0.85f, z), new float3(w * 0.82f, -h * 0.85f, z), bw, 0.002f, Front, a);
                    g.Bar(new float3(-w * 0.82f, -h * 0.85f, z), new float3(-w * 0.82f, h * 0.85f, z), bw, 0.002f, Front, a);
                    g.Bar(new float3(w * 0.82f, -h * 0.85f, z), new float3(w * 0.82f, h * 0.85f, z), bw, 0.002f, Front, a);
                    break;
                case 3: // cross
                    g.Bar(new float3(0f, -h * 0.8f, z), new float3(0f, h * 0.8f, z), bw, 0.002f, Front, a);
                    g.Bar(new float3(-w * 0.7f, h * 0.25f, z), new float3(w * 0.7f, h * 0.25f, z), bw, 0.002f, Front, a);
                    break;
                case 4: // roundel with title bar
                    g.Ring(new float3(0f, 0f, z), Front, math.min(w, h) * 0.62f, bw, 14, a);
                    g.Bar(new float3(-w * 0.5f, h * 0.75f, z), new float3(w * 0.5f, h * 0.75f, z), bw * 1.5f, 0.002f, Front, g.Pal.Second);
                    break;
                default: // diagonal bands
                    g.Bar(new float3(-w * 0.8f, -h * 0.8f, z), new float3(w * 0.8f, h * 0.8f, z), bw, 0.002f, Front, a);
                    g.Bar(new float3(w * 0.8f, -h * 0.8f, z), new float3(-w * 0.8f, h * 0.8f, z), bw, 0.002f, Front, a);
                    break;
            }
        }
    }
}
