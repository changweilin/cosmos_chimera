using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    // The eight weapon types added after the first seventeen (crafting.md#武器數值模型): flail, sickle, scythe, boomerang,
    // sling, blowgun, harpoon gun and war banner. Slot indices follow gear-looks.md#部件槽 for the kind's family; every
    // slot's six variants must change the silhouette (GearMeshesTests.Every_variant_of_every_slot_changes_the_shape).
    public static partial class GearMeshes
    {
        // ---------------------------------------------------------------- Blunt family: 頭部, 柄, 握把纏繩, 配重

        private static void BuildFlail(Kit g)
        {
            GearLookSpec s = g.Spec;
            const float r = 0.017f;
            float handle = g.Len * 0.45f;
            Haft(g, g.V(1), -0.04f, handle, r);
            Grip(g, g.V(2), 0f, handle * 0.55f, r);
            Pommel(g, g.V(3), new float3(0f, -0.05f, 0f), r * 1.5f);
            g.Ring(new float3(0f, handle + 0.012f, 0f), new float3(1f, 0f, 0f), 0.012f, 0.003f, 4, g.Pal.Metal);
            float size = s.Width;
            float headY = g.Len - 0.06f * size;
            // Drawn taut along +Y: a hanging chain would fold the head back onto the hand in the paperdoll and lineups.
            Chain(g, new float3(0f, handle + 0.026f, 0f), new float3(0f, headY - 0.04f * size, 0f), 0.013f, 12);
            BluntHead(g, g.V(0), headY, size);
            EraFlourish(g, new float3(0f, handle - 0.02f, 0f), r * 1.4f, 0.03f);
        }

        private static void BuildWarBanner(Kit g)
        {
            const float r = 0.017f;
            float len = Broken(g, g.Len);
            // Carried like a polearm: the hand is the origin, the butt hangs below it.
            float butt = -g.Len * 0.35f;
            float top = g.Len + butt;
            Haft(g, g.V(1), butt, math.min(top, butt + len), r);
            Grip(g, g.V(2), -0.1f, 0.12f, r);
            Pommel(g, g.V(3), new float3(0f, butt, 0f), r * 1.3f);
            if (len < g.Len * 0.9f) return;
            g.Spike(new float3(0f, top, 0f), new float3(0f, top + 0.12f, 0f), r * 1.6f, g.Sides, g.Pal.Metal);
            BannerCloth(g, g.V(0), top - 0.04f, r);
            EraFlourish(g, new float3(0f, top - 0.06f, 0f), r * 1.3f, 0.04f);
        }

        // The banner's 頭部 slot: the cloth (or plaque) under the finial, carrying the region motif.
        private static void BannerCloth(Kit g, int shape, float y, float r)
        {
            GearLookSpec s = g.Spec;
            float h = g.Len * 0.13f;              // half height
            float w = h * 0.75f * s.Width;        // half width
            const float cloth = 0.002f;
            float3 centre;
            float hu = h, hv = w;
            switch (shape)
            {
                case 0: // flag hung from a crossbar
                    g.Tube(new float3(-0.02f, y, 0f), new float3(w * 2f + 0.03f, y, 0f), r * 0.5f, r * 0.5f, 6, g.Pal.Metal);
                    centre = new float3(w + r, y - h, 0f);
                    g.Box(centre, new float3(w, h, cloth), g.Pal.Main);
                    break;
                case 1: // swallowtail
                    centre = new float3(w * 0.7f + r, y - h, 0f);
                    g.Box(centre, new float3(w * 0.7f, h, cloth), g.Pal.Main);
                    for (int k = -1; k <= 1; k += 2)
                        g.Loft(new[]
                        {
                            Sec(new float3(w * 1.4f + r, y - h + k * h * 0.5f, 0f), new float3(0f, h * 0.5f, 0f), new float3(0f, 0f, cloth)),
                            Sec(new float3(w * 2.3f + r, y - h + k * h * 0.75f, 0f), float3.zero, float3.zero),
                        }, g.Pal.Main, notch: false);
                    hv = w * 0.7f;
                    break;
                case 2: // long triangular pennant
                    g.Loft(new[]
                    {
                        Sec(new float3(r, y - h * 0.6f, 0f), new float3(0f, h * 0.6f, 0f), new float3(0f, 0f, cloth)),
                        Sec(new float3(w * 2.6f, y - h * 0.9f, 0f), float3.zero, float3.zero),
                    }, g.Pal.Main, notch: false);
                    centre = new float3(w * 0.8f, y - h * 0.65f, 0f);
                    hu = h * 0.4f;
                    hv = w * 0.6f;
                    break;
                case 3: // tall vertical banner beside the pole, held out by a short arm
                    g.Tube(new float3(0f, y, 0f), new float3(w * 1.2f + r, y, 0f), r * 0.45f, r * 0.45f, 6, g.Pal.Second);
                    centre = new float3(w * 0.6f + r, y - h * 1.8f, 0f);
                    g.Box(centre, new float3(w * 0.6f, h * 1.8f, cloth), g.Pal.Main);
                    g.Box(centre + new float3(0f, -h * 1.8f, 0f), new float3(w * 0.6f, 0.01f, cloth * 1.5f), g.Pal.Accent);
                    hu = h * 1.4f;
                    hv = w * 0.5f;
                    break;
                case 4: // round metal standard on a crossbar
                    g.Tube(new float3(-w * 0.9f, y, 0f), new float3(w * 0.9f, y, 0f), r * 0.5f, r * 0.5f, 6, g.Pal.Metal);
                    centre = new float3(0f, y - w * 0.9f, 0f);
                    g.Tube(centre - Front * 0.006f, centre + Front * 0.006f, w * 0.75f, w * 0.75f, 12, g.Pal.Metal);
                    g.Ring(centre + Front * 0.007f, Front, w * 0.75f, 0.004f, 12, g.Pal.Accent);
                    g.Tube(centre + new float3(0f, -w * 1.1f, -0.005f), centre + new float3(0f, -w * 1.1f, 0.005f), w * 0.35f, w * 0.35f, 10, g.Pal.Edge);
                    hu = hv = w * 0.5f;
                    break;
                default: // streamers on a crossbar
                    g.Tube(new float3(-w * 0.8f, y, 0f), new float3(w * 0.8f, y, 0f), r * 0.5f, r * 0.5f, 6, g.Pal.Metal);
                    for (int k = 0; k < 4; k++)
                    {
                        float x = math.lerp(-w * 0.65f, w * 0.65f, k / 3f);
                        float drop = h * (1.2f + 0.35f * (k % 2));
                        g.Box(new float3(x, y - drop, 0f), new float3(w * 0.14f, drop, cloth), k % 2 == 0 ? g.Pal.Main : g.Pal.Accent);
                    }
                    centre = new float3(-w * 0.65f, y - h * 1.2f, 0f);
                    hu = h * 0.9f;
                    hv = w * 0.12f;
                    break;
            }

            // The plaque is 6 mm thick, the cloth 2 mm: the motif sits just proud of either face.
            float proud = shape == 4 ? 0.0075f : cloth * 2f + 0.001f;
            Engrave(g, new Plate(centre + Front * proud, Up, new float3(1f, 0f, 0f), Front, hu * 0.7f, hv * 0.7f),
                s.Motif.Region, shape & 1, g.Pal.Accent);
        }

        // Alternating links from a to b; capped so a long chain cannot blow the 2400-triangle budget.
        private static void Chain(Kit g, float3 a, float3 b, float linkR, int maxLinks)
        {
            float len = math.length(b - a);
            if (len < 1e-4f) return;
            float3 dir = (b - a) / len;
            int links = math.clamp((int)(len / (linkR * 1.6f)), 2, maxLinks);
            for (int k = 0; k < links; k++)
            {
                float3 c = a + dir * (len * (k + 0.5f) / links);
                g.Ring(c, k % 2 == 0 ? new float3(1f, 0f, 0f) : Front, linkR, linkR * 0.22f, 4, g.Pal.Metal);
            }
        }

        // ---------------------------------------------------------------- Blade family: 刃身, 護手, 握柄, 柄頭, 刃面紋樣

        private static void BuildSickle(Kit g)
        {
            GearLookSpec s = g.Spec;
            const float r = 0.015f;
            float top = g.Len * 0.55f;
            Grip(g, g.V(2), 0f, top, r);
            Guard(g, g.V(1), top + 0.008f, 0.06f);
            g.Tube(new float3(0f, top, 0f), new float3(0f, top + 0.035f, 0f), r * 1.15f, r, g.Sides, g.Pal.Metal);
            HookBlade(g, new float3(0f, top + 0.03f, 0f), g.Len * 0.5f, 0.032f * s.Width, g.V(0), g.V(4));
            SickleButt(g, g.V(3), new float3(0f, -0.012f, 0f), r);
            EraFlourish(g, new float3(0f, top - 0.02f, 0f), r * 1.2f, 0.03f);
        }

        // The sickle's 柄頭 slot; two of its six are the chain-sickle's chain and weight.
        private static void SickleButt(Kit g, int variant, float3 at, float r)
        {
            switch (variant)
            {
                case 0: g.Ball(at, r * 1.3f, g.Pal.Metal); break;
                case 1: g.Ring(at - Up * r * 1.2f, Front, r * 1.1f, r * 0.25f, 6, g.Pal.Metal); break;
                case 2: // chain and round weight
                    Chain(g, at, at - Up * 0.2f, 0.016f, 6);
                    g.Ball(at - Up * 0.23f, r * 1.8f, g.Pal.Metal);
                    break;
                case 3: // chain and spiked weight
                    Chain(g, at, at - Up * 0.2f, 0.016f, 6);
                    g.Ball(at - Up * 0.23f, r * 1.4f, g.Pal.Metal);
                    for (int k = 0; k < 4; k++)
                        g.Spike(at - Up * 0.23f, at - Up * 0.23f + Dir(k * math.PI / 2f) * r * 3f, r * 0.4f, 4, g.Pal.Edge);
                    break;
                case 4: g.Spike(at + Up * r * 0.5f, at - Up * r * 3f, r, 5, g.Pal.Metal); break;
                default: g.Tube(at, at - Up * 0.12f, r * 0.8f, r * 2.2f, 6, g.Pal.Accent); break; // tassel
            }
        }

        private static void BuildScythe(Kit g)
        {
            GearLookSpec s = g.Spec;
            const float r = 0.017f;
            float len = Broken(g, g.Len);
            float butt = -g.Len * 0.3f;
            float top = g.Len + butt;
            Haft(g, 0, butt, math.min(top, butt + len), r);
            Grip(g, g.V(2), -0.1f, 0.12f, r);
            Pommel(g, g.V(3), new float3(0f, butt, 0f), r * 1.3f);
            SnathNibs(g, g.V(1), top, r);
            if (len < g.Len * 0.9f) return;
            g.Tube(new float3(0f, top - 0.05f, 0f), new float3(0f, top + 0.01f, 0f), r * 1.3f, r * 1.2f, g.Sides, g.Pal.Metal);
            HookBlade(g, new float3(0f, top - 0.02f, 0f), 0.62f * s.Width, 0.055f * s.Width, g.V(0), g.V(4));
            EraFlourish(g, new float3(0f, top - 0.1f, 0f), r * 1.3f, 0.05f);
        }

        // The scythe's 護手 slot: the hand nibs and collars along the snath.
        private static void SnathNibs(Kit g, int variant, float top, float r)
        {
            float mid = top * 0.45f;
            switch (variant)
            {
                case 0:
                    g.Tube(new float3(0f, mid, 0f), new float3(0f, mid, 0.13f), r * 0.6f, r * 0.55f, 6, g.Pal.Second);
                    break;
                case 1:
                    for (int k = 0; k < 2; k++)
                        g.Tube(new float3(0f, mid * (0.6f + 0.6f * k), 0f), new float3(0f, mid * (0.6f + 0.6f * k), 0.12f), r * 0.6f, r * 0.55f, 6, g.Pal.Second);
                    break;
                case 2: // crossbar through the snath
                    g.Tube(new float3(-0.09f, mid, 0f), new float3(0.09f, mid, 0f), r * 0.55f, r * 0.55f, 6, g.Pal.Second);
                    break;
                case 3: // paired iron collars
                    for (int k = 0; k < 2; k++)
                        g.Tube(new float3(0f, mid + k * 0.05f - 0.006f, 0f), new float3(0f, mid + k * 0.05f + 0.006f, 0f), r * 1.35f, r * 1.35f, g.Sides, g.Pal.Metal);
                    break;
                case 4: // nib with an iron ring at the head
                    g.Tube(new float3(0f, mid, 0f), new float3(0f, mid, 0.13f), r * 0.6f, r * 0.55f, 6, g.Pal.Second);
                    g.Ring(new float3(0f, top - 0.12f, 0f), Up, r * 1.4f, r * 0.25f, 8, g.Pal.Metal);
                    break;
                default: // tassel under the blade collar
                    g.Tube(new float3(0f, top - 0.06f, 0f), new float3(0f, top - 0.25f, 0f), r * 1.3f, r * 3f, 8, g.Pal.Accent);
                    break;
            }
        }

        // (lift, droop, width, extra) per 刃身 shape: the edge runs out along -X with y = reach·(lift·t − droop·t²).
        private static readonly (float lift, float droop, float width, int extra)[] HookShapes =
        {
            (0.35f, 0.75f, 1f, 0),    // crescent
            (0.05f, 0.12f, 0.85f, 0), // near-straight kama
            (0.6f, 1.25f, 0.9f, 0),   // deep hook
            (0.1f, 0.3f, 1.6f, 0),    // broad cleaver
            (0.3f, 0.6f, 1f, 1),      // serrated inner edge
            (0.25f, 0.55f, 1f, 2),    // back spur
        };

        // A blade set across the haft: BladeAlong bends only along +X, so it cannot run out sideways and hook.
        private static void HookBlade(Kit g, float3 root, float reach, float width, int shape, int face)
        {
            (float lift, float droop, float wk, int extra) = HookShapes[shape];
            lift += g.Spec.Curvature * 0.2f;
            float thick = width * 0.2f * g.Spec.Thickness;
            const int segs = 9;
            var sections = new (float3, float3, float3)[segs + 1];
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float3 side = HookSide(lift, droop, t);
                float w = i == segs ? 0f : width * wk * (1f - t * t * 0.85f) * g.Wobble();
                sections[i] = Sec(HookAt(root, reach, lift, droop, t), side * w, new float3(0f, 0f, thick * math.max(1f - t, 0.2f)));
            }
            g.Loft(sections, g.Pal.Metal, notch: true, edge: g.Pal.Edge);

            if (extra == 1)
                for (int k = 1; k <= 4; k++)
                {
                    float t = k / 5.5f;
                    float3 c = HookAt(root, reach, lift, droop, t), side = HookSide(lift, droop, t);
                    float w = width * wk * (1f - t * t * 0.85f);
                    g.Spike(c - side * w * 0.8f, c - side * w * 1.5f, width * 0.18f, 3, g.Pal.Edge);
                }
            else if (extra == 2)
                g.Spike(root, root + new float3(reach * 0.3f, reach * 0.12f, 0f), width * 0.45f, 4, g.Pal.Metal);

            // REQ: gear-looks.md#部件槽 (刃面紋樣).
            const float tm = 0.35f;
            float3 mid = HookAt(root, reach, lift, droop, tm), across = HookSide(lift, droop, tm);
            float3 along = math.normalize(HookAt(root, reach, lift, droop, tm + 0.05f) - mid);
            float hw = width * wk * (1f - tm * tm * 0.85f);
            float hu = reach * 0.2f, hv = hw * 0.45f;
            for (int f = -1; f <= 1; f += 2)
            {
                var n = new float3(0f, 0f, f);
                float3 o = mid + n * thick * 0.75f;
                switch (face)
                {
                    case 0:
                        g.Bar(o - along * hu, o + along * hu, hw * 0.1f, 0.0012f, n, Mul(g.Pal.Metal, 0.7f));
                        break;
                    case 1:
                    case 2:
                        Engrave(g, new Plate(o, along, across, n, hu, hv), g.Spec.Motif.Region, face - 1, g.Pal.Accent);
                        break;
                    case 3: // twin fullers
                        for (int k = -1; k <= 1; k += 2)
                            g.Bar(o - along * hu + across * hw * 0.25f * k, o + along * hu + across * hw * 0.25f * k, hw * 0.06f, 0.0012f, n, Mul(g.Pal.Metal, 0.7f));
                        break;
                    case 4: // row of inlaid studs
                        for (int k = 0; k < 4; k++)
                            g.Ball(o + along * hu * (k / 1.5f - 1f), hw * 0.09f, g.Pal.Accent);
                        break;
                    default: // raised spine along the back edge
                        g.Bar(o - along * hu * 1.4f + across * hw * 0.6f, o + along * hu * 1.4f + across * hw * 0.6f, hw * 0.08f, 0.002f, n, g.Pal.Edge);
                        break;
                }
            }

            Cracks(g, new Plate(mid + new float3(0f, 0f, thick * 0.8f), along, across, Front, hu, hv));
        }

        private static float3 HookAt(float3 root, float reach, float lift, float droop, float t) =>
            root + new float3(-reach * t, reach * (lift * t - droop * t * t), 0f);

        // Unit normal to the edge curve inside the blade plane (it points to the convex, upper side).
        private static float3 HookSide(float lift, float droop, float t)
        {
            float2 tangent = math.normalize(new float2(-1f, lift - 2f * droop * t));
            return new float3(-tangent.y, tangent.x, 0f) * -1f;
        }

        // ---------------------------------------------------------------- Thrown family: 刃身, 握段, 尾羽／穗

        private static void BuildBoomerang(Kit g)
        {
            GearLookSpec s = g.Spec;
            float r = g.Len * 0.5f;
            float w = r * 0.22f * s.Width;
            float bend = s.Curvature * 0.25f;
            switch (g.V(0))
            {
                case 0: // classic elbow
                    BoomerangArm(g, math.radians(35f), r, w, bend);
                    BoomerangArm(g, math.radians(145f), r, w, -bend);
                    break;
                case 1: // hooked: one long arm, one short curl
                    BoomerangArm(g, math.radians(20f), r * 1.1f, w, bend + 0.15f);
                    BoomerangArm(g, math.radians(200f), r * 0.55f, w * 0.9f, 0.6f);
                    break;
                case 2: // three-blade
                    for (int k = 0; k < 3; k++) BoomerangArm(g, math.radians(90f + k * 120f), r * 0.85f, w * 0.9f, bend);
                    break;
                case 3: // broad chakram
                    g.Ring(float3.zero, Front, r * 0.8f, r * 0.12f, 14, g.Pal.Metal);
                    g.Ring(float3.zero, Front, r * 0.95f, r * 0.03f, 14, g.Pal.Edge);
                    break;
                case 4: // chakram with inward teeth
                    g.Ring(float3.zero, Front, r * 0.85f, r * 0.07f, 12, g.Pal.Metal);
                    for (int k = 0; k < 6; k++)
                    {
                        var d = new float3(math.cos(k * math.PI / 3f), math.sin(k * math.PI / 3f), 0f);
                        g.Spike(d * r * 0.82f, d * r * 0.5f, r * 0.07f, 3, g.Pal.Edge);
                    }
                    break;
                default: // four-armed cross
                    for (int k = 0; k < 4; k++) BoomerangArm(g, math.radians(45f + k * 90f), r * 0.8f, w * 0.85f, bend);
                    break;
            }

            // 握段: what the throwing hand holds at the elbow.
            switch (g.V(1))
            {
                case 0: g.Box(float3.zero, new float3(w * 0.9f, w * 0.9f, 0.009f), g.Pal.Wrap, 0f, 0.4f); break;
                case 1:
                    for (int k = -1; k <= 1; k += 2) g.Tube(new float3(k * w * 0.4f, 0f, -0.009f), new float3(k * w * 0.4f, 0f, 0.009f), w * 0.15f, w * 0.15f, 6, g.Pal.Metal);
                    break;
                case 2: g.Gem(new float3(0f, 0f, 0.006f), Front, w * 0.35f, w * 0.3f, g.Pal.Accent); break;
                case 3: g.Box(new float3(0f, 0f, 0.0065f), new float3(w * 1.1f, w * 0.25f, 0.001f), g.Pal.Accent); break;
                case 4:
                    Engrave(g, new Plate(new float3(0f, 0f, 0.0075f), Up, new float3(1f, 0f, 0f), Front, w * 0.8f, w * 0.8f), s.Motif.Region, 0, g.Pal.Accent);
                    break;
                default: g.Ring(new float3(0f, -w * 0.2f, 0f), Front, w * 0.35f, w * 0.08f, 8, g.Pal.Metal); break;
            }

            // 尾羽／穗.
            var tie = new float3(0f, -w * 0.6f, 0f);
            switch (g.V(2))
            {
                case 1: g.Tube(tie, tie + new float3(0.01f, -r * 0.45f, 0f), r * 0.03f, r * 0.1f, 5, g.Pal.Accent); break;
                case 2:
                    for (int side = -1; side <= 1; side += 2)
                        g.Box(tie + new float3(side * r * 0.08f, -r * 0.25f, 0f), new float3(r * 0.04f, r * 0.22f, 0.0012f), g.Pal.Accent, 0f, side * 0.3f);
                    break;
                case 3:
                    for (int k = 0; k < 3; k++) g.Ball(tie - Up * (r * 0.1f * (k + 1)), r * 0.045f, k == 1 ? g.Pal.Accent : g.Pal.Metal);
                    break;
                case 4: // feather
                    g.Loft(new[]
                    {
                        Sec(tie, new float3(0.002f, 0f, 0f), new float3(0f, 0f, 0.002f)),
                        Sec(tie + new float3(0.01f, -r * 0.25f, 0f), new float3(r * 0.06f, 0f, 0f), new float3(0f, 0f, 0.0015f)),
                        Sec(tie + new float3(0.02f, -r * 0.5f, 0f), new float3(0.001f, 0f, 0f), new float3(0f, 0f, 0.001f)),
                    }, g.Pal.Accent, notch: false);
                    break;
                case 5: g.Box(tie + new float3(r * 0.05f, -r * 0.42f, 0f), new float3(r * 0.035f, r * 0.4f, 0.0012f), g.Pal.Main, 0f, 0.2f); break;
            }
        }

        private static void BoomerangArm(Kit g, float angle, float len, float width, float bend)
        {
            var dir = new float3(math.cos(angle), math.sin(angle), 0f);
            var side = new float3(-dir.y, dir.x, 0f);
            float thick = 0.006f * g.Spec.Thickness;
            var sections = new (float3, float3, float3)[5];
            for (int i = 0; i < sections.Length; i++)
            {
                float t = i / 4f;
                float3 c = dir * len * t + side * bend * len * t * t;
                sections[i] = Sec(c, side * width * (1f - t * 0.55f) * g.Wobble(), new float3(0f, 0f, thick * (1f - t * 0.4f)));
            }
            g.Loft(sections, g.Pal.Second, notch: true, edge: g.Pal.Edge);
        }

        private static readonly Color Stone = new Color(0.52f, 0.5f, 0.47f);

        private static void BuildSling(Kit g)
        {
            GearLookSpec s = g.Spec;
            float pouchY = g.Len * 0.88f;
            float spread = 0.03f * s.Width;
            for (int side = -1; side <= 1; side += 2)
                g.Tube(new float3(side * 0.004f, 0.02f, 0f), new float3(side * spread, pouchY, 0f), 0.0025f, 0.0025f, 4, g.Pal.Wrap);

            // 刃身: the pouch and its shot.
            var c = new float3(0f, pouchY + spread * 0.5f, 0f);
            switch (g.V(0))
            {
                case 0: // leather cup and a round stone
                    g.Ellipsoid(c, new float3(spread * 1.1f, spread * 0.8f, spread * 0.5f), g.Pal.Wrap);
                    g.Ball(c + Front * spread * 0.2f, spread * 0.5f, Stone);
                    break;
                case 1: // net over the stone
                    g.Ball(c, spread * 0.6f, Stone);
                    for (int k = -1; k <= 1; k += 2)
                        g.Bar(c + new float3(-spread, k * spread * 0.7f, spread * 0.55f), c + new float3(spread, -k * spread * 0.7f, spread * 0.55f), 0.0015f, 0.001f, Front, g.Pal.Accent);
                    break;
                case 2: // diamond pad
                    g.Box(c, new float3(spread * 0.9f, spread * 0.9f, 0.003f), g.Pal.Main, 0f, math.PI / 4f);
                    g.Ball(c + Front * spread * 0.3f, spread * 0.45f, Stone);
                    break;
                case 3: // split pouch with a cast bullet
                    for (int k = -1; k <= 1; k += 2) g.Box(c + new float3(k * spread * 0.5f, 0f, 0f), new float3(spread * 0.45f, spread * 0.7f, 0.003f), g.Pal.Wrap, 0f, k * 0.25f);
                    g.Gem(c + Front * spread * 0.3f, Up, spread * 0.35f, spread * 0.8f, g.Pal.Metal);
                    break;
                case 4: // wide woven pad holding two stones
                    g.Box(c, new float3(spread * 1.5f, spread * 0.6f, 0.003f), g.Pal.Second);
                    for (int k = -1; k <= 1; k += 2) g.Ball(c + new float3(k * spread * 0.55f, 0f, spread * 0.35f), spread * 0.38f, Stone);
                    break;
                default: // metal cup and a glowing core
                    g.Tube(c - Front * spread * 0.4f, c, spread * 0.5f, spread * 0.9f, 8, g.Pal.Metal);
                    g.Ball(c + Front * spread * 0.15f, spread * 0.45f, g.Pal.Accent);
                    break;
            }

            // 握段: the hand end of the cords.
            switch (g.V(1))
            {
                case 0: g.Ring(new float3(0f, -0.01f, 0f), Front, 0.015f, 0.003f, 8, g.Pal.Wrap); break;
                case 1:
                    g.Ball(new float3(0f, 0.01f, 0f), 0.009f, g.Pal.Wrap);
                    g.Tube(new float3(-0.025f, -0.005f, 0f), new float3(0.025f, -0.005f, 0f), 0.004f, 0.004f, 5, g.Pal.Second);
                    break;
                case 2: g.Tube(new float3(0f, -0.09f, 0f), new float3(0f, 0.02f, 0f), 0.011f, 0.01f, g.Sides, g.Pal.Second); break;
                case 3:
                    for (int k = -1; k <= 1; k += 2) g.Ring(new float3(k * 0.012f, -0.012f, 0f), Front, 0.012f, 0.0025f, 6, g.Pal.Wrap);
                    break;
                case 4:
                    for (int k = 0; k < 3; k++) g.Ball(new float3(0f, 0.03f * k, 0f), 0.006f, g.Pal.Accent);
                    break;
                default:
                    g.Ring(new float3(0f, -0.012f, 0f), Front, 0.014f, 0.0035f, 8, g.Pal.Metal);
                    g.Box(new float3(0f, -0.035f, 0f), new float3(0.01f, 0.012f, 0.002f), g.Pal.Wrap);
                    break;
            }

            // 尾羽／穗: the release cord's tail at the hand.
            var tie = new float3(0.01f, 0f, 0f);
            switch (g.V(2))
            {
                case 1: g.Tube(tie, tie + new float3(0.01f, -0.14f, 0f), 0.004f, 0.014f, 5, g.Pal.Accent); break;
                case 2:
                    for (int side = -1; side <= 1; side += 2)
                        g.Box(tie + new float3(side * 0.012f, -0.07f, 0f), new float3(0.005f, 0.06f, 0.0012f), g.Pal.Main, 0f, side * 0.25f);
                    break;
                case 3: // pouch of spare stones
                    g.Ellipsoid(tie + new float3(0.02f, -0.07f, 0f), new float3(0.025f, 0.035f, 0.02f), g.Pal.Wrap);
                    break;
                case 4: // feather
                    g.Loft(new[]
                    {
                        Sec(tie, new float3(0.002f, 0f, 0f), new float3(0f, 0f, 0.002f)),
                        Sec(tie + new float3(0.01f, -0.06f, 0f), new float3(0.012f, 0f, 0f), new float3(0f, 0f, 0.0015f)),
                        Sec(tie + new float3(0.02f, -0.12f, 0f), new float3(0.001f, 0f, 0f), new float3(0f, 0f, 0.001f)),
                    }, g.Pal.Accent, notch: false);
                    break;
                case 5: g.Tube(tie, tie + new float3(0.02f, -0.25f, 0f), 0.003f, 0.003f, 4, g.Pal.Wrap); break;
            }
            EraFlourish(g, new float3(0f, 0.05f, 0f), 0.008f, 0.02f);
        }

        // ---------------------------------------------------------------- Bow family: 弓臂, 握把, 弦／機括, 箭槽

        // A blowgun has no limbs or string: 弓臂 is the tube, 弦／機括 the mouthpiece, 箭槽 the darts.
        private static void BuildBlowgun(Kit g)
        {
            GearLookSpec s = g.Spec;
            float r = 0.013f * s.Width;
            const float mouth = -0.22f;
            float muzzle = g.Len + mouth;
            BlowTube(g, g.V(0), mouth, muzzle, r);
            // Thicker than the tube so the grip reads over it.
            Grip(g, g.V(1), -0.07f, 0.07f, r * 1.25f);
            var m = new float3(0f, mouth, 0f);
            switch (g.V(2))
            {
                case 0: g.Tube(m - Up * 0.015f, m + Up * 0.01f, r * 1.3f, r * 1.3f, g.Sides, g.Pal.Second); break;
                case 1: g.Tube(m - Up * 0.04f, m + Up * 0.01f, r * 2f, r, g.Sides, g.Pal.Second); break;
                case 2: g.Ball(m - Up * 0.012f, r * 1.6f, g.Pal.Accent); break;
                case 3: g.Tube(m - Up * 0.035f, m + Up * 0.01f, r * 2.2f, r * 1.3f, 10, g.Pal.Edge); break;
                case 4: g.Box(m - Up * 0.012f, new float3(r * 1.5f, 0.02f, r * 1.5f), g.Pal.Metal); break;
                default:
                    g.Box(m - Up * 0.015f, new float3(r * 1.4f, 0.025f, r * 1.4f), g.Pal.Second, math.PI / 4f);
                    g.Gem(m - Up * 0.015f + Front * r * 1.4f, Front, r * 0.6f, r * 0.5f, g.Pal.Accent);
                    break;
            }

            var tip = new float3(0f, muzzle, 0f);
            switch (g.V(3))
            {
                case 1: // side quiver tube
                    g.Tube(new float3(r * 2.4f, 0.05f, 0f), new float3(r * 2.4f, 0.28f, 0f), r * 1.1f, r * 1.1f, 6, g.Pal.Wrap);
                    break;
                case 2: // darts tied along the tube
                    for (int k = -1; k <= 1; k++)
                    {
                        var a = new float3(k * r * 0.7f, 0.1f, r * 1.3f);
                        g.Tube(a, a + Up * 0.14f, 0.0015f, 0.0015f, 3, g.Pal.Second);
                        g.Spike(a + Up * 0.14f, a + Up * 0.16f, 0.003f, 3, g.Pal.Metal);
                    }
                    break;
                case 3: g.Box(new float3(0f, -0.11f, -r * 2.2f), new float3(r * 1.4f, 0.03f, r), g.Pal.Wrap); break;
                case 4: g.Ball(tip - Up * 0.03f + Front * r * 1.2f, r * 0.4f, g.Pal.Accent); break;
                case 5:
                    for (int side = -1; side <= 1; side += 2)
                        g.Box(tip - Up * 0.08f + new float3(side * r * 1.3f, 0f, 0f), new float3(r * 0.5f, 0.04f, 0.0012f), g.Pal.Accent, 0f, side * 0.4f);
                    break;
            }
            EraFlourish(g, new float3(0f, 0.12f, 0f), r * 1.3f, 0.04f);
        }

        private static void BlowTube(Kit g, int variant, float y0, float y1, float r)
        {
            float len = y1 - y0;
            var a = new float3(0f, y0, 0f);
            var b = new float3(0f, y1, 0f);
            switch (variant)
            {
                case 0: // bamboo with nodes
                    g.Tube(a, b, r, r * 0.95f, g.Sides, g.Pal.Second);
                    for (int k = 1; k < 4; k++)
                        g.Tube(a + Up * (len * k / 4f - 0.006f), a + Up * (len * k / 4f + 0.006f), r * 1.12f, r * 1.12f, g.Sides, Mul(g.Pal.Second, 0.85f));
                    break;
                case 1: g.Tube(a, b, r * 1.3f, r * 0.8f, g.Sides, g.Pal.Second); break;
                case 2: // two pieces joined by a ferrule
                    g.Tube(a, b, r, r, g.Sides, g.Pal.Second);
                    g.Tube(a + Up * (len * 0.5f - 0.03f), a + Up * (len * 0.5f + 0.03f), r * 1.3f, r * 1.3f, g.Sides, g.Pal.Metal);
                    break;
                case 3: // drawn metal pipe
                    g.Tube(a, b, r * 0.85f, r * 0.85f, g.Sides, g.Pal.Metal);
                    g.Tube(b - Up * 0.02f, b, r * 1.15f, r * 1.15f, g.Sides, g.Pal.Edge);
                    break;
                case 4: // spiral-wrapped
                    g.Tube(a, b, r, r, g.Sides, g.Pal.Second);
                    for (int k = 0; k < 5; k++)
                    {
                        float ya = y0 + len * k / 5f;
                        g.Bar(new float3(-r, ya, r * 0.7f), new float3(r, ya + len / 5f, r * 0.7f), r * 0.2f, r * 0.12f, Front, g.Pal.Wrap);
                    }
                    break;
                default: // flared muzzle
                    g.Tube(a, b - Up * 0.06f, r, r, g.Sides, g.Pal.Second);
                    g.Tube(b - Up * 0.06f, b, r, r * 1.9f, g.Sides, g.Pal.Metal);
                    break;
            }
        }

        private static void BuildHarpoonGun(Kit g)
        {
            GearLookSpec s = g.Spec;
            float len = g.Len;
            float w = 0.03f * s.Width;
            float frontY = len * 0.72f;
            float barrelZ = w * 1.5f;

            // 握把: the stock, along +Y from the trigger hand.
            switch (g.V(1))
            {
                case 0: g.Box(new float3(0f, len * 0.3f, 0f), new float3(w, len * 0.42f, w * 1.2f * s.Thickness), g.Pal.Second); break;
                case 1: // pistol grip under a short body
                    g.Box(new float3(0f, len * 0.35f, 0f), new float3(w, len * 0.38f, w * 1.1f), g.Pal.Second);
                    g.Box(new float3(0f, -0.02f, -w * 2f), new float3(w * 0.8f, 0.06f, w), g.Pal.Wrap);
                    break;
                case 2: // tubular frame
                    for (int side = -1; side <= 1; side += 2)
                        g.Tube(new float3(side * w * 0.7f, -0.06f, 0f), new float3(side * w * 0.7f, frontY, 0f), w * 0.3f, w * 0.3f, 5, g.Pal.Metal);
                    break;
                case 3: // ornate stock with a motif panel
                    g.Box(new float3(0f, len * 0.3f, 0f), new float3(w, len * 0.42f, w * 1.2f), g.Pal.Main);
                    Engrave(g, new Plate(new float3(w * 1.02f, len * 0.3f, 0f), Up, Front, new float3(1f, 0f, 0f), len * 0.25f, w), s.Motif.Region, 1, g.Pal.Accent);
                    break;
                case 4: // rifle stock with a curved butt
                    g.Box(new float3(0f, len * 0.3f, 0f), new float3(w, len * 0.42f, w * 1.2f), g.Pal.Second);
                    g.Loft(new[]
                    {
                        Sec(new float3(0f, -0.02f, 0f), new float3(w, 0f, 0f), new float3(0f, 0f, w * 1.2f)),
                        Sec(new float3(0f, -len * 0.22f, -w * 1.4f), new float3(w * 1.1f, 0f, 0f), new float3(0f, 0f, w * 2f)),
                    }, g.Pal.Second, notch: false, square: true);
                    break;
                default: // stock with a padded shoulder rest
                    g.Box(new float3(0f, len * 0.3f, 0f), new float3(w, len * 0.42f, w * 1.2f), g.Pal.Second);
                    g.Ellipsoid(new float3(0f, -0.13f, 0f), new float3(w * 1.3f, w * 0.9f, w * 1.6f), g.Pal.Wrap);
                    break;
            }

            g.Tube(new float3(0f, 0.02f, barrelZ), new float3(0f, frontY, barrelZ), w * 0.45f, w * 0.45f, g.Sides, g.Pal.Metal);

            // 弓臂: what throws the harpoon.
            var front = new float3(0f, frontY, barrelZ);
            switch (g.V(0))
            {
                case 0: // bow prod
                case 4: // recurve prod with tip rings
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var tipAt = new float3(side * len * 0.3f, frontY - len * 0.12f, 0f);
                        g.Loft(new[]
                        {
                            Sec(new float3(0f, frontY, 0f), new float3(0f, 0.02f, 0f), new float3(0f, 0f, 0.013f)),
                            Sec(tipAt, new float3(0f, 0.008f, 0f), new float3(0f, 0f, 0.006f)),
                        }, g.Pal.Metal, notch: false);
                        if (g.V(0) == 4) g.Ring(tipAt, Front, 0.022f, 0.004f, 8, g.Pal.Edge);
                    }
                    g.Tube(new float3(-len * 0.3f, frontY - len * 0.12f, 0f), new float3(len * 0.3f, frontY - len * 0.12f, 0f), 0.002f, 0.002f, 3, StringCol);
                    break;
                case 1: // twin elastic bands
                    for (int side = -1; side <= 1; side += 2)
                        g.Tube(front + new float3(side * w * 0.6f, 0f, 0f), new float3(side * w * 0.6f, len * 0.35f, barrelZ + w * 0.4f), w * 0.15f, w * 0.15f, 5, g.Pal.Wrap);
                    break;
                case 2: // pressure tank under the barrel
                    g.Tube(new float3(0f, len * 0.4f, -w * 2.2f), new float3(0f, frontY, -w * 2.2f), w * 0.9f, w * 0.9f, 10, g.Pal.Metal);
                    g.Ball(new float3(0f, frontY, -w * 2.2f), w * 0.9f, g.Pal.Metal);
                    break;
                case 3: // spring coils along the barrel
                    for (int k = 0; k < 6; k++)
                        g.Ring(new float3(0f, len * 0.35f + k * len * 0.06f, barrelZ), Up, w * 0.65f, w * 0.1f, 8, g.Pal.Edge);
                    break;
                default: // muzzle collar with gas vents
                    g.Tube(front, front + Up * 0.05f, w * 0.7f, w * 0.7f, 10, g.Pal.Metal);
                    for (int k = 0; k < 4; k++)
                        g.Box(front + Up * 0.025f + Dir(k * math.PI / 2f) * w * 0.72f, new float3(w * 0.12f, 0.012f, w * 0.12f), g.Pal.Edge, k * math.PI / 2f);
                    break;
            }

            // 弦／機括: line handling and the trigger work.
            switch (g.V(2))
            {
                case 0: // line reel on the side
                    g.Tube(new float3(w * 1.05f, len * 0.2f, 0f), new float3(w * 1.6f, len * 0.2f, 0f), w * 1.5f, w * 1.5f, 10, g.Pal.Metal);
                    g.Ring(new float3(w * 1.33f, len * 0.2f, 0f), new float3(1f, 0f, 0f), w * 1.1f, w * 0.25f, 10, g.Pal.Wrap);
                    break;
                case 1: // rope coil hung under the front
                    for (int k = 0; k < 3; k++)
                        g.Ring(new float3(0f, frontY - 0.08f - k * 0.012f, -w * 1.8f), Up, w * 1.1f, w * 0.12f, 8, g.Pal.Wrap);
                    break;
                case 2: g.Ring(new float3(0f, 0.02f, -w * 1.6f), new float3(1f, 0f, 0f), w * 0.9f, w * 0.12f, 6, g.Pal.Metal, 0f, math.PI); break;
                case 3: g.Box(new float3(0f, len * 0.5f, -w * 1.5f), new float3(w * 0.7f, len * 0.1f, w * 0.5f), g.Pal.Wrap); break; // pump slide
                case 4: // pressure gauge
                    g.Tube(new float3(w * 1.05f, len * 0.15f, w * 0.5f), new float3(w * 1.5f, len * 0.15f, w * 0.5f), w * 0.6f, w * 0.6f, 10, g.Pal.Edge);
                    g.Gem(new float3(w * 1.55f, len * 0.15f, w * 0.5f), new float3(1f, 0f, 0f), w * 0.3f, w * 0.15f, g.Pal.Accent);
                    break;
                default: // cocking crank
                    g.Tube(new float3(-w * 2f, 0.04f, 0f), new float3(w * 2f, 0.04f, 0f), w * 0.3f, w * 0.3f, 6, g.Pal.Metal);
                    g.Tube(new float3(w * 2f, 0.04f, 0f), new float3(w * 2f, -0.02f, w * 1.6f), w * 0.2f, w * 0.2f, 5, g.Pal.Wrap);
                    break;
            }

            // 箭槽: the loaded harpoon.
            var shaftEnd = new float3(0f, len * 0.95f, barrelZ);
            g.Tube(new float3(0f, len * 0.3f, barrelZ), shaftEnd, 0.005f, 0.005f, 4, g.Pal.Second);
            float hw = 0.022f * s.Width;
            switch (g.V(3))
            {
                case 0: // barbed point
                    g.Spike(shaftEnd, shaftEnd + Up * 0.08f, hw * 0.6f, 4, g.Pal.Metal);
                    for (int side = -1; side <= 1; side += 2) g.Spike(shaftEnd + Up * 0.03f, shaftEnd + new float3(side * hw * 1.4f, -0.02f, 0f), 0.004f, 4, g.Pal.Metal);
                    break;
                case 1: // trident
                    g.Box(shaftEnd, new float3(hw * 1.6f, 0.006f, 0.006f), g.Pal.Metal);
                    for (int k = -1; k <= 1; k++) g.Spike(shaftEnd + new float3(k * hw * 1.4f, 0f, 0f), shaftEnd + new float3(k * hw * 1.4f, 0.08f, 0f), 0.006f, 4, g.Pal.Metal);
                    break;
                case 2: // toggling head
                    g.Box(shaftEnd + Up * 0.03f, new float3(hw * 0.4f, 0.04f, hw * 0.25f), g.Pal.Metal, 0f, 0.35f);
                    break;
                case 3: BladeAlong(g, shaftEnd, Up, 0.1f, hw, 0, 0f, 0); break; // broad leaf
                case 4: // grapnel
                    for (int k = 0; k < 4; k++)
                    {
                        float3 d = Dir(k * math.PI / 2f);
                        g.Tube(shaftEnd + Up * 0.04f, shaftEnd + Up * 0.02f + d * hw * 1.6f, 0.004f, 0.003f, 4, g.Pal.Metal);
                        g.Spike(shaftEnd + Up * 0.02f + d * hw * 1.6f, shaftEnd + Up * 0.05f + d * hw * 1.9f, 0.004f, 4, g.Pal.Metal);
                    }
                    g.Tube(shaftEnd, shaftEnd + Up * 0.05f, 0.006f, 0.006f, 5, g.Pal.Metal);
                    break;
                default: // bolt with a line ring
                    g.Spike(shaftEnd, shaftEnd + Up * 0.06f, hw * 0.45f, 6, g.Pal.Metal);
                    g.Ring(new float3(0f, len * 0.4f, barrelZ), Up, 0.012f, 0.0025f, 6, g.Pal.Edge);
                    break;
            }
            EraFlourish(g, new float3(0f, len * 0.2f, 0f), w * 1.4f, 0.05f);
        }
    }
}
