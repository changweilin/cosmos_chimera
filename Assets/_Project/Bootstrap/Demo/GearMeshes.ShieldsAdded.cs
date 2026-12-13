using Unity.Mathematics;
using UnityEngine;


namespace Cosmimera.Bootstrap.Demo
{
    // Special shields of crafting.md#製造擴充 (Q-A41). Slots follow gear-looks.md#部件槽 for 盾: 盾體, 盾心, 盾緣, 紋章.
    // Each mechanic is drawn so it reads at a glance: spikes for thorns, a polished disc for the mirror, a stand for the
    // planted pavise. The grimoire maps the same four slots onto a book: cover, centre piece, corners/edge, cover emblem.
    // PA-21: Clash Royale sculptural miniature upgrade — beveled mirror crowns, chunky pavise hardware,
    // thickened grimoire covers/spines/corner caps with 1-step bevel highlights and 3-tier layered parchment pages.
    public static partial class GearMeshes
    {
        private enum ShieldForm
        {
            Plain,
            Spiked,
            Mirror,
            Pavise,
        }


        // Crisp anime mirror-sky silver and warm parchment ivory for unmistakable combat-distance reads.
        private static readonly Color MirrorSilver = new Color(0.90f, 0.94f, 0.99f);
        private static readonly Color MirrorCrownHighlight = new Color(0.98f, 0.99f, 1.00f);
        private static readonly Color PageCream = new Color(0.95f, 0.90f, 0.77f);
        private static readonly Color PageHighlight = new Color(0.99f, 0.96f, 0.86f);
        private static readonly Color PageGrooveShadow = new Color(0.74f, 0.67f, 0.54f);
        private static readonly Color BackCoverShadow = new Color(0.18f, 0.16f, 0.24f);


        private static void BuildSpikedShield(Kit g) => BuildShield(g, ShieldForm.Spiked);


        private static void BuildMirrorShield(Kit g) => BuildShield(g, ShieldForm.Mirror);


        private static void BuildPavise(Kit g) => BuildShield(g, ShieldForm.Pavise);


        private static void FaceSpikes(Kit g, float w, float hy, float z)
        {
            const int n = 8;
            Color spikeHi = WarmRidgeHighlight(g.Pal.Edge, 0.24f);
            Color collarAo = CoolSteelAo(g.Pal.Metal, 0.30f);
            for (int k = 0; k < n; k++)
            {
                float a = (k + 0.5f) * 2f * math.PI / n;
                var at = new float3(math.cos(a) * w * 0.55f, math.sin(a) * hy * 0.55f, z);
                g.Tube(at - Front * 0.002f, at + Front * 0.007f, 0.018f, 0.015f, 6, collarAo);
                g.Spike(at + Front * 0.005f, at + Front * 0.064f, 0.0145f, 4, spikeHi);
            }
        }


