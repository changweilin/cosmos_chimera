using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;


namespace Cosmimera.Bootstrap.Demo
{
    // Weapons. Slot indices follow gear-looks.md#部件槽 in table order for the kind's family (GearLooks.FamilyOf).
    public static partial class GearMeshes
    {
        private static readonly float3 Up = new float3(0f, 1f, 0f);
        private static readonly float3 Front = new float3(0f, 0f, 1f);


        // ---------------------------------------------------------------- Blade family: 刃身, 護手, 握柄, 柄頭, 刃面紋樣


        private static void BuildSword(Kit g)
        {
            GearLookSpec s = g.Spec;
            bool great = s.Kind == GearKind.Greatsword, dagger = s.Kind == GearKind.Dagger;
            float grip = great ? 0.3f : dagger ? 0.1f : 0.16f;
            float bladeW = (great ? 0.105f : dagger ? 0.036f : 0.064f) * s.Width;
            float gr = great ? 0.027f : 0.019f;
            Grip(g, g.V6(2), 0f, grip, gr * 1.12f);
            Pommel(g, g.V6(3), new float3(0f, -0.025f, 0f), great ? 0.038f : 0.031f);
            Guard(g, g.V6(1), grip + 0.012f, bladeW * 2.85f + 0.046f);
            // PA-21: Chunky chamfered guard bolster catches top bevel light at 6-12m.
            float3 crest = Up * (grip + 0.014f);
            g.BevelSlab(crest - Up * gr * 1.5f, crest + Up * gr * 1.5f, bladeW + 0.012f, gr * 1.45f, Front, g.Pal.Second, 0.28f);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float3 normal = Front * sign;
                g.Tube(crest + normal * gr, crest + normal * gr * 1.9f, gr * 2.4f, gr * 1.9f, 4, g.Trim);
                g.Gem(crest + normal * gr * 1.9f, normal, gr * 1.35f, gr * 0.72f, g.Pal.Accent);
            }
            BladeAlong(g, new float3(0f, grip + 0.03f, 0f), Up, g.Len - grip - 0.03f, bladeW, g.V6(0), s.Curvature, g.V6(4));
            EraFlourish(g, new float3(0f, grip + 0.024f, 0f), bladeW * 0.45f, 0.02f);
        }


        // Katar / fist-blade, modelled in the glove frame (wrist at the origin, +Y along the fingers, palm across X) because
        // the fist closes on bars across the palm and the blade punches straight out of the knuckles; a sword-frame grip
        // along +Y made it read as a short dagger. Slots: blade, knuckle guard, cross grip, rail-end caps (柄頭), blade face.
        private static void BuildFistKatar(Kit g)
        {
            GearLookSpec s = g.Spec;
            const float railBack = -0.09f, gripY = 0.055f, knuckle = 0.1f;
            float sideX = 0.05f * s.Width; // clears a closed adult fist
            for (int side = -1; side <= 1; side += 2)
            {
                g.Bar(new float3(side * sideX, railBack, 0f), new float3(side * sideX, knuckle, 0f),
                    0.011f, 0.004f, new float3(side, 0f, 0f), g.Pal.Metal);
                Pommel(g, g.V6(3), new float3(side * sideX, railBack, 0f), 0.013f);
            }


            GripAcross(g, g.V6(2), gripY, sideX, 0.012f);
            Guard(g, g.V6(1), knuckle, sideX * 2.4f);
            float bladeW = 0.038f * s.Width;
            float bladeLen = math.max(0.12f, g.Len - knuckle - 0.015f);
            BladeAlong(g, new float3(0f, knuckle + 0.015f, 0f), Up, bladeLen, bladeW, g.V6(0), s.Curvature * 0.25f, g.V6(4));
            EraFlourish(g, new float3(0f, knuckle + 0.008f, 0f), bladeW * 0.4f, 0.018f);
        }


        // REQ: gear-looks.md#部件槽 (握柄) — the katar's grip spans its two rails across the palm.
        private static void GripAcross(Kit g, int variant, float y, float halfSpan, float r)
        {
            Color wrap = Color.Lerp(g.Pal.Wrap, g.Pal.Edge, g.Spec.Age * 0.35f);
            var a = new float3(-halfSpan, y, 0f);
            var b = new float3(halfSpan, y, 0f);
            var dy = new float3(0f, r * 1.6f, 0f);
            switch (variant)
            {
                case 0: // single wrapped bar
                    g.Tube(a, b, r, r, g.Sides, wrap);
                    break;
                case 1: // paired bars, the classic katar
                    g.Tube(a - dy, b - dy, r * 0.8f, r * 0.8f, g.Sides, wrap);
                    g.Tube(a + dy, b + dy, r * 0.8f, r * 0.8f, g.Sides, wrap);
                    break;
                case 2: // turned bar swelling under the fingers
                    g.Tube(a, new float3(0f, y, 0f), r * 0.8f, r * 1.3f, g.Sides, g.Pal.Second);
                    g.Tube(new float3(0f, y, 0f), b, r * 1.3f, r * 0.8f, g.Sides, g.Pal.Second);
                    break;
                case 3: // bar with metal ferrules where it meets the rails
                    g.Tube(a, b, r, r, g.Sides, wrap);
                    for (int side = -1; side <= 1; side += 2)
                        g.Tube(new float3(side * halfSpan * 0.7f, y, 0f), new float3(side * halfSpan * 0.95f, y, 0f), r * 1.25f, r * 1.25f, g.Sides, g.Pal.Metal);
                    break;
                case 4: // three thin bars
                    for (int k = -1; k <= 1; k++)
                        g.Tube(a + dy * k * 1.2f, b + dy * k * 1.2f, r * 0.55f, r * 0.55f, g.Sides, k == 0 ? g.Pal.Metal : wrap);
                    break;
                default: // fine wire binding
                    g.Tube(a, b, r, r, g.Sides, g.Pal.Second);
                    for (int k = 0; k < 7; k++)
                    {
                        float x = math.lerp(-halfSpan, halfSpan, (k + 0.5f) / 7f);
                        g.Tube(new float3(x - 0.0025f, y, 0f), new float3(x + 0.0025f, y, 0f), r * 1.1f, r * 1.1f, 6, g.Pal.Edge);
                    }
                    break;
            }


            if (g.Era == ArchEra.Primal) g.Bar(a + dy, b - dy, r * 0.3f, r * 0.15f, Front, g.Pal.Wrap);
        }


        private static void BuildTwinblade(Kit g)
        {
            GearLookSpec s = g.Spec;
            float half = g.Len * 0.5f;
            float haft = half * 0.45f;
            Grip(g, g.V6(2), -haft, haft, 0.026f);
            float w = 0.062f * s.Width;
            for (int end = -1; end <= 1; end += 2)
            {
                float y = end * haft;
                Guard(g, g.V6(1), y, w * 2.4f);
                // Only the upper blade carries the face treatment: both would double the triangle count for one look.
                BladeAlong(g, new float3(0f, y, 0f), new float3(0f, end, 0f), half - haft, w, g.V6(0), s.Curvature * end, end > 0 ? g.V6(4) : 0);
            }
            // The centre grip ornament takes the pommel slot: the twinblade has no butt.
            Pommel(g, g.V6(3), new float3(0f, 0f, 0.022f), 0.02f);
            EraFlourish(g, new float3(0f, haft * 0.5f, 0f), 0.022f, 0.06f);
        }


        private static void BuildAxe(Kit g)
        {
            GearLookSpec s = g.Spec;
            float len = Broken(g, g.Len);
            const float r = 0.024f;
            Haft(g, 0, -0.04f, len, r);
            Grip(g, g.V6(2), 0f, 0.2f, r);
            Pommel(g, g.V6(3), new float3(0f, -0.05f, 0f), r * 1.5f);
            if (len < g.Len * 0.9f) return; // the head broke off with the haft
            float headY = len - 0.11f * s.Width;
            AxeHead(g, g.V6(0), headY, s.Width * 1.22f, r, g.V6(4));
            Socket(g, g.V6(1), headY, r, 0.07f * s.Width);
            EraFlourish(g, new float3(0f, headY - 0.09f, 0f), r * 1.4f, 0.04f);
        }


        // (reach, bite, beard drop, back): back 0 none, 1 hammer poll, 2 second bit, 3 spike.
        private static readonly (float reach, float bite, float beard, int back)[] AxeShapes =
        {
            (0.16f, 0.13f, 0.06f, 0), // bearded
            (0.15f, 0.2f, 0.02f, 0),  // broad crescent
            (0.12f, 0.08f, 0f, 1),    // hatchet with poll
            (0.15f, 0.13f, 0f, 2),    // double bit
            (0.19f, 0.16f, 0.11f, 0), // hooked long beard
            (0.14f, 0.09f, 0f, 3),    // tomahawk with back spike
        };