        // 盾心 on a mirror shield is the mirror itself and its frame.
        // PA-21: Recessed cool-AO bezel + 1-step chamfered mirror crown highlight for crisp 6–12m top-down gleam.
        private static void MirrorFace(Kit g, int variant, float w, float hy, float bulge)
        {
            float r = math.min(w, hy) * 0.45f;
            var c = new float3(0f, 0f, bulge + 0.004f);
            Color bezelAo = CoolSteelAo(g.Pal.Metal, 0.30f);
            Color metalHi = WarmRidgeHighlight(g.Pal.Metal, 0.20f);
            Color edgeHi = WarmRidgeHighlight(g.Pal.Edge, 0.25f);


            void EmitBeveledMirror(float radius, int sides)
            {
                g.Tube(c - Front * 0.002f, c + Front * 0.007f, radius * 1.07f, radius * 1.02f, sides, bezelAo);
                g.Tube(c + Front * 0.002f, c + Front * 0.009f, radius, radius, sides, MirrorSilver);
                g.Tube(c + Front * 0.009f, c + Front * 0.013f, radius, radius * 0.90f, sides, MirrorCrownHighlight);
            }


            switch (variant)
            {
                case 0: // plain beveled disc
                    EmitBeveledMirror(r, 16);
                    break;
                case 1: // framed disc with chunky beveled metal ring & warm inner crown lip
                    EmitBeveledMirror(r, 16);
                    g.Ring(c + Front * 0.009f, Front, r * 1.03f, r * 0.10f, 16, metalHi);
                    g.Ring(c + Front * 0.013f, Front, r * 0.92f, r * 0.032f, 16, edgeHi);
                    break;
                case 2: // studded frame
                    EmitBeveledMirror(r, 16);
                    for (int k = 0; k < 8; k++)
                        g.Ball(c + new float3(math.cos(k * math.PI / 4f), math.sin(k * math.PI / 4f), 0f) * r * 1.07f + Front * 0.009f, r * 0.088f, edgeHi);
                    break;
                case 3: // octagonal glass with crisp beveled bezel
                    EmitBeveledMirror(r * 1.06f, 8);
                    g.Ring(c + Front * 0.011f, Front, r * 1.07f, r * 0.065f, 8, edgeHi);
                    break;
                case 4: // sunburst rays around the beveled disc
                    EmitBeveledMirror(r * 0.82f, 16);
                    Color rayHi = WarmRidgeHighlight(g.Pal.Accent, 0.22f);
                    for (int k = 0; k < 12; k++)
                    {
                        var d = new float3(math.cos(k * math.PI / 6f), math.sin(k * math.PI / 6f), 0f);
                        g.Bar(c + d * r * 0.86f + Front * 0.006f, c + d * r * 1.28f + Front * 0.006f, r * 0.050f, 0.0035f, Front, rayHi);
                    }
                    break;
                default: // concentric glass rings
                    EmitBeveledMirror(r, 16);
                    g.Ring(c + Front * 0.013f, Front, r * 0.62f, r * 0.062f, 14, metalHi);
                    g.Ring(c + Front * 0.014f, Front, r * 0.32f, r * 0.050f, 12, edgeHi);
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


        // A planted pavise: chunky prop leg behind, beveled lower foot brace, and two heroic ground spikes.
        private static void PaviseStand(Kit g, float w, float hy)
        {
            g.Tube(new float3(0f, hy * 0.3f, -0.032f), new float3(0f, -hy * 1.02f, -0.32f), 0.017f, 0.0145f, 5, CoolSteelAo(g.Pal.Wrap, 0.22f));
            g.BevelSlab(new float3(-w * 0.64f, -hy * 0.90f, -0.018f), new float3(w * 0.64f, -hy * 0.90f, -0.018f),
                0.014f, 0.010f, -Front, CoolSteelAo(g.Pal.Metal, 0.26f), 0.22f);
            Color spikeHi = WarmRidgeHighlight(g.Pal.Edge, 0.22f);
            for (int side = -1; side <= 1; side += 2)
                g.Spike(new float3(side * w * 0.6f, -hy * 0.92f, 0f), new float3(side * w * 0.6f, -hy * 1.13f, 0f), 0.017f, 4, spikeHi);
        }


        // ---------------------------------------------------------------- Grimoire: 封面, 中心飾, 書角／書口, 封面紋章


        private static void BuildGrimoire(Kit g)
        {
            GearLookSpec s = g.Spec;
            float h = g.Len * 0.5f;
            float w = h * 0.72f * s.Width;
            // PA-21: +16% heroic tome bulk & thickened beveled covers for unmistakable top-down 6–12m spellbook silhouette.
            float t = 0.052f * s.Thickness;
            int shape = g.V6(0);
            switch (shape)
            {
                case 2: w *= 0.75f; break;            // tall narrow
                case 3: w *= 1.15f; t *= 1.6f; break; // squat tome
            }


            float cover = 0.0072f;
            float fz = t * 0.5f;
            float pageHalfZ = math.max(0.004f, fz - cover);


            // PA-21: 3-tier layered parchment page block (dark inner groove core + 3 stepped cream/ivory page signatures)
            // so the fore-edge, head, and tail clearly read as stacked pages at 6–12m.
            g.Box(new float3(w * 0.015f, 0f, 0f), new float3(w * 0.935f, h * 0.93f, pageHalfZ * 0.96f), PageGrooveShadow);
            float tierHalfZ = pageHalfZ * 0.23f;
            g.Box(new float3(w * 0.025f, 0f, -pageHalfZ * 0.66f), new float3(w * 0.965f, h * 0.955f, tierHalfZ), PageCream);
            g.Box(new float3(w * 0.032f, 0f, 0f), new float3(w * 0.972f, h * 0.960f, tierHalfZ * 1.05f), PageHighlight);
            g.Box(new float3(w * 0.025f, 0f, pageHalfZ * 0.66f), new float3(w * 0.965f, h * 0.955f, tierHalfZ), PageCream);


            // 1-step chamfered front & back covers with warm crown sheen and cool-AO back cover.
            BevelPlate(g, new float3(0f, 0f, fz - cover * 0.45f), new float3(w, h, cover * 0.56f), WarmRidgeHighlight(g.Pal.Main, 0.12f), bevel: 0.24f);
            BevelPlate(g, new float3(0f, 0f, -fz + cover * 0.45f), new float3(w, h, cover * 0.56f),
                Color.Lerp(CoolSteelAo(g.Pal.Main, 0.24f), BackCoverShadow, 0.18f), bevel: 0.24f);


            Color spineAo = CoolSteelAo(g.Pal.Second, 0.20f);
            Color metalHi = WarmRidgeHighlight(g.Pal.Metal, 0.22f);
            switch (shape)
            {
                case 1: // chunky rounded spine with warm metal endcaps
                    g.Tube(new float3(-w, -h, 0f), new float3(-w, h, 0f), t * 0.62f, t * 0.62f, 8, g.Pal.Second);
                    g.Tube(new float3(-w, h * 0.88f, 0f), new float3(-w, h * 1.01f, 0f), t * 0.65f, t * 0.60f, 8, metalHi);
                    g.Tube(new float3(-w, -h * 1.01f, 0f), new float3(-w, -h * 0.88f, 0f), t * 0.60f, t * 0.65f, 8, metalHi);
                    break;
                case 4: // thick beveled spine with raised metallic ribs
                    BevelPlate(g, new float3(-w, 0f, 0f), new float3(cover * 1.25f, h, fz * 1.04f), spineAo, bevel: 0.22f);
                    for (int k = -2; k <= 2; k++)
                        BevelPlate(g, new float3(-w - cover * 1.05f, k * h * 0.35f, 0f), new float3(cover * 1.25f, h * 0.052f, fz * 1.14f), metalHi, bevel: 0.24f);
                    break;
                case 5: // thick beveled wallet flap folding over the fore-edge
                    BevelPlate(g, new float3(-w, 0f, 0f), new float3(cover * 1.22f, h, fz * 1.04f), spineAo, bevel: 0.22f);
                    BevelPlate(g, new float3(w + cover * 1.05f, 0f, 0f), new float3(cover * 1.20f, h * 0.90f, fz + cover * 1.15f), g.Pal.Second, bevel: 0.22f);
                    BevelPlate(g, new float3(w * 0.84f, 0f, fz + cover * 1.05f), new float3(w * 0.20f, h * 0.70f, cover * 0.60f),
                        WarmRidgeHighlight(g.Pal.Second, 0.14f), bevel: 0.24f);
                    break;
                default: // thick beveled spine with subtle double binding ribs
                    BevelPlate(g, new float3(-w, 0f, 0f), new float3(cover * 1.25f, h, fz * 1.04f), g.Pal.Second, bevel: 0.22f);
                    for (int side = -1; side <= 1; side += 2)
                        BevelPlate(g, new float3(-w - cover * 0.85f, side * h * 0.42f, 0f), new float3(cover * 0.75f, h * 0.045f, fz * 1.08f), spineAo, bevel: 0.22f);
                    break;
            }


            float z = fz + 0.0032f;
            GrimoireEmblem(g, g.V6(3), w, h, z);
            GrimoireEdge(g, g.V6(2), w, h, t);
            GrimoireCentre(g, g.V6(1), w, h, z);
            Cracks(g, new Plate(new float3(0f, 0f, z), Up, new float3(1f, 0f, 0f), Front, h * 0.7f, w * 0.7f));


            // Hand strap on the back cover so it reads as held in the shield slot.
            BevelPlate(g, new float3(0f, 0f, -fz - 0.013f), new float3(w * 0.52f, 0.014f, 0.010f), CoolSteelAo(g.Pal.Wrap, 0.20f), bevel: 0.22f);
        }


        private static void GrimoireCentre(Kit g, int variant, float w, float h, float z)
        {
            // PA-21: +15% centerpiece heroic presence with warm highlight + cool bezel AO.
            float r = math.min(w, h) * 0.35f;
            var c = new float3(0f, 0f, z);
            Color accentHi = WarmRidgeHighlight(g.Pal.Accent, 0.20f);
            Color metalAo = CoolSteelAo(g.Pal.Metal, 0.28f);
            Color edgeHi = WarmRidgeHighlight(g.Pal.Edge, 0.25f);
            switch (variant)
            {
                case 0: // set gem in dark-steel bezel
                    g.Tube(c - Front * 0.001f, c + Front * 0.008f, r * 0.76f, r * 0.64f, g.Sides, metalAo);
                    g.Gem(c + Front * 0.008f, Front, r * 0.50f, r * 0.44f, accentHi);
                    break;
                case 1: // sculpted eye with AO rim
                    g.Ring(c + Front * 0.002f, Front, r * 0.80f, r * 0.075f, 12, metalAo);
                    g.Ellipsoid(c + Front * 0.002f, new float3(r, r * 0.58f, r * 0.25f), Color.Lerp(edgeHi, Color.white, 0.45f));
                    g.Ball(c + Front * r * 0.18f, r * 0.31f, accentHi);
                    break;
                case 2: // chunky beveled metal medallion
                    g.Tube(c, c + Front * 0.008f, r * 1.04f, r * 0.95f, 12, WarmRidgeHighlight(g.Pal.Metal, 0.18f));
                    g.Ring(c + Front * 0.009f, Front, r * 0.72f, r * 0.078f, 12, accentHi);
                    break;
                case 3: // heavy clasp across the fore-edge
                    g.Bar(new float3(w * 0.35f, 0f, z), new float3(w * 1.07f, 0f, z), h * 0.074f, 0.0045f, Front, g.Pal.Wrap);
                    BevelPlate(g, new float3(w * 0.35f, 0f, z + 0.007f), new float3(r * 0.40f, r * 0.50f, 0.0085f), edgeHi, bevel: 0.24f);
                    break;
                case 4: // high-readability double rune circle
                    g.Ring(c + Front * 0.002f, Front, r, r * 0.068f, 16, accentHi);
                    g.Ring(c + Front * 0.002f, Front, r * 0.65f, r * 0.052f, 12, accentHi);
                    break;
                default: // bold beveled star sigil
                    for (int k = 0; k < 5; k++)
                    {
                        float a0 = k * 2f * math.PI / 5f, a1 = (k + 2) * 2f * math.PI / 5f;
                        g.Bar(c + new float3(math.sin(a0), math.cos(a0), 0f) * r, c + new float3(math.sin(a1), math.cos(a1), 0f) * r,
                            r * 0.066f, 0.0038f, Front, accentHi);
                    }
                    break;
            }
        }


        private static void GrimoireEdge(Kit g, int variant, float w, float h, float t)
        {
            float fz = t * 0.5f;
            Color metalHi = WarmRidgeHighlight(g.Pal.Metal, 0.22f);
            Color edgeHi = WarmRidgeHighlight(g.Pal.Edge, 0.26f);
            switch (variant)
            {
                case 0: // PA-21: chunky 1-step beveled metal corner caps (+18%) with front rivets
                    for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        BevelPlate(g, new float3(sx * w * 0.89f, sy * h * 0.89f, 0f),
                            new float3(w * 0.145f, h * 0.125f, fz + 0.0055f), metalHi, bevel: 0.24f);
                        var rv = new float3(sx * w * 0.85f, sy * h * 0.85f, fz + 0.005f);
                        g.Tube(rv, rv + Front * 0.0045f, 0.0065f, 0.0045f, 6, edgeHi);
                    }
                    break;
                case 1: // heroic studs on the cover with AO collars
                    Color collarAo = CoolSteelAo(g.Pal.Metal, 0.30f);
                    for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        var pt = new float3(sx * w * 0.80f, sy * h * 0.85f, fz);
                        g.Tube(pt - Front * 0.001f, pt + Front * 0.003f, 0.0125f, 0.0105f, 6, collarAo);
                        g.Ball(pt + Front * 0.003f, 0.0105f, edgeHi);
                    }
                    break;
                case 2: // bolder bookmark ribbons hanging below
                    for (int k = 0; k < 2; k++)
                    {
                        float x = -w * 0.3f + k * w * 0.25f;
                        g.Bar(new float3(x, -h * 0.9f, 0f), new float3(x + 0.012f, -h * 1.35f, 0f), 0.0085f, 0.0022f, Front,
                            k == 0 ? WarmRidgeHighlight(g.Pal.Accent, 0.18f) : g.Pal.Second);
                    }
                    break;
                case 3: // slightly chunkier chain from the spine
                    Chain(g, new float3(-w, h * 0.8f, 0f), new float3(-w * 1.1f, -h * 0.6f, -0.04f), 0.0098f, 8);
                    break;
                case 4: // beveled straps wrapped round the covers with metallic buckles
                    for (int k = -1; k <= 1; k += 2)
                    {
                        BevelPlate(g, new float3(0f, k * h * 0.5f, 0f), new float3(w * 1.04f, h * 0.062f, fz + 0.006f), g.Pal.Wrap, bevel: 0.22f);
                        BevelPlate(g, new float3(w * 0.68f, k * h * 0.5f, fz + 0.0065f), new float3(w * 0.09f, h * 0.075f, 0.0045f), edgeHi, bevel: 0.24f);
                    }
                    break;
                default: // shimmering beveled gilt page edges
                    Color giltHi = WarmRidgeHighlight(g.Pal.Accent, 0.28f);
                    g.Box(new float3(w * 0.985f, 0f, 0f), new float3(0.0038f, h * 0.955f, fz * 0.80f), giltHi);
                    g.Box(new float3(0f, h * 0.955f, 0f), new float3(w * 0.965f, 0.0038f, fz * 0.80f), giltHi);
                    g.Box(new float3(0f, -h * 0.955f, 0f), new float3(w * 0.965f, 0.0038f, fz * 0.80f), giltHi);
                    break;
            }
        }


        private static void GrimoireEmblem(Kit g, int variant, float w, float h, float z)
        {
            var face = new Plate(new float3(0f, 0f, z), Up, new float3(1f, 0f, 0f), Front, h * 0.75f, w * 0.75f);
            // PA-21: +18% emblem bar thickness & 1-step crown relief with warm highlight for 6–12m readability.
            Color a = WarmRidgeHighlight(g.Pal.Accent, 0.18f);
            float bw = math.max(0.0055f, w * 0.040f);
            const float bd = 0.0034f;
            switch (variant)
            {
                case 0: Engrave(g, face, g.Spec.Motif.Region, 0, a); break;
                case 1: Engrave(g, face, g.Spec.Motif.Region, 1, a); break;
                case 2: // beveled border frame
                    g.Bar(new float3(-w * 0.82f, h * 0.85f, z), new float3(w * 0.82f, h * 0.85f, z), bw, bd, Front, a);
                    g.Bar(new float3(-w * 0.82f, -h * 0.85f, z), new float3(w * 0.82f, -h * 0.85f, z), bw, bd, Front, a);
                    g.Bar(new float3(-w * 0.82f, -h * 0.85f, z), new float3(-w * 0.82f, h * 0.85f, z), bw, bd, Front, a);
                    g.Bar(new float3(w * 0.82f, -h * 0.85f, z), new float3(w * 0.82f, h * 0.85f, z), bw, bd, Front, a);
                    break;
                case 3: // cross
                    g.Bar(new float3(0f, -h * 0.8f, z), new float3(0f, h * 0.8f, z), bw, bd, Front, a);
                    g.Bar(new float3(-w * 0.7f, h * 0.25f, z), new float3(w * 0.7f, h * 0.25f, z), bw, bd, Front, a);
                    break;
                case 4: // roundel with title bar
                    g.Ring(new float3(0f, 0f, z), Front, math.min(w, h) * 0.62f, bw * 1.15f, 14, a);
                    g.Bar(new float3(-w * 0.5f, h * 0.75f, z), new float3(w * 0.5f, h * 0.75f, z), bw * 1.65f, bd, Front, WarmRidgeHighlight(g.Pal.Second, 0.14f));
                    break;
                default: // diagonal bands
                    g.Bar(new float3(-w * 0.8f, -h * 0.8f, z), new float3(w * 0.8f, h * 0.8f, z), bw, bd, Front, a);
                    g.Bar(new float3(w * 0.8f, -h * 0.8f, z), new float3(-w * 0.8f, h * 0.8f, z), bw, bd, Front, a);
                    break;
            }
        }
    }
}