        private static void AxeHead(Kit g, int shape, float headY, float size, float haftR, int face)
        {
            GearLookSpec s = g.Spec;
            (float reachN, float biteN, float beardN, int back) = AxeShapes[shape];
            float reach = reachN * size, bite = biteN * size * (1f + s.Curvature * 0.6f), beard = beardN * size;
            float thick = 0.02f * size * s.Thickness;
            // PA-26 rev 2: Smooth curved circular-arc crescent axe head (zero jaggedness / straight vertical bit).
            for (int side = 1; side >= (back == 2 ? -1 : 1); side -= 2)
            {
                float rr = side > 0 ? reach : reach * 0.76f;
                float bb = side > 0 ? bite : bite * 0.76f;
                float neckH = 0.052f * size;
                // Curved 6-step cheek loft tapering smoothly from haft socket into the curved bit.
                var cheekSecs = new (float3, float3, float3)[6];
                for (int k = 0; k < 6; k++)
                {
                    float u = k / 5f;
                    float x = side * rr * (0.04f + 0.88f * u);
                    float y = headY - beard * (u * u);
                    float halfH = math.lerp(neckH, bb * 0.96f, math.pow(u, 1.35f));
                    float halfZ = math.lerp(thick, 0.0022f, math.pow(u, 0.85f));
                    cheekSecs[k] = Sec(new float3(x, y, 0f), new float3(0f, halfH, 0f), new float3(0f, 0f, halfZ));
                }
                g.Loft(cheekSecs, g.Pal.Metal, notch: false);

                // Smooth 10-segment circular-arc honed cutting edge bowing gracefully from bottom beard to top horn.
                const int arcSegs = 10;
                float arcBow = rr * 0.20f;
                float cy = headY - beard;
                float3 prevPt = float3.zero;
                for (int i = 0; i <= arcSegs; i++)
                {
                    float sNorm = -1f + 2f * i / arcSegs; // -1 (bottom beard) .. +1 (top horn)
                    float angle = sNorm * 1.05f;
                    float ax = side * (rr * 0.90f + arcBow * math.cos(angle));
                    float ay = cy + bb * math.sin(angle) / math.sin(1.05f);
                    float3 pt = new float3(ax, ay, 0f);
                    if (i > 0)
                    {
                        float3 midPt = (prevPt + pt) * 0.5f;
                        float3 radDir = math.normalize(new float3(side * math.cos(angle), math.sin(angle) * 0.35f, 0f));
                        // Continuous curved beveled bit strip + bright honed edge
                        g.Bar(prevPt - radDir * (0.012f * size), pt - radDir * (0.012f * size),
                            0.014f * size, math.max(0.0022f, thick * 0.16f), radDir, g.Pal.Metal);
                        g.Bar(prevPt, pt, 0.0055f * size, 0.0022f, radDir, g.Pal.Edge);
                    }
                    prevPt = pt;
                }
            }
            if (back == 1) g.Box(new float3(-0.035f * size, headY, 0f), new float3(0.03f * size, 0.028f * size, 0.024f * size), g.Pal.Metal);
            else if (back == 3) g.Spike(new float3(-0.01f, headY, 0f), new float3(-0.1f * size, headY + 0.02f * size, 0f), 0.018f * size, 5, g.Pal.Metal);


            var cheek = new Plate(new float3(reach * 0.5f, headY - beard * 0.4f, thick * 0.65f), new float3(1f, 0f, 0f), Up, Front, reach * 0.28f, bite * 0.45f);
            switch (face)
            {
                case 1: Engrave(g, cheek, s.Motif.Region, 0, g.Pal.Accent); break;
                case 2: Engrave(g, cheek, s.Motif.Region, 1, g.Pal.Accent); break;
                case 3: // pierced eye
                    g.Ring(cheek.O, Front, bite * 0.25f, 0.004f, 8, Mul(g.Pal.Metal, 0.6f));
                    g.Tube(cheek.O - Front * thick, cheek.O + Front * 0.002f, bite * 0.22f, bite * 0.22f, 8, Soot);
                    break;
                case 4: // inlay band across the cheek
                    g.Bar(cheek.O - Up * bite * 0.6f, cheek.O + Up * bite * 0.6f, reach * 0.06f, 0.002f, Front, g.Pal.Accent);
                    break;
                case 5:
                    Engrave(g, cheek, s.Motif.Region, 0, g.Pal.Accent);
                    Engrave(g, new Plate(cheek.O - Front * thick * 1.3f, cheek.U, cheek.V, -Front, cheek.HalfU, cheek.HalfV), s.Motif.Region, 1, g.Pal.Accent);
                    break;
            }
            Cracks(g, cheek);
        }


        // Where the head meets the haft (the axe's 護手 slot).
        private static void Socket(Kit g, int variant, float y, float r, float h)
        {
            // PA-21: BevelSlab socket collars for crisp Clash Royale specular chamfers.
            switch (variant)
            {
                case 0:
                    g.BevelSlab(new float3(0f, y - h * 0.62f, 0f), new float3(0f, y + h * 0.62f, 0f), r * 1.78f, r * 1.78f, Front, g.Pal.Metal, 0.28f);
                    break;
                case 1: // langets down the haft
                    g.BevelSlab(new float3(0f, y - h * 0.56f, 0f), new float3(0f, y + h * 0.56f, 0f), r * 1.68f, r * 1.68f, Front, g.Pal.Metal, 0.26f);
                    for (int side = -1; side <= 1; side += 2)
                        g.BevelSlab(new float3(0f, y - h * 2.4f, side * r * 1.08f), new float3(0f, y - h * 0.4f, side * r * 1.08f), r * 0.58f, 0.0045f, new float3(0f, 0f, side), g.Pal.Metal, 0.24f);
                    break;
                case 2: // double collar
                    for (int k = -1; k <= 1; k += 2)
                        g.Tube(new float3(0f, y + k * h * 0.6f - 0.009f, 0f), new float3(0f, y + k * h * 0.6f + 0.009f, 0f), r * 1.68f, r * 1.68f, g.Sides, g.Pal.Accent);
                    break;
                case 3: // rivet row
                    g.BevelSlab(new float3(0f, y - h * 0.56f, 0f), new float3(0f, y + h * 0.56f, 0f), r * 1.68f, r * 1.68f, Front, g.Pal.Metal, 0.26f);
                    for (int k = -1; k <= 1; k++) g.Ball(new float3(0f, y + k * h * 0.3f, r * 1.72f), r * 0.38f, g.Pal.Edge);
                    break;
                case 4: // cord-wrapped socket
                    g.Tube(new float3(0f, y - h * 0.85f, 0f), new float3(0f, y + h * 0.65f, 0f), r * 1.55f, r * 1.45f, g.Sides, g.Pal.Wrap);
                    Lashing(g, y - h * 0.2f, r * 1.45f);
                    break;
                default: // finial cap
                    g.BevelSlab(new float3(0f, y - h * 0.56f, 0f), new float3(0f, y + h * 0.56f, 0f), r * 1.68f, r * 1.68f, Front, g.Pal.Metal, 0.26f);
                    g.Spike(new float3(0f, y + h * 0.52f, 0f), new float3(0f, y + h * 1.75f, 0f), r * 1.25f, 6, g.Pal.Edge);
                    break;
            }
        }


        private static void BuildSpear(Kit g)
        {
            GearLookSpec s = g.Spec;
            float len = Broken(g, g.Len);
            const float r = 0.026f;
            float headLen = 0.38f * s.Width;
            // Polearms are gripped near the middle: the origin is the hand, so the butt hangs below it.
            float butt = -g.Len * 0.35f;
            float top = g.Len + butt;
            float socket = top - headLen;
            Haft(g, 0, butt, math.min(socket, len + butt), r);
            Grip(g, g.V6(2), -0.1f, 0.12f, r);
            Pommel(g, g.V6(3), new float3(0f, butt, 0f), r * 1.3f);
            if (len < g.Len * 0.9f) return;
            g.Tube(new float3(0f, socket - 0.06f, 0f), new float3(0f, socket + 0.01f, 0f), r * 1.2f, r * 1.05f, g.Sides, g.Pal.Metal);
            SpearHead(g, g.V6(0), socket, headLen, 0.06f * s.Width, g.V6(4));
            SpearDeco(g, g.V6(1), socket - 0.06f, r);
            EraFlourish(g, new float3(0f, socket - 0.12f, 0f), r * 1.3f, 0.05f);
        }


        private static void SpearHead(Kit g, int shape, float socket, float headLen, float w, int face)
        {
            GearLookSpec s = g.Spec;
            var root = new float3(0f, socket, 0f);
            switch (shape)
            {
                case 0: // leaf
                    BladeAlong(g, root, Up, headLen, w, 0, 0f, face);
                    break;
                case 1: // long spike
                    BladeAlong(g, root, Up, headLen * 1.25f, w * 0.55f, 1, 0f, face);
                    break;
                case 2: // winged: lugs under a broad head
                    BladeAlong(g, root + Up * 0.03f, Up, headLen * 0.9f, w * 1.2f, 0, 0f, face);
                    for (int side = -1; side <= 1; side += 2)
                        g.Spike(root + Up * 0.03f, root + new float3(side * w * 2.2f, -0.02f, 0f), 0.008f, 4, g.Pal.Metal);
                    break;
                case 3: // halberd: point, axe blade and back hook
                    BladeAlong(g, root, Up, headLen, w * 0.6f, 1, 0f, face);
                    g.Loft(new[]
                    {
                        Sec(root + new float3(0f, 0.04f, 0f), new float3(0f, 0.05f, 0f), new float3(0f, 0f, 0.012f)),
                        Sec(root + new float3(0.16f * s.Width, 0.06f, 0f), new float3(0f, 0.09f * (1f + s.Curvature), 0f), new float3(0f, 0f, 0.002f)),
                    }, g.Pal.Metal, notch: true);
                    g.Spike(root + new float3(0f, 0.06f, 0f), root + new float3(-0.1f * s.Width, 0.02f, 0f), 0.012f, 4, g.Pal.Metal);
                    break;
                case 4: // trident
                    g.Box(root + Up * 0.02f, new float3(w * 2.2f, 0.01f, 0.01f), g.Pal.Metal);
                    for (int k = -1; k <= 1; k++)
                    {
                        float3 b = root + new float3(k * w * 2f, 0.02f, 0f);
                        BladeAlong(g, b, Up, headLen * (k == 0 ? 1f : 0.75f), w * 0.4f, 1, -k * s.Curvature * 0.3f, k == 0 ? face : 0);
                    }
                    break;
                default: // glaive: a long single-edged curved blade
                    BladeAlong(g, root, Up, headLen * 1.4f, w * 1.1f, 5, 0.6f + s.Curvature * 0.6f, face);
                    break;
            }
        }


        // Below the head (the spear's 護手 slot).
        private static void SpearDeco(Kit g, int variant, float y, float r)
        {
            switch (variant)
            {
                case 1: // crossbar lugs
                    g.Box(new float3(0f, y, 0f), new float3(r * 4f, r * 0.5f, r * 0.6f), g.Pal.Metal);
                    break;
                case 2: // horsehair tassel
                    g.Tube(new float3(0f, y, 0f), new float3(0f, y - 0.16f, 0f), r * 1.4f, r * 3.2f, 8, g.Pal.Accent);
                    break;
                case 3: // paired collars
                    for (int k = 0; k < 2; k++)
                        g.Tube(new float3(0f, y - 0.03f * k - 0.005f, 0f), new float3(0f, y - 0.03f * k + 0.005f, 0f), r * 1.4f, r * 1.4f, g.Sides, g.Pal.Accent);
                    break;
                case 4: // pennant
                    g.Box(new float3(0.07f, y - 0.05f, 0f), new float3(0.065f, 0.04f, 0.0015f), g.Pal.Main, 0f, -0.08f);
                    g.Spike(new float3(0.135f, y - 0.05f, 0f), new float3(0.19f, y - 0.07f, 0f), 0.03f, 3, g.Pal.Main);
                    break;
                case 5: // feather fan
                    for (int k = -1; k <= 1; k++)
                        g.Box(new float3(k * 0.015f, y - 0.06f, 0f), new float3(0.012f, 0.05f, 0.0015f), g.Pal.Accent, 0f, k * 0.35f);
                    break;
            }
        }


        // ---------------------------------------------------------------- Blunt family: 頭部, 柄, 握把纏繩, 配重


        private static void BuildBlunt(Kit g)
        {
            GearLookSpec s = g.Spec;
            bool two = s.Kind == GearKind.GreataxeHammer;
            float len = Broken(g, g.Len);
            float r = two ? 0.032f : 0.024f;
            Haft(g, g.V6(1), -0.04f, len, r);
            Grip(g, g.V6(2), 0f, two ? 0.45f : 0.22f, r);
            Pommel(g, g.V6(3), new float3(0f, -0.05f, 0f), r * 1.5f);
            if (len < g.Len * 0.9f) return;
            float size = (two ? 2f : 1.22f) * s.Width;
            float headY = len - (two ? 0.16f : 0.11f) * s.Width;
            int head = g.V6(0);
            if (two && head < 3)
            {
                // REQ: gear-looks.md#部件槽 — the greataxe-hammer type draws as a greataxe for the first half of its head shapes.
                AxeHead(g, head == 0 ? 3 : head == 1 ? 1 : 4, headY, size, r, head + 1);
                Socket(g, 0, headY, r, 0.07f * size);
            }
            else
            {
                BluntHead(g, two ? head - 3 + 6 : head, headY, size);
            }
            EraFlourish(g, new float3(0f, headY - 0.06f * size, 0f), r * 1.4f, 0.04f);
        }


        // Heads 0–5 are mace heads, 6–8 the great hammer heads.
        private static void BluntHead(Kit g, int head, float headY, float size)
        {
            float hr = 0.06f * size;
            Color m = g.Pal.Metal;
            var c = new float3(0f, headY + hr * 0.4f, 0f);
            switch (head)
            {
                case 0:
                    g.Ball(c, hr, m);
                    break;
                case 1: // box hammer
                    float3 end = new float3(hr, 0f, 0f);
                    g.BevelSlab(c - end * 1.9f, c + end * 1.9f, hr, hr, Front, m);
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        float3 side = end * sign;
                        g.BevelSlab(c + side * 1.14f, c + side * 1.48f, hr * 1.06f, hr * 1.06f, Front, g.Trim);
                        g.BevelSlab(c + side * 1.48f, c + side * 2f, hr * 1.14f, hr * 1.14f, Front, g.Pal.Edge);
                    }
                    FaceMotif(g, c + Front * hr, new float3(1f, 0f, 0f), hr * 1.6f, hr * 0.8f);
                    break;
                case 2: // flanged
                    for (int k = 0; k < 6; k++)
                    {
                        float a = k * math.PI / 3f;
                        g.Box(new float3(math.cos(a) * hr * 0.6f, c.y, math.sin(a) * hr * 0.6f), new float3(hr * 0.5f, hr * 1.1f, 0.006f), m, a);
                    }
                    break;
                case 3: // cylinder with bands
                    g.Tube(c - Up * hr, c + Up * hr * 0.8f, hr, hr * 0.8f, 8, m);
                    g.Tube(c - Up * hr * 0.2f, c, hr * 1.06f, hr * 1.06f, 8, g.Pal.Accent);
                    break;
                case 4: // morningstar (PA-21: chunky 3D Supercell spikes with warm-silver facets)
                    g.Ball(c, hr * 0.90f, m);
                    for (int k = 0; k < 10; k++)
                    {
                        float a = k * 2.399963f; // golden angle spreads the spikes evenly
                        float yy = 1f - 2f * (k + 0.5f) / 10f;
                        float rad = math.sqrt(1f - yy * yy);
                        var d = new float3(math.cos(a) * rad, yy, math.sin(a) * rad);
                        g.Spike(c + d * hr * 0.72f, c + d * hr * 1.62f, hr * 0.28f, 4, g.Pal.Edge);
                    }
                    break;
                case 5: // crowned
                    g.Tube(c - Up * hr * 0.65f, c + Up * hr * 0.65f, hr * 0.86f, hr * 1.08f, 8, m);
                    for (int k = 0; k < 6; k++)
                        g.Spike(c + Up * hr * 0.62f + Dir(k * math.PI / 3f) * hr * 0.86f, c + Up * hr * 1.24f + Dir(k * math.PI / 3f) * hr * 1.02f, hr * 0.24f, 4, g.Pal.Edge);
                    g.Gem(c + Up * hr * 0.84f, Up, hr * 0.38f, hr * 0.60f, g.Pal.Accent);
                    break;
                case 6: // block great hammer
                    g.Box(c, new float3(hr * 1.6f, hr * 0.9f, hr * 0.9f), m);
                    for (int side = -1; side <= 1; side += 2)
                        g.Box(c + new float3(side * hr * 1.65f, 0f, 0f), new float3(hr * 0.1f, hr * 0.95f, hr * 0.95f), g.Pal.Edge);
                    FaceMotif(g, c + Front * hr * 0.9f, new float3(1f, 0f, 0f), hr * 1.3f, hr * 0.7f);
                    break;
                case 7: // war pick: hammer face and a back spike
                    g.Box(c + new float3(hr * 0.6f, 0f, 0f), new float3(hr * 0.9f, hr * 0.7f, hr * 0.7f), m);
                    g.Spike(c - new float3(hr * 0.2f, 0f, 0f), c - new float3(hr * 2.4f, hr * 0.6f, 0f), hr * 0.55f, 5, m);
                    break;
                default: // round maul ringed with bands
                    g.Tube(c - new float3(hr * 1.5f, 0f, 0f), c + new float3(hr * 1.5f, 0f, 0f), hr * 0.95f, hr * 0.95f, 10, m);
                    for (int k = -1; k <= 1; k++)
                        g.Tube(c + new float3(k * hr * 1f - 0.008f, 0f, 0f), c + new float3(k * hr * 1f + 0.008f, 0f, 0f), hr * 1.03f, hr * 1.03f, 10, g.Pal.Accent);
                    break;
            }
        }


        // Region motif on a hammer face, only on gear ornate enough to carry one.
        private static void FaceMotif(Kit g, float3 at, float3 along, float hu, float hv)
        {
            if (g.Spec.MotifDensity < 0.25f) return;
            Engrave(g, new Plate(at, along, Up, Front, hu * 0.8f, hv * 0.8f), g.Spec.Motif.Region, g.V6(0) & 1, g.Pal.Accent);
        }


        // REQ: gear-looks.md#部件槽 (柄).
        private static void Haft(Kit g, int variant, float y0, float y1, float r)
        {
            Color wood = g.Pal.Second;
            float len = y1 - y0;
            switch (variant)
            {
                case 0:
                    g.Tube(new float3(0f, y0, 0f), new float3(0f, y1, 0f), r * 1.1f, r * 0.9f, g.Sides, wood);
                    break;
                case 1: // tapered toward the head
                    g.Tube(new float3(0f, y0, 0f), new float3(0f, y1, 0f), r * 1.3f, r * 0.7f, g.Sides, wood);
                    break;
                case 2: // knotted branch
                    for (int k = 0; k < 4; k++)
                    {
                        float a = y0 + len * k / 4f, b = y0 + len * (k + 1) / 4f;
                        float3 off = new float3((g.MotifRng.NextFloat() - 0.5f) * r * 0.6f, 0f, (g.MotifRng.NextFloat() - 0.5f) * r * 0.6f);
                        g.Tube(new float3(0f, a, 0f) + off * 0.5f, new float3(0f, b, 0f) + off, r, r * 0.95f, g.Sides, wood);
                        if (k > 0) g.Ball(new float3(0f, a, 0f) + off * 0.5f, r * 1.3f, Mul(wood, 0.76f));
                    }
                    break;
                case 3: // iron-banded
                    g.Tube(new float3(0f, y0, 0f), new float3(0f, y1, 0f), r, r, g.Sides, wood);
                    for (int k = 1; k < 4; k++)
                    {
                        float y = y0 + len * k / 4f;
                        g.Tube(new float3(0f, y - 0.008f, 0f), new float3(0f, y + 0.008f, 0f), r * 1.2f, r * 1.2f, g.Sides, g.Pal.Metal);
                    }
                    break;
                case 4: // squared and chamfered
                    g.Box(new float3(0f, (y0 + y1) * 0.5f, 0f), new float3(r * 0.85f, len * 0.5f, r * 0.85f), wood, math.PI / 4f);
                    break;
                default: // all-metal shaft
                    g.Tube(new float3(0f, y0, 0f), new float3(0f, y1, 0f), r * 0.85f, r * 0.85f, g.Sides, g.Pal.Metal);
                    g.Tube(new float3(0f, y1 - len * 0.3f, 0f), new float3(0f, y1, 0f), r * 0.95f, r * 0.95f, g.Sides, Mul(g.Pal.Metal, 0.78f));
                    break;
            }
        }


        // ---------------------------------------------------------------- Thrown family: 刃身, 握段, 尾羽／穗


        private static void BuildJavelin(Kit g)
        {
            GearLookSpec s = g.Spec;
            const float r = 0.011f;
            float headLen = 0.16f * s.Width;
            float butt = -g.Len * 0.45f;
            float top = g.Len + butt;
            float socket = top - headLen;
            float len = Broken(g, g.Len);
            g.Tube(new float3(0f, butt, 0f), new float3(0f, math.min(socket, len + butt), 0f), r, r * 0.9f, g.Sides, g.Pal.Second);
            Grip(g, g.V6(1), -0.1f, 0.1f, r);
            Fletching(g, g.V6(2), butt, r);
            if (len < g.Len * 0.9f) return;
            g.Tube(new float3(0f, socket - 0.04f, 0f), new float3(0f, socket + 0.01f, 0f), r * 1.25f, r * 1.05f, g.Sides, g.Pal.Metal);
            var root = new float3(0f, socket, 0f);
            float w = 0.022f * s.Width;
            switch (g.V6(0))
            {
                case 0: BladeAlong(g, root, Up, headLen, w, 0, 0f, 0); break;
                case 1: BladeAlong(g, root, Up, headLen * 1.3f, w * 0.5f, 1, 0f, 0); break;
                case 2: // barbed
                    BladeAlong(g, root, Up, headLen, w, 1, 0f, 0);
                    for (int side = -1; side <= 1; side += 2)
                        g.Spike(root + Up * headLen * 0.25f, root + new float3(side * w * 1.6f, -0.02f, 0f), 0.005f, 4, g.Pal.Metal);
                    break;
                case 3: // fork
                    for (int side = -1; side <= 1; side += 2)
                        BladeAlong(g, root + new float3(side * w * 0.8f, 0f, 0f), Up, headLen * 0.9f, w * 0.4f, 1, -side * 0.2f, 0);
                    break;
                case 4: // square bodkin
                    g.Spike(root, root + Up * headLen * 1.1f, w * 0.7f, 4, g.Pal.Metal);
                    break;
                default: // finned dart
                    BladeAlong(g, root, Up, headLen, w * 0.8f, 3, 0f, 1);
                    g.Box(root + Up * headLen * 0.3f, new float3(0.002f, headLen * 0.25f, w * 1.1f), g.Pal.Edge);
                    break;
            }
        }


        private static void Fletching(Kit g, int variant, float y, float r)
        {
            switch (variant)
            {
                case 0:
                case 1: // three or four fins
                {
                    int fins = variant == 0 ? 3 : 4;
                    for (int k = 0; k < fins; k++)
                        g.Box(new float3(0f, y + 0.06f, 0f) + Dir(k * 2f * math.PI / fins) * 0.02f,
                            new float3(0.02f, 0.06f, 0.002f), g.Pal.Accent, k * 2f * math.PI / fins);
                    break;
                }
                case 2: // tassel
                    g.Tube(new float3(0f, y + 0.02f, 0f), new float3(0f, y - 0.1f, 0f), r * 1.4f, r * 3f, 6, g.Pal.Accent);
                    break;
                case 3: // ribbons
                    for (int side = -1; side <= 1; side += 2)
                        g.Box(new float3(side * 0.02f, y - 0.05f, 0f), new float3(0.006f, 0.07f, 0.0015f), g.Pal.Main, 0f, side * 0.25f);
                    break;
                case 4: // feather pair
                    for (int side = -1; side <= 1; side += 2)
                        g.Loft(new[]
                        {
                            Sec(new float3(0f, y + 0.02f, 0f), new float3(0.002f, 0f, 0f), new float3(0f, 0f, 0.002f)),
                            Sec(new float3(side * 0.025f, y + 0.08f, 0f), new float3(0.012f, 0f, 0f), new float3(0f, 0f, 0.002f)),
                            Sec(new float3(side * 0.02f, y + 0.14f, 0f), new float3(0.001f, 0f, 0f), new float3(0f, 0f, 0.001f)),
                        }, g.Pal.Accent, notch: false);
                    break;
                default: // ring weights
                    for (int k = 0; k < 3; k++)
                        g.Tube(new float3(0f, y + 0.02f + k * 0.025f, 0f), new float3(0f, y + 0.032f + k * 0.025f, 0f), r * 1.6f, r * 1.6f, g.Sides, g.Pal.Metal);
                    break;
            }
        }


        private static void BuildThrowingBlade(Kit g)
        {
            GearLookSpec s = g.Spec;
            float r = g.Len * 0.5f;
            int body = g.V6(0);
            if (body <= 2) // three-, four- or five-point star
            {
                int points = 3 + body;
                for (int k = 0; k < points; k++)
                {
                    float a = k * 2f * math.PI / points;
                    float3 dir = new float3(math.cos(a), math.sin(a), 0f);
                    float3 side = new float3(-dir.y, dir.x, 0f);
                    g.Loft(new[]
                    {
                        Sec(dir * r * 0.15f, side * r * 0.22f, new float3(0f, 0f, 0.005f)),
                        Sec(dir * r * 0.6f + side * r * s.Curvature * 0.2f, side * r * 0.12f, new float3(0f, 0f, 0.003f)),
                        Sec(dir * r + side * r * s.Curvature * 0.35f, float3.zero, float3.zero),
                    }, g.Pal.Metal, notch: true, edge: g.Pal.Edge);
                }
            }
            else if (body == 3) // chakram ring
            {
                g.Ring(float3.zero, Front, r * 0.78f, r * 0.08f, 12, g.Pal.Metal);
                g.Ring(float3.zero, Front, r * 0.92f, r * 0.03f, 12, g.Pal.Edge);
            }
            else if (body == 4) // kunai: a single leaf blade on a ringed handle
            {
                BladeAlong(g, new float3(0f, -r * 0.2f, 0f), Up, r * 1.1f, r * 0.2f, 0, 0f, 1);
                g.Tube(new float3(0f, -r * 0.85f, 0f), new float3(0f, -r * 0.2f, 0f), r * 0.07f, r * 0.08f, 6, g.Pal.Wrap);
                g.Ring(new float3(0f, -r * 0.98f, 0f), Front, r * 0.13f, r * 0.03f, 8, g.Pal.Metal);
            }
            else // crescent
            {
                var arc = new List<(float3, float3, float3)>();
                for (int i = 0; i <= 8; i++)
                {
                    float a = math.lerp(0.25f, math.PI - 0.25f, i / 8f);
                    float w = math.sin(i / 8f * math.PI) * r * 0.22f + 0.002f;
                    var d = new float3(math.cos(a), math.sin(a) - 0.4f, 0f);
                    arc.Add(Sec(d * r * 0.95f, new float3(math.cos(a), math.sin(a), 0f) * w, new float3(0f, 0f, 0.004f)));
                }
                g.Loft(arc.ToArray(), g.Pal.Metal, notch: true, edge: g.Pal.Edge);
            }


            // 握段: the hub.
            switch (g.V6(1))
            {
                case 0: g.Tube(new float3(0f, 0f, -0.006f), new float3(0f, 0f, 0.006f), r * 0.22f, r * 0.22f, 8, g.Pal.Second); break;
                case 1: g.Ring(float3.zero, Front, r * 0.16f, r * 0.04f, 8, g.Pal.Metal); break;
                case 2: g.Gem(new float3(0f, 0f, 0.004f), Front, r * 0.14f, r * 0.1f, g.Pal.Accent); break;
                case 3: g.Tube(new float3(0f, 0f, -0.007f), new float3(0f, 0f, 0.007f), r * 0.18f, r * 0.18f, 6, g.Pal.Wrap); break;
                case 4: g.Tube(new float3(0f, 0f, -0.006f), new float3(0f, 0f, 0.006f), r * 0.2f, r * 0.2f, 6, g.Pal.Edge); break;
                default:
                    Engrave(g, new Plate(new float3(0f, 0f, 0.005f), Up, new float3(1f, 0f, 0f), Front, r * 0.25f, r * 0.25f), s.Motif.Region, 0, g.Pal.Accent);
                    break;
            }


            // 尾羽／穗: something trailing from the hub or ring.
            var tie = new float3(0f, -r * 0.4f, 0f);
            switch (g.V6(2))
            {
                case 1: g.Tube(tie, tie + new float3(0.01f, -r * 0.5f, 0f), r * 0.04f, r * 0.12f, 5, g.Pal.Accent); break;
                case 2:
                    for (int side = -1; side <= 1; side += 2)
                        g.Box(tie + new float3(side * r * 0.08f, -r * 0.25f, 0f), new float3(r * 0.05f, r * 0.22f, 0.0012f), g.Pal.Accent, 0f, side * 0.3f);
                    break;
                case 3:
                    for (int k = 0; k < 3; k++) g.Ball(tie - Up * (r * 0.12f * (k + 1)), r * 0.05f, k == 1 ? g.Pal.Accent : g.Pal.Metal);
                    break;
                case 4: g.Ring(tie - Up * r * 0.12f, Front, r * 0.1f, r * 0.015f, 6, g.Pal.Wrap); break;
                case 5: g.Box(tie + new float3(r * 0.06f, -r * 0.4f, 0f), new float3(r * 0.04f, r * 0.38f, 0.0012f), g.Pal.Main, 0f, 0.2f); break;
            }
        }


        // ---------------------------------------------------------------- Bow family: 弓臂, 握把, 弦／機括, 箭槽


        private static void BuildBow(Kit g)
        {
            GearLookSpec s = g.Spec;
            float half = g.Len * 0.5f;
            int limb = g.V6(0);
            // PA-21: Heroic Clash Royale recurve silhouette — thickened belly, pronounced reflex arc & sculpted tip nocks.
            float recurve = limb == 1 || limb == 4 ? 0.13f + s.Curvature * 0.18f : 0.045f + s.Curvature * 0.08f;
            const int segs = 8;
            var tips = new float3[2];
            for (int end = -1; end <= 1; end += 2)
            {
                // The asymmetric bow grips below centre: its upper limb is longer.
                float reach = limb == 3 ? half * (end > 0 ? 1.15f : 0.8f) : half;
                var sections = new List<(float3, float3, float3)>();
                for (int i = 0; i <= segs; i++)
                {
                    float t = (float)i / segs;
                    float y = end * (0.06f + t * (reach - 0.06f));
                    // Limbs bow away from the string; a recurve flips back sharply at the tips; reflex-deflex snakes.
                    float tipFlip = math.pow(math.max(0f, t - 0.64f) / 0.36f, 1.35f) * recurve * reach * 0.92f;
                    float z = -math.sin(t * math.PI * 0.92f) * reach * 0.23f + tipFlip;
                    if (limb == 2) z += math.sin(t * math.PI * 2f) * reach * 0.065f;
                    float swell = math.sin(t * math.PI) * 0.006f;
                    float w = (math.lerp(0.038f, 0.016f, t) + swell) * s.Width; // chunky Clash Royale limb width for 6-12m readability
                    sections.Add(Sec(new float3(0f, y, z), new float3(w, 0f, 0f), new float3(0f, 0f, w * 0.72f * s.Thickness)));
                }
                Color limbCol = (end > 0) == (s.PartVariants[1] % 2 == 0) ? g.Pal.Main : g.Pal.Second;
                if (limb == 5) // laminated: alternating strips
                    for (int i = 0; i < segs; i++)
                        g.Loft(new[] { sections[i], sections[i + 1] }, i % 2 == 0 ? g.Pal.Main : g.Pal.Second, notch: false);
                else
                    g.Loft(sections.ToArray(), limbCol, notch: false);


                float3 tip = sections[segs].Item1;
                float3 preTip = sections[segs - 1].Item1;
                float3 tipDir = math.normalizesafe(tip - preTip, new float3(0f, end, 0.35f));
                if (limb == 4) // horn siyah and chunky tip caps
                {
                    float3 siyahEnd = tip + new float3(0f, end * 0.072f, 0.064f);
                    g.BevelSlab(tip - tipDir * 0.012f, tip + tipDir * 0.016f, 0.019f * s.Width, 0.016f * s.Width, Front, g.Pal.Metal, 0.28f);
                    g.Tube(tip, siyahEnd, 0.013f * s.Width, 0.008f * s.Width, 6, g.Pal.Accent);
                    g.Ball(siyahEnd, 0.011f * s.Width, g.Pal.Edge);
                    tips[(end + 1) / 2] = siyahEnd;
                }
                else
                {
                    // Sculpted chamfered bow tip nock collar + bright string notch finial
                    g.BevelSlab(tip - tipDir * 0.028f, tip + tipDir * 0.014f, 0.018f * s.Width, 0.015f * s.Width, Front, g.Pal.Metal, 0.28f);
                    g.Spike(tip + tipDir * 0.010f, tip + tipDir * 0.044f, 0.011f * s.Width, 5, g.Pal.Edge);
                    tips[(end + 1) / 2] = tip + tipDir * 0.016f;
                }
            }


            BowGrip(g, g.V6(1));
            BowString(g, g.V6(2), tips[0], tips[1]);
            float stringZ = (tips[0].z + tips[1].z) * 0.5f;
            // The repeater's magazine is what makes it a repeater; its 箭槽 slot adds to it instead of replacing it.
            if (s.Kind == GearKind.RepeaterBow) BowRest(g, 3, stringZ, half);
            if (s.Kind == GearKind.RepeaterBow && g.V6(3) == 3)
                g.Box(new float3(0f, -0.1f, 0.05f), new float3(0.02f, 0.05f, 0.03f), g.Pal.Metal); // twin drum
            else
                BowRest(g, g.V6(3), stringZ, half);
            EraFlourish(g, new float3(0f, 0.08f, 0f), 0.02f, 0.03f);
        }


        private static void BowGrip(Kit g, int variant)
        {
            // PA-21: Chamfered top/bottom riser guards anchor the thickened bow limbs cleanly.
            for (int k = -1; k <= 1; k += 2)
                g.BevelSlab(new float3(0f, k * 0.068f - 0.012f, 0f), new float3(0f, k * 0.068f + 0.012f, 0f), 0.032f, 0.026f, Front, g.Pal.Metal, 0.28f);
            switch (variant)
            {
                case 0: Grip(g, 0, -0.07f, 0.07f, 0.021f); break;
                case 1: // carved riser with a motif panel
                    g.BevelSlab(new float3(0f, -0.105f, 0.004f), new float3(0f, 0.105f, 0.004f), 0.024f, 0.025f, Front, g.Pal.Second, 0.24f);
                    Engrave(g, new Plate(new float3(0f, 0.04f, 0.030f), Up, new float3(1f, 0f, 0f), Front, 0.05f, 0.014f), g.Spec.Motif.Region, 0, g.Pal.Accent);
                    Grip(g, 4, -0.06f, 0.0f, 0.021f);
                    break;
                case 2: // arrow shelf
                    Grip(g, 1, -0.07f, 0.05f, 0.021f);
                    g.BevelSlab(new float3(0.008f, 0.06f, 0.008f), new float3(0.030f, 0.06f, 0.008f), 0.018f, 0.007f, Up, g.Pal.Edge, 0.26f);
                    break;
                case 3: // machined metal riser
                    g.BevelSlab(new float3(0f, -0.125f, 0f), new float3(0f, 0.125f, 0f), 0.022f, 0.030f, Front, g.Pal.Metal, 0.26f);
                    for (int k = -1; k <= 1; k += 2) g.Tube(new float3(-0.024f, k * 0.09f, 0f), new float3(0.024f, k * 0.09f, 0f), 0.007f, 0.007f, 6, g.Pal.Edge);
                    Grip(g, 2, -0.06f, 0.04f, 0.020f);
                    break;
                case 4: // wrapped grip with a hanging tassel
                    Grip(g, 0, -0.07f, 0.07f, 0.021f);
                    g.Tube(new float3(0f, -0.07f, 0.022f), new float3(0.012f, -0.19f, 0.032f), 0.006f, 0.015f, 5, g.Pal.Accent);
                    break;
                default: // set stone
                    Grip(g, 3, -0.07f, 0.06f, 0.021f);
                    g.Gem(new float3(0f, 0.082f, 0.022f), Front, 0.016f, 0.016f, g.Pal.Accent);
                    break;
            }
        }


        private static readonly Color StringCol = new Color(0.96f, 0.94f, 0.86f);


        private static void BowString(Kit g, int variant, float3 a, float3 b)
        {
            Color sc = variant == 5 ? g.Pal.Accent : StringCol;
            // PA-21: Thicker sunlit string prevents sub-pixel break at 800p 6-12m distance.
            g.Tube(a, b, 0.0038f, 0.0038f, 4, sc);
            float3 mid = (a + b) * 0.5f;
            switch (variant)
            {
                case 1: g.Tube(a + new float3(0.006f, 0f, 0f), b + new float3(0.006f, 0f, 0f), 0.0028f, 0.0028f, 3, sc); break;
                case 2: // silencer puffs
                    for (int k = -1; k <= 1; k += 2) g.Ellipsoid(math.lerp(a, b, k < 0 ? 0.2f : 0.8f), new float3(0.012f, 0.018f, 0.012f), g.Pal.Wrap);
                    break;
                case 3: g.Ball(mid + Up * 0.02f, 0.005f, g.Pal.Accent); break;
                case 4: // cam wheels at the tips
                    g.Ring(a, new float3(1f, 0f, 0f), 0.02f, 0.004f, 8, g.Pal.Metal);
                    g.Ring(b, new float3(1f, 0f, 0f), 0.02f, 0.004f, 8, g.Pal.Metal);
                    break;
                case 5: // served centre
                    g.Tube(mid - Up * 0.06f, mid + Up * 0.06f, 0.004f, 0.004f, 4, g.Pal.Wrap);
                    break;
            }
        }


        private static void BowRest(Kit g, int variant, float stringZ, float half)
        {
            switch (variant)
            {
                case 1: // nocked arrow
                    g.Tube(new float3(0.012f, 0.06f, stringZ), new float3(0.012f, 0.06f, stringZ + half * 0.75f), 0.004f, 0.004f, 4, g.Pal.Second);
                    g.Spike(new float3(0.012f, 0.06f, stringZ + half * 0.75f), new float3(0.012f, 0.06f, stringZ + half * 0.83f), 0.008f, 4, g.Pal.Metal);
                    for (int k = 0; k < 3; k++) // fletching vanes around the shaft
                        g.Box(new float3(0.012f, 0.06f, stringZ + 0.05f), new float3(0.0015f, 0.008f, 0.035f), g.Pal.Accent, 0f, k * 2.094f);
                    break;
                case 2: // side quiver
                    g.Box(new float3(-0.045f, -0.12f, 0f), new float3(0.022f, 0.14f, 0.022f), g.Pal.Wrap, 0f, 0.1f);
                    for (int k = 0; k < 3; k++) g.Tube(new float3(-0.05f + k * 0.008f, 0.02f, 0f), new float3(-0.052f + k * 0.008f, 0.1f, 0f), 0.003f, 0.003f, 4, g.Pal.Accent);
                    break;
                case 3: // magazine on the riser
                    g.Box(new float3(0f, 0.1f, 0.05f), new float3(0.02f, 0.06f, 0.03f), g.Pal.Metal);
                    g.Box(new float3(0f, 0.1f, 0.081f), new float3(0.016f, 0.05f, 0.002f), g.Pal.Accent);
                    break;
                case 4: // sight pin
                    g.Box(new float3(0.02f, 0.1f, 0.02f), new float3(0.004f, 0.025f, 0.012f), g.Pal.Metal);
                    g.Ball(new float3(0.026f, 0.11f, 0.03f), 0.004f, g.Pal.Accent);
                    break;
                case 5: // stabiliser rod
                    g.Tube(new float3(0f, -0.04f, 0.02f), new float3(0f, -0.04f, 0.02f + half * 0.35f), 0.006f, 0.006f, 6, g.Pal.Metal);
                    g.Tube(new float3(0f, -0.04f, 0.02f + half * 0.35f), new float3(0f, -0.04f, 0.03f + half * 0.35f), 0.012f, 0.012f, 8, g.Pal.Edge);
                    break;
            }
        }


        private static void BuildCrossbow(Kit g)
        {
            GearLookSpec s = g.Spec;
            bool heavy = s.Kind == GearKind.HeavyCrossbow;
            float len = g.Len;
            float w = (heavy ? 0.035f : 0.022f) * s.Width;
            float frontY = len * 0.82f;


            // 握把 (stock): lies along +Y from the trigger hand.
            switch (g.V6(1))
            {
                case 1: // pistol grip
                    g.Box(new float3(0f, len * 0.4f, 0f), new float3(w, len * 0.46f, w * 1.2f * s.Thickness), g.Pal.Second);
                    g.Box(new float3(0f, -0.02f, -w * 2f), new float3(w * 0.8f, 0.06f, w), g.Pal.Wrap, 0f, 0f);
                    break;
                case 2: // rifle stock with a curved butt
                    g.Box(new float3(0f, len * 0.35f, 0f), new float3(w, len * 0.5f, w * 1.3f * s.Thickness), g.Pal.Second);
                    g.Loft(new[]
                    {
                        Sec(new float3(0f, -0.02f, 0f), new float3(w, 0f, 0f), new float3(0f, 0f, w * 1.3f)),
                        Sec(new float3(0f, -len * 0.25f, -w * 1.5f), new float3(w * 1.1f, 0f, 0f), new float3(0f, 0f, w * 2.2f)),
                    }, g.Pal.Second, notch: false, square: true);
                    break;
                case 3: // skeleton frame
                    for (int side = -1; side <= 1; side += 2)
                        g.Tube(new float3(side * w * 0.7f, -0.04f, 0f), new float3(side * w * 0.7f, frontY, 0f), w * 0.3f, w * 0.3f, 5, g.Pal.Metal);
                    for (int k = 0; k < 4; k++)
                        g.Box(new float3(0f, len * (0.05f + 0.22f * k), 0f), new float3(w, 0.006f, w * 0.4f), g.Pal.Metal);
                    break;
                case 4: // ornate stock with a motif panel
                    g.Box(new float3(0f, len * 0.35f, 0f), new float3(w, len * 0.5f, w * 1.3f * s.Thickness), g.Pal.Main);
                    Engrave(g, new Plate(new float3(w * 1.02f, len * 0.35f, 0f), Up, Front, new float3(1f, 0f, 0f), len * 0.3f, w * 1.1f), s.Motif.Region, 1, g.Pal.Accent);
                    break;
                case 5: // stirrup at the front
                    g.Box(new float3(0f, len * 0.35f, 0f), new float3(w, len * 0.5f, w * 1.3f * s.Thickness), g.Pal.Second);
                    g.Ring(new float3(0f, frontY + w * 2.5f, 0f), Front, w * 1.8f, w * 0.25f, 8, g.Pal.Metal, math.PI, 2f * math.PI);
                    break;
                default:
                    g.Box(new float3(0f, len * 0.35f, 0f), new float3(w, len * 0.5f, w * 1.3f * s.Thickness), g.Pal.Second);
                    g.Box(new float3(0f, -0.05f, -w * 1.6f), new float3(w * 0.8f, 0.05f, w * 1.2f), g.Pal.Second);
                    break;
            }


            // 弓臂 (prod).
            int prod = g.V6(0);
            float span = len * (heavy ? 0.45f : 0.55f) * (0.9f + s.Curvature * 0.3f) * (prod == 3 ? 1.12f : prod == 5 ? 0.8f : 1f);
            float sweep = prod == 1 ? 0.9f : prod == 5 ? 1.4f : 0.5f + s.Curvature;
            var tips = new float3[2];
            for (int layer = 0; layer < (prod == 2 ? 2 : 1); layer++)
                for (int side = -1; side <= 1; side += 2)
                {
                    float z = -layer * w * 1.1f;
                    float3 tip = new float3(side * span, frontY - span * 0.25f * sweep, z);
                    if (prod == 1) // recurve: kink the tip back forward
                    {
                        float3 knee = new float3(side * span * 0.8f, frontY - span * 0.3f * sweep, z);
                        g.Loft(new[]
                        {
                            Sec(new float3(0f, frontY, z), new float3(0f, 0.018f, 0f), new float3(0f, 0f, 0.012f)),
                            Sec(knee, new float3(0f, 0.011f, 0f), new float3(0f, 0f, 0.008f)),
                        }, g.Pal.Metal, notch: false);
                        tip = knee + new float3(side * span * 0.2f, span * 0.12f, 0f);
                        g.Loft(new[] { Sec(knee, new float3(0f, 0.011f, 0f), new float3(0f, 0f, 0.008f)), Sec(tip, new float3(0f, 0.007f, 0f), new float3(0f, 0f, 0.005f)) },
                            g.Pal.Metal, notch: false);
                    }
                    else
                    {
                        float thick = prod == 3 ? 1.5f : 1f;
                        g.Loft(new[]
                        {
                            Sec(new float3(0f, frontY, z), new float3(0f, 0.018f * thick, 0f), new float3(0f, 0f, 0.012f)),
                            Sec(tip, new float3(0f, 0.008f * thick, 0f), new float3(0f, 0f, 0.006f)),
                        }, layer == 0 ? g.Pal.Metal : g.Pal.Second, notch: false);
                    }
                    if (prod == 4) g.Ring(tip, Front, 0.022f, 0.004f, 8, g.Pal.Edge);
                    if (layer == 0) tips[(side + 1) / 2] = tip;
                }
            g.Tube(tips[0], tips[1], 0.002f, 0.002f, 3, StringCol);
            if (heavy)
                g.Tube(new float3(0f, frontY, 0f), new float3(0f, frontY + 0.12f, 0f), w * 0.9f, w * 1.2f, g.Sides, g.Pal.Metal);


            // 弦／機括 (mechanism).
            switch (g.V6(2))
            {
                case 1: // goat's-foot lever
                    g.Tube(new float3(0f, len * 0.2f, w * 1.4f), new float3(0f, len * 0.55f, w * 2.4f), w * 0.2f, w * 0.2f, 5, g.Pal.Metal);
                    g.Tube(new float3(0f, len * 0.2f, w * 1.4f), new float3(0f, len * 0.42f, w * 3.2f), w * 0.2f, w * 0.2f, 5, g.Pal.Metal);
                    break;
                case 2: // windlass crank
                    g.Tube(new float3(-w * 2f, 0.02f, 0f), new float3(w * 2f, 0.02f, 0f), w * 0.3f, w * 0.3f, 6, g.Pal.Metal);
                    for (int side = -1; side <= 1; side += 2)
                        g.Tube(new float3(side * w * 2f, 0.02f, 0f), new float3(side * w * 2f, -0.03f, w * 1.5f), w * 0.2f, w * 0.2f, 5, g.Pal.Wrap);
                    break;
                case 3: // cranequin cog on the side
                    g.Tube(new float3(w * 1.05f, len * 0.15f, 0f), new float3(w * 1.4f, len * 0.15f, 0f), w * 1.6f, w * 1.6f, 12, g.Pal.Metal);
                    for (int k = 0; k < 8; k++)
                        g.Box(new float3(w * 1.22f, len * 0.15f, 0f) + new float3(0f, math.sin(k * math.PI / 4f), math.cos(k * math.PI / 4f)) * w * 1.75f,
                            new float3(w * 0.17f, w * 0.25f, w * 0.25f), g.Pal.Metal);
                    break;
                case 4: // spring tubes
                    for (int side = -1; side <= 1; side += 2)
                        g.Tube(new float3(side * w * 1.3f, len * 0.3f, 0f), new float3(side * w * 1.3f, len * 0.7f, 0f), w * 0.35f, w * 0.35f, 6, g.Pal.Edge);
                    break;
                case 5: // trigger guard and nut
                    g.Ring(new float3(0f, 0.02f, -w * 1.6f), new float3(1f, 0f, 0f), w * 0.9f, w * 0.12f, 6, g.Pal.Metal, 0f, math.PI);
                    g.Tube(new float3(-w * 1.05f, len * 0.5f, 0f), new float3(w * 1.05f, len * 0.5f, 0f), w * 0.5f, w * 0.5f, 8, g.Pal.Edge);
                    break;
                default: // plain lever trigger
                    g.Box(new float3(0f, len * 0.08f, -w * 1.7f), new float3(w * 0.15f, len * 0.12f, w * 0.15f), g.Pal.Metal, 0f, 0f);
                    break;
            }


            // 箭槽 (bolt groove).
            switch (g.V6(3))
            {
                case 0: // bolt loaded
                    g.Tube(new float3(0f, len * 0.4f, w * 1.4f), new float3(0f, frontY + 0.06f, w * 1.4f), 0.004f, 0.004f, 4, g.Pal.Second);
                    g.Spike(new float3(0f, frontY + 0.06f, w * 1.4f), new float3(0f, frontY + 0.1f, w * 1.4f), 0.008f, 4, g.Pal.Metal);
                    break;
                case 1: // top magazine
                    g.Box(new float3(0f, len * 0.6f, w * 2.4f), new float3(w * 0.9f, len * 0.16f, w * 1.1f), g.Pal.Main);
                    break;
                case 2: // iron sight
                    g.Box(new float3(0f, len * 0.75f, w * 1.6f), new float3(w * 0.15f, w * 0.15f, w * 0.4f), g.Pal.Metal);
                    g.Box(new float3(0f, len * 0.15f, w * 1.6f), new float3(w * 0.4f, w * 0.15f, w * 0.4f), g.Pal.Metal);
                    break;
                case 4: // side quiver of bolts
                    g.Box(new float3(-w * 1.6f, len * 0.35f, 0f), new float3(w * 0.5f, len * 0.22f, w * 0.8f), g.Pal.Wrap);
                    for (int k = 0; k < 3; k++)
                        g.Spike(new float3(-w * 1.6f, len * 0.57f, (k - 1) * w * 0.4f), new float3(-w * 1.6f, len * 0.62f, (k - 1) * w * 0.4f), 0.004f, 4, g.Pal.Metal);
                    break;
                case 5: // scope tube
                    g.Tube(new float3(0f, len * 0.3f, w * 2.2f), new float3(0f, len * 0.6f, w * 2.2f), w * 0.5f, w * 0.5f, 8, g.Pal.Metal);
                    g.Ring(new float3(0f, len * 0.6f, w * 2.2f), Up, w * 0.5f, w * 0.12f, 8, g.Pal.Accent);
                    break;
            }
            EraFlourish(g, new float3(0f, len * 0.2f, 0f), w * 1.4f, 0.05f);
        }


        // ---------------------------------------------------------------- Focus family: 杖身, 杖頭／槍口, 核心, 纏飾


        private static void BuildStaff(Kit g)
        {
            GearLookSpec s = g.Spec;
            bool staff = s.Kind == GearKind.MagicStaff;
            float len = Broken(g, g.Len);
            // PA-21: Chunkier Clash Royale shaft & heroic focus scale for 6-12m readability.
            float r = staff ? 0.020f : 0.014f;
            float butt = staff ? -g.Len * 0.4f : -0.04f;
            float top = len + butt;
            StaffShaft(g, g.V6(0), butt, top, r);
            Grip(g, 0, -0.08f, 0.08f, r);
            // PA-21: Thickened chamfered grip guard & pommel collar.
            g.BevelSlab(new float3(0f, 0.072f, 0f), new float3(0f, 0.108f, 0f), r * 1.70f, r * 1.60f, Front, g.Pal.Metal, 0.28f);
            g.BevelSlab(new float3(0f, -0.104f, 0f), new float3(0f, -0.074f, 0f), r * 1.48f, r * 1.48f, Front, Mul(g.Pal.Metal, 0.85f), 0.26f);
            if (len < g.Len * 0.9f) return;
            float core = (staff ? 0.056f : 0.032f) * s.Width;
            // PA-21: Thickened chamfered crystal socket seat with bright top bevel lip.
            float sockW = math.max(r * 1.80f, core * 0.64f);
            g.BevelSlab(new float3(0f, top - core * 0.44f, 0f), new float3(0f, top + core * 0.12f, 0f), sockW, sockW, Front, g.Pal.Metal, 0.30f);
            g.BevelSlab(new float3(0f, top + core * 0.05f, 0f), new float3(0f, top + core * 0.24f, 0f), sockW * 1.14f, sockW * 1.14f, Front, g.Pal.Edge, 0.28f);
            float3 coreAt = StaffHead(g, g.V6(1), top, core, r);
            StaffCore(g, g.V6(2), coreAt, core);
            StaffDressing(g, g.V6(3), top, core, r);
            EraFlourish(g, new float3(0f, top - 0.06f, 0f), r * 1.55f, 0.05f);
        }


        private static void StaffShaft(Kit g, int variant, float y0, float y1, float r)
        {
            float len = y1 - y0;
            switch (variant)
            {
                case 0:
                    g.Tube(new float3(0f, y0, 0f), new float3(0f, y1, 0f), r, r * 1.18f, g.Sides, g.Pal.Second);
                    break;
                case 1: // gnarled
                    Haft(g, 2, y0, y1, r);
                    break;
                case 2: // two strands twisted together (PA-21: bold heroic double-helix orbit & chunky strands)
                    for (int strand = 0; strand < 2; strand++)
                    {
                        float3 prev = default;
                        Color strandCol = strand == 0 ? Color.Lerp(g.Pal.Second, Color.white, 0.08f) : Mul(g.Pal.Second, 0.72f);
                        for (int i = 0; i <= 10; i++)
                        {
                            float t = i / 10f;
                            float a = t * math.PI * 5f + strand * math.PI;
                            float orbit = r * math.lerp(0.86f, 1.16f, t);
                            float sr = r * math.lerp(0.72f, 0.84f, t);
                            var p = new float3(math.cos(a) * orbit, y0 + len * t, math.sin(a) * orbit);
                            if (i > 0) g.Tube(prev, p, sr, sr, 5, strandCol);
                            prev = p;
                        }
                    }
                    // Beveled binding collars anchor the double helix at quarter-points
                    for (int k = 1; k <= 3; k += 2)
                    {
                        float yc = y0 + len * k / 4f;
                        g.BevelSlab(new float3(0f, yc - 0.014f, 0f), new float3(0f, yc + 0.014f, 0f), r * 1.48f, r * 1.48f, Front, g.Pal.Metal, 0.26f);
                    }
                    break;
                case 3: // segmented metal
                    for (int k = 0; k < 6; k++)
                    {
                        float a = y0 + len * k / 6f, b = y0 + len * (k + 1) / 6f;
                        g.Tube(new float3(0f, a, 0f), new float3(0f, b - 0.01f, 0f), r, r, g.Sides, k % 2 == 0 ? g.Pal.Second : g.Pal.Metal);
                        g.Tube(new float3(0f, b - 0.014f, 0f), new float3(0f, b, 0f), r * 1.32f, r * 1.32f, g.Sides, g.Pal.Metal);
                    }
                    break;
                case 4: // tapering, ringed
                    g.Tube(new float3(0f, y0, 0f), new float3(0f, y1, 0f), r * 0.75f, r * 1.30f, g.Sides, g.Pal.Second);
                    for (int k = 1; k < 4; k++)
                        g.Ring(new float3(0f, y0 + len * k / 4f, 0f), Up, r * math.lerp(0.75f, 1.30f, k / 4f) * 1.15f, r * 0.28f, 8, g.Pal.Accent);
                    break;
                default: // bone-joint knobs
                    g.Tube(new float3(0f, y0, 0f), new float3(0f, y1, 0f), r * 0.92f, r * 0.92f, g.Sides, g.Pal.Second);
                    for (int k = 1; k < 5; k++) g.Ellipsoid(new float3(0f, y0 + len * k / 5f, 0f), new float3(r * 1.6f, r * 1.28f, r * 1.6f), Mul(g.Pal.Second, 1.1f));
                    break;
            }
        }


        // Returns where the core sits.
        private static float3 StaffHead(Kit g, int variant, float top, float core, float r)
        {
            GearLookSpec s = g.Spec;
            switch (variant)
            {
                case 0: // prongs (PA-21: thicker sculpted claws)
                    for (int k = 0; k < 3; k++)
                    {
                        float3 d = Dir(k * 2f * math.PI / 3f);
                        g.Tube(new float3(0f, top, 0f), new float3(0f, top + core * 2.45f, 0f) + d * core * (1.25f + s.Curvature), r * 0.68f, r * 0.34f, 5, g.Pal.Metal);
                    }
                    return new float3(0f, top + core * 1.35f, 0f);
                case 1: // crook
                {
                    var crook = new List<(float3, float3, float3)>();
                    for (int i = 0; i <= 6; i++)
                    {
                        float a = i / 6f * math.PI * (1f + s.Curvature * 0.6f);
                        float3 c = new float3(core * 1.65f * (1f - math.cos(a)), top + core * 1.65f * math.sin(a), 0f);
                        crook.Add(Sec(c, new float3(0f, 0f, r * 1.12f), new float3(r * 1.12f, 0f, 0f)));
                    }
                    g.Loft(crook.ToArray(), g.Pal.Second, notch: false);
                    return new float3(core * 1.65f, top + core * 0.6f, 0f);
                }
                case 2: // cup mount for a spire
                    g.Tube(new float3(0f, top, 0f), new float3(0f, top + core * 0.68f, 0f), r * 1.15f, core * 1.02f, 8, g.Pal.Metal);
                    g.Ring(new float3(0f, top + core * 0.68f, 0f), Up, core * 1.02f, r * 0.32f, 8, g.Pal.Edge);
                    return new float3(0f, top + core * 1.42f, 0f);
                case 3: // ring
                    g.Ring(new float3(0f, top + core * 1.5f, 0f), Front, core * 1.55f, r * 0.78f, 10, g.Pal.Metal);
                    return new float3(0f, top + core * 1.5f, 0f);
                case 4: // crescent horns
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var horn = new List<(float3, float3, float3)>();
                        for (int i = 0; i <= 5; i++)
                        {
                            float t = i / 5f;
                            float a = t * math.PI * 0.55f;
                            float3 c = new float3(side * core * 1.65f * math.sin(a), top + core * 1.65f * (1f - math.cos(a)) + t * core * 1.25f, 0f);
                            float w = math.lerp(r * 1.1f, r * 0.24f, t);
                            horn.Add(Sec(c, new float3(w, 0f, 0f), new float3(0f, 0f, w)));
                        }
                        g.Loft(horn.ToArray(), g.Pal.Metal, notch: false);
                    }
                    return new float3(0f, top + core * 1.22f, 0f);
                default: // lantern cage (PA-21: thicker cage ribs resist distance aliasing)
                    for (int k = 0; k < 4; k++)
                    {
                        float3 d = Dir(k * math.PI / 2f + math.PI / 4f) * core * 1.35f;
                        g.Tube(new float3(0f, top, 0f), new float3(0f, top + core * 0.3f, 0f) + d, r * 0.44f, r * 0.44f, 4, g.Pal.Metal);
                        g.Tube(new float3(0f, top + core * 0.3f, 0f) + d, new float3(0f, top + core * 2.5f, 0f) + d, r * 0.44f, r * 0.44f, 4, g.Pal.Metal);
                        g.Tube(new float3(0f, top + core * 2.5f, 0f) + d, new float3(0f, top + core * 2.95f, 0f), r * 0.44f, r * 0.44f, 4, g.Pal.Metal);
                    }
                    g.Ring(new float3(0f, top + core * 3.0f, 0f), Front, core * 0.38f, r * 0.28f, 6, g.Pal.Edge);
                    return new float3(0f, top + core * 1.42f, 0f);
            }
        }


        // PA-21: Sculpted Clash Royale crystal shard — cool-purple shaded base, jewel mid-body, warm-white glowing peak.
        private static void SculptCrystal(Kit g, float3 basePos, float3 tipPos, float radius, Color bodyCol)
        {
            Color coolBase = Color.Lerp(Mul(bodyCol, 0.68f), new Color(0.28f, 0.18f, 0.48f), 0.45f);
            Color warmTip = Color.Lerp(bodyCol, new Color(1f, 0.97f, 0.86f), 0.58f);
            float3 shoulder = math.lerp(basePos, tipPos, 0.26f);
            float3 upper = math.lerp(basePos, tipPos, 0.62f);
            g.Tube(basePos, shoulder, radius * 0.90f, radius * 1.12f, 5, coolBase);
            g.Tube(shoulder, upper, radius * 1.12f, radius * 0.72f, 5, bodyCol);
            g.Spike(upper, tipPos, radius * 0.72f, 5, warmTip);
        }


        private static void StaffCore(Kit g, int variant, float3 at, float core)
        {
            Color a = g.Pal.Accent;
            switch (variant)
            {
                case 0: g.Ball(at, core * 1.08f, a); break;
                case 1:
                    SculptCrystal(g, at - Up * core * 0.75f, at + Up * core * 1.45f, core * 0.82f, a);
                    break;
                case 2: // crystal cluster (PA-12 3-tier cel tones + PA-21 warm-white tips & cool-purple shaded bases)
                    SculptCrystal(g, at - Up * core * 0.65f, at + Up * core * 1.85f, core * 0.64f, Color.Lerp(a, Color.white, 0.18f));
                    SculptCrystal(g, at - Up * core * 0.55f, at + new float3(core * 1.08f, core * 0.76f, 0f), core * 0.44f, a);
                    SculptCrystal(g, at - Up * core * 0.55f, at + new float3(-core * 0.88f, core * 0.96f, core * 0.36f), core * 0.38f, Mul(a, 0.80f));
                    SculptCrystal(g, at - Up * core * 0.50f, at + new float3(core * 0.20f, core * 0.52f, -core * 0.78f), core * 0.32f, Mul(a, 0.80f));
                    break;
                case 3: // orb with a floating ring
                    g.Ball(at, core * 0.82f, a);
                    g.Ring(at, new float3(0.4f, 1f, 0.2f), core * 1.32f, core * 0.11f, 10, g.Pal.Edge);
                    break;
                case 4: // star
                    g.Ball(at, core * 0.56f, a);
                    for (int k = 0; k < 6; k++)
                    {
                        float ang = k * math.PI / 3f;
                        g.Spike(at, at + new float3(math.cos(ang), math.sin(ang), 0f) * core * 1.52f, core * 0.28f, 4, Color.Lerp(a, new Color(1f, 0.97f, 0.86f), 0.32f));
                    }
                    break;
                default: // lens
                    g.Tube(at - Front * core * 0.24f, at + Front * core * 0.24f, core * 1.05f, core * 1.05f, 10, a);
                    g.Ring(at, Front, core * 1.08f, core * 0.14f, 10, g.Pal.Metal);
                    break;
            }
        }


        private static void StaffDressing(Kit g, int variant, float top, float core, float r)
        {
            float3 tie = new float3(0f, top - core * 0.3f, 0f);
            switch (variant)
            {
                case 1: // ribbons (PA-21: thickened cloth slabs prevent edge-on vanish)
                    for (int side = -1; side <= 1; side += 2)
                        g.Box(tie + new float3(side * r * 1.5f, -core * 2.2f, 0f), new float3(r * 0.72f, core * 2.25f, 0.0040f), g.Pal.Main, 0f, side * 0.14f);
                    break;
                case 2: // bead string
                    for (int k = 0; k < 5; k++) g.Ball(tie + new float3(r * 1.35f + k * 0.002f, -k * r * 1.45f, 0f), r * 0.58f, k % 2 == 0 ? g.Pal.Accent : g.Pal.Metal);
                    break;
                case 3: // feathers
                    for (int k = -1; k <= 1; k++)
                        g.Box(tie + new float3(r * 1.55f + k * r * 0.45f, -core * 1.45f, 0f), new float3(r * 0.62f, core * 1.28f, 0.0040f), g.Pal.Accent, 0f, 0.25f + k * 0.2f);
                    break;
                case 4: // paper talismans (PA-12 warm washi + PA-21 chunky sculpted parchment slabs with vermilion seal bars)
                {
                    Color washi = new Color(0.97f, 0.94f, 0.84f);
                    Color seal = Color.Lerp(g.Pal.Accent, new Color(0.86f, 0.20f, 0.16f), 0.55f);
                    for (int k = 0; k < 3; k++)
                    {
                        float a = k * 2.094f;
                        float3 d = Dir(a);
                        float3 centre = tie + d * (r * 1.65f) + new float3(0f, -core * 1.25f, 0f);
                        float yaw = -a + math.PI * 0.5f;
                        g.Box(centre, new float3(r * 1.22f, core * 1.28f, 0.0045f), washi, yaw);
                        // Top wood/cord tie bar & vermilion seal strip for 6-12m readability
                        g.Box(centre + new float3(0f, core * 1.15f, 0f), new float3(r * 1.30f, core * 0.14f, 0.0062f), g.Pal.Wrap, yaw);
                        g.Box(centre + d * 0.0052f, new float3(r * 0.42f, core * 0.72f, 0.0022f), seal, yaw);
                    }
                    break;
                }
                case 5: // cloth band carrying the region motif
                    g.Tube(tie - Up * core * 0.85f, tie, r * 1.42f, r * 1.42f, g.Sides, g.Pal.Main);
                    Engrave(g, new Plate(tie - Up * core * 0.42f + Front * r * 1.42f, new float3(1f, 0f, 0f), Up, Front, r * 1.15f, core * 0.38f), g.Spec.Motif.Region, 0, g.Pal.Accent);
                    break;
            }
        }
    }
}