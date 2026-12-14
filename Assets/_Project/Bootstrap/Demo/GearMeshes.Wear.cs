using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;


namespace Cosmimera.Bootstrap.Demo
{
    // Shields, garments and ornaments. Slot indices follow gear-looks.md#部件槽 in table order.
    // PA-21: Clash Royale (Supercell) sculptural miniature upgrade — convex shield crowns & chunky rims,
    // +12–18% heroic armor plate thickness with 1-step bevels, warm gold/silver-white ridge highlights,
    // and cool steel-indigo inner-edge AO (+0 shader passes, +0 VRAM, Pcg32-deterministic).
    public static partial class GearMeshes
    {
        // Supercell clay-sculpt ridge highlight: warm gold lift on warm hues, silver-white lift on steel/cool hues.
        private static Color WarmRidgeHighlight(Color c, float amount = 0.22f)
        {
            Color target = c.r > c.b + 0.08f ? WarmGoldRidge : SilverWhiteRidge;
            Color o = Color.Lerp(c, target, math.saturate(amount));
            o.a = 1f;
            return o;
        }


        // Cool steel-indigo inner-edge AO for crisp overlapping armor-plate & rim-lip depth.
        private static Color CoolSteelAo(Color c, float strength = 0.28f)
        {
            float s = math.saturate(strength);
            Color baseDark = Mul(c, 1f - s * 0.45f);
            Color o = Color.Lerp(baseDark, CoolSteelIndigoAo, s * 0.42f);
            o.a = 1f;
            return o;
        }


        // Oriented 1-step chamfered armor plate built on Kit.BevelSlab with built-in base-to-crown shading.
        private static void BevelPlate(Kit g, float3 centre, float3 half, Color c, float yaw = 0f, float roll = 0f, float bevel = 0.24f)
        {
            quaternion q = math.mul(quaternion.RotateY(yaw), quaternion.RotateZ(roll));
            float3 up = math.mul(q, Up);
            float3 fwd = math.mul(q, Front);
            g.BevelSlab(centre - up * half.y, centre + up * half.y, half.x, half.z, fwd, c, bevel);
        }


        // ---------------------------------------------------------------- Shield: 盾體, 盾心, 盾緣, 紋章


        private static void BuildShield(Kit g) => BuildShield(g, ShieldForm.Plain);


        // The special shields (GearMeshes.ShieldsAdded.cs) share the body so the four slots keep one meaning across them.
        private static void BuildShield(Kit g, ShieldForm form)
        {
            GearLookSpec s = g.Spec;
            float h = g.Len * 0.5f;
            float w = form == ShieldForm.Pavise ? h * (0.5f + 0.1f * s.Width) : h * (0.75f + 0.25f * s.Width);
            // PA-21: +18% heroic convex crown bulge for unmistakable top-down 6–12m shield read.
            float bulge = (0.02f + s.Curvature * 0.06f) * 1.18f;
            int shape = g.V6(0);
            const int n = 20;
            var rim = new float3[n];
            for (int i = 0; i < n; i++)
            {
                float a = i * 2f * math.PI / n;
                float x = math.sin(a) * w, y = math.cos(a) * h;
                if (form == ShieldForm.Pavise)
                {
                    PaviseOutline(shape, a, w, h, ref x, ref y);
                    rim[i] = new float3(x, y, 0f);
                    continue;
                }


                switch (shape)
                {
                    case 1: if (y < 0f) x *= 1f + y / h * 0.85f; break;                                     // kite
                    case 2: y = y > 0f ? h * 0.75f : y; if (y < 0f) x *= 1f + y / h * 0.4f; break;          // heater
                    case 3: x = math.sign(x) * w * 0.85f; y = math.clamp(y * 1.3f, -h * 1.15f, h * 1.15f); break; // tower
                    case 4: x *= 0.72f; y *= 1.12f; break;                                                   // tall oval
                    case 5: float scallop = 1f + 0.07f * math.cos(a * 8f); x *= scallop; y = math.cos(a) * w * scallop; break; // lotus round
                }
                rim[i] = new float3(x, y, 0f);
            }


            // PA-21: 2-tier sculpted convex shield crown (apex -> bevel shoulder at 68% -> thickened rim edge)
            // with warm ridge apex highlight and cool steel-indigo inner-rim AO. Damage dents stay Pcg32-identical.
            const float shoulderRatio = 0.68f;
            float shoulderZ = bulge * 0.74f + 0.010f;
            const float rimFrontZ = 0.010f;
            const float rimBackZ = -0.015f;
            Color frontCrown = WarmRidgeHighlight(g.Pal.Main, 0.22f);
            Color frontShoulder = Color.Lerp(g.Pal.Main, frontCrown, 0.35f);
            Color frontRim = CoolSteelAo(g.Pal.Main, 0.30f);
            Color backCentre = CoolSteelAo(g.Pal.Second, 0.24f);
            Color backRim = CoolSteelAo(g.Pal.Second, 0.40f);
            int cf = g.Part.Add(new float3(0f, 0f, bulge), frontCrown, float2.zero);
            int cb = g.Part.Add(new float3(0f, 0f, rimBackZ), backCentre, float2.zero);
            int first = g.Part.P.Count;
            for (int i = 0; i < n; i++)
            {
                float dent = g.Nick(0.12f);
                rim[i] *= 1f - dent;
                g.Part.Add(rim[i] * shoulderRatio + new float3(0f, 0f, shoulderZ), frontShoulder, float2.zero);
                g.Part.Add(rim[i] + new float3(0f, 0f, rimFrontZ), frontRim, float2.zero);
                g.Part.Add(rim[i] + new float3(0f, 0f, rimBackZ), backRim, float2.zero);
            }
            var inside = new float3(0f, 0f, -0.003f);
            for (int i = 0; i < n; i++)
            {
                int a = first + i * 3, b = first + ((i + 1) % n) * 3;
                g.Part.Tri(cf, a, b, inside);
                g.Part.Tri(a, a + 1, b, inside);
                g.Part.Tri(b, a + 1, b + 1, inside);
                g.Part.Tri(cb, a + 2, b + 2, inside);
                g.Part.Tri(a + 1, b + 1, a + 2, inside);
                g.Part.Tri(b + 1, b + 2, a + 2, inside);
            }


            float2 extent = float2.zero;
            foreach (float3 p in rim) extent = math.max(extent, math.abs(p.xy));
            float extentY = extent.y;
            float FaceZ(float r) => r <= shoulderRatio
                ? math.lerp(bulge, shoulderZ, r / shoulderRatio) + 0.004f
                : math.lerp(shoulderZ, rimFrontZ, (r - shoulderRatio) / (1f - shoulderRatio)) + 0.004f;


            // Plank seams on wooden shields (the eras that build in timber).
            if (g.Era == ArchEra.Primal || g.Era == ArchEra.Agrarian || g.Era == ArchEra.Wasteland)
                for (int k = -2; k <= 2; k++)
                {
                    float x = k * w * 0.32f;
                    float r = math.abs(x) / w;
                    // Clip each seam to the rim at its x so it never pokes past a tapering or scalloped outline.
                    float top = float.MaxValue, bottom = float.MaxValue;
                    for (int i = 0; i < n; i++)
                    {
                        float3 p0 = rim[i], p1 = rim[(i + 1) % n];
                        if ((p0.x - x) * (p1.x - x) > 0f || math.abs(p1.x - p0.x) < 1e-5f) continue;
                        float y = math.lerp(p0.y, p1.y, (x - p0.x) / (p1.x - p0.x));
                        if (y >= 0f) top = math.min(top, y);
                        else bottom = math.min(bottom, -y);
                    }
                    if (top == float.MaxValue || bottom == float.MaxValue) continue;
                    g.Bar(new float3(x, -bottom * 0.9f, FaceZ(r)), new float3(x, top * 0.9f, FaceZ(r)), 0.003f, 0.002f, Front, CoolSteelAo(g.Pal.Main, 0.44f));
                }


            ShieldEmblem(g, g.V6(3), extent.x, extentY, FaceZ, rim);
            ShieldRim(g, g.V6(2), rim);
            if (form == ShieldForm.Mirror) MirrorFace(g, g.V6(1), w, extentY, bulge);
            else ShieldBoss(g, g.V6(1), bulge);
            if (form == ShieldForm.Spiked) FaceSpikes(g, w, extentY, FaceZ(0.55f));
            if (form == ShieldForm.Pavise)
            {
                // PA-21: Beveled top crown ridge bar for crisp top-down heraldic pavise silhouette.
                g.BevelSlab(new float3(-w * 0.72f, extentY * 0.88f, FaceZ(0.86f) + 0.004f),
                    new float3(w * 0.72f, extentY * 0.88f, FaceZ(0.86f) + 0.004f),
                    0.014f, 0.009f, Front, WarmRidgeHighlight(g.Pal.Edge, 0.24f), 0.24f);
                PaviseStand(g, w, extentY);
            }
            Cracks(g, new Plate(new float3(0f, 0f, FaceZ(0.3f)), Up, new float3(1f, 0f, 0f), Front, extentY * 0.7f, w * 0.7f));


            // Arm strap and handle on the back so the mesh reads as held.
            BevelPlate(g, new float3(0f, 0f, -0.044f), new float3(0.017f, h * 0.35f, 0.014f), CoolSteelAo(g.Pal.Wrap, 0.22f), bevel: 0.22f);
            BevelPlate(g, new float3(0f, h * 0.2f, -0.034f), new float3(w * 0.4f, 0.014f, 0.010f), g.Pal.Wrap, bevel: 0.22f);
        }


        private static void ShieldEmblem(Kit g, int variant, float w, float hy, System.Func<float, float> faceZ, float3[] rim)
        {
            float z = faceZ(0.4f);
            var face = new Plate(new float3(0f, 0f, z), Up, new float3(1f, 0f, 0f), Front, hy * 0.62f, w * 0.62f);
            // PA-26 rev 3: Conformal multi-segment stripes hugging the bowed shield surface flush.
            Color a = WarmRidgeHighlight(g.Pal.Accent, 0.16f);
            Color sec = CoolSteelAo(g.Pal.Second, 0.16f);
            float bw = math.max(0.010f, w * 0.070f);
            const float bd = 0.0032f;
            // Radial intersection keeps stripes inside the actual dented outline, including tapered kite shields.
            float RadiusFraction(float2 point)
            {
                for (int i = 0; i < rim.Length; i++)
                {
                    float2 a = rim[i].xy, b = rim[(i + 1) % rim.Length].xy;
                    float det = a.x * b.y - a.y * b.x;
                    if (math.abs(det) < 1e-7f) continue;
                    float u = (point.x * b.y - point.y * b.x) / det;
                    float v = (a.x * point.y - a.y * point.x) / det;
                    if (u >= -1e-5f && v >= -1e-5f) return u + v;
                }
                return 1f;
            }
            float SurfZ(float px, float py) => faceZ(RadiusFraction(new float2(px, py)));
            void ConformalBar(float x0, float y0, float x1, float y1, float width, Color col)
            {
                const int segs = 8;
                float start = math.max(1f, RadiusFraction(new float2(x0, y0)) / 0.8f);
                float end = math.max(1f, RadiusFraction(new float2(x1, y1)) / 0.8f);
                x0 /= start;
                y0 /= start;
                x1 /= end;
                y1 /= end;
                float3 prev = new float3(x0, y0, SurfZ(x0, y0));
                for (int i = 1; i <= segs; i++)
                {
                    float t = (float)i / segs;
                    float x = math.lerp(x0, x1, t), y = math.lerp(y0, y1, t);
                    float3 cur = new float3(x, y, SurfZ(x, y));
                    g.Bar(prev, cur, width, bd, Front, col);
                    prev = cur;
                }
            }
            switch (variant)
            {
                case 0: // conformal curved cross
                    ConformalBar(0f, -hy * 0.82f, 0f, hy * 0.82f, bw, a);
                    ConformalBar(-w * 0.82f, hy * 0.15f, w * 0.82f, hy * 0.15f, bw, a);
                    break;
                case 1: Engrave(g, face, g.Spec.Motif.Region, 0, a); break;
                case 2: Engrave(g, face, g.Spec.Motif.Region, 1, a); break;
                case 3: // conformal curved chevron
                    ConformalBar(-w * 0.78f, -hy * 0.45f, 0f, hy * 0.25f, bw, a);
                    ConformalBar(w * 0.78f, -hy * 0.45f, 0f, hy * 0.25f, bw, a);
                    ConformalBar(-w * 0.78f, -hy * 0.15f, 0f, hy * 0.55f, bw * 0.55f, sec);
                    ConformalBar(w * 0.78f, -hy * 0.15f, 0f, hy * 0.55f, bw * 0.55f, sec);
                    break;
                case 4: // bordure and roundel
                    g.Ring(new float3(0f, 0f, SurfZ(0f, 0f)), Front, math.min(w, hy) * 0.7f, bw * 0.68f, 14, a);
                    g.Ring(new float3(0f, 0f, SurfZ(0f, 0f)), Front, math.min(w, hy) * 0.45f, bw * 0.42f, 12, sec);
                    break;
                default: // conformal saltire with a small motif plate between the arms
                    ConformalBar(-w * 0.72f, -hy * 0.72f, w * 0.72f, hy * 0.72f, bw, a);
                    ConformalBar(w * 0.72f, -hy * 0.72f, -w * 0.72f, hy * 0.72f, bw, a);
                    Engrave(g, new Plate(new float3(0f, hy * 0.55f, SurfZ(0f, hy * 0.55f)), new float3(1f, 0f, 0f), Up, Front, w * 0.3f, hy * 0.16f),
                        g.Spec.Motif.Region, 1, WarmRidgeHighlight(g.Pal.Edge, 0.22f));
                    break;
            }
        }


        private static void ShieldRim(Kit g, int variant, float3[] rim)
        {
            int n = rim.Length;
            var lift = new float3(0f, 0f, 0.016f);
            Color rimHi = WarmRidgeHighlight(g.Pal.Metal, 0.18f);
            Color edgeHi = WarmRidgeHighlight(g.Pal.Edge, 0.24f);
            Color rimAo = CoolSteelAo(g.Pal.Metal, 0.22f);
            // A continuous lip follows the dents without gaps between the individual rim ornaments.
            int first = g.Part.P.Count;
            for (int i = 0; i < n; i++)
            {
                g.Part.Add(rim[i] * 0.86f + Front * 0.01f, rimAo, float2.zero);
                g.Part.Add(rim[i] * 0.91f + Front * 0.036f, variant == 5 ? g.Pal.Wrap : edgeHi, float2.zero);
                g.Part.Add(rim[i] + Front * 0.01f, variant == 5 ? g.Pal.Second : rimAo, float2.zero);
            }
            for (int i = 0; i < n; i++)
            {
                int a = first + 3 * i, b = first + 3 * ((i + 1) % n);
                g.Part.Tri(a, b, a + 1, -Front);
                g.Part.Tri(b, b + 1, a + 1, -Front);
                g.Part.Tri(a + 1, b + 1, a + 2, -Front);
                g.Part.Tri(b + 1, b + 2, a + 2, -Front);
            }
            switch (variant)
            {
                case 1: // chunky beveled metal band (+18% heroic binding)
                    for (int i = 0; i < n; i++)
                        g.BevelSlab(rim[i] + lift, rim[(i + 1) % n] + lift, 0.0145f, 0.015f, Front, rimHi, 0.24f);
                    break;
                case 2: // studded with dark-steel AO backing rim
                    for (int i = 0; i < n; i++)
                        g.Tube(rim[i] + lift * 0.7f, rim[(i + 1) % n] + lift * 0.7f, 0.0095f, 0.0095f, 4, rimAo);
                    for (int i = 0; i < n; i += 2)
                        g.Ball(rim[i] * 0.93f + lift * 1.15f, 0.0135f, edgeHi);
                    break;
                case 3: // double band: chunky cool-AO outer + bright beveled inner accent
                    for (int i = 0; i < n; i++)
                    {
                        g.BevelSlab(rim[i] + lift, rim[(i + 1) % n] + lift, 0.012f, 0.013f, Front, rimAo, 0.22f);
                        g.Tube(rim[i] * 0.88f + lift * 1.55f, rim[(i + 1) % n] * 0.88f + lift * 1.55f, 0.0068f, 0.0068f, 4, WarmRidgeHighlight(g.Pal.Accent, 0.18f));
                    }
                    break;
                case 4: // spiked rim with chunky band
                    for (int i = 0; i < n; i++)
                        g.BevelSlab(rim[i] + lift, rim[(i + 1) % n] + lift, 0.011f, 0.012f, Front, rimHi, 0.22f);
                    for (int i = 0; i < n; i += 4)
                        g.Spike(rim[i] + lift, rim[i] * 1.15f + lift, 0.0145f, 4, edgeHi);
                    break;
                case 5: // thick rawhide wrap with AO lashing
                    for (int i = 0; i < n; i++)
                        g.Tube(rim[i] + lift * 0.55f, rim[(i + 1) % n] + lift * 0.55f, 0.019f, 0.019f, 5, g.Pal.Wrap);
                    for (int i = 0; i < n; i += 3)
                        g.Bar(rim[i] * 0.93f + lift, rim[i] * 1.05f + lift, 0.005f, 0.014f, rim[i], CoolSteelAo(g.Pal.Wrap, 0.28f));
                    break;
            }
        }


        private static void ShieldBoss(Kit g, int variant, float bulge)
        {
            float boss = (0.05f + 0.02f * (g.Spec.Width - 1f) * 2f) * 1.5f;
            var c = new float3(0f, 0f, bulge);
            Color metalHi = WarmRidgeHighlight(g.Pal.Metal, 0.20f);
            Color metalAo = CoolSteelAo(g.Pal.Metal, 0.30f);
            Color edgeHi = WarmRidgeHighlight(g.Pal.Edge, 0.26f);
            g.Tube(c - Front * 0.002f, c + Front * 0.008f, boss * 1.08f, boss * 0.96f, g.Sides, metalAo);
            switch (variant)
            {
                case 0:
                    g.Ellipsoid(c + Front * 0.015f, new float3(boss, boss, boss * 0.68f), metalHi);
                    break;
                case 1:
                    g.Spike(c + Front * 0.004f, c + Front * (bulge + 0.092f), boss * 0.84f, g.Sides, edgeHi);
                    break;
                case 2: // flat beveled plate with bright rivets
                    g.Tube(c + Front * 0.004f, c + Front * 0.024f, boss, boss * 0.90f, g.Sides, metalHi);
                    for (int k = 0; k < 6; k++)
                        g.Ball(c + Front * 0.026f + new float3(math.cos(k * math.PI / 3f), math.sin(k * math.PI / 3f), 0f) * boss * 0.75f, boss * 0.12f, edgeHi);
                    break;
                case 3: // chunky open umbo ring
                    g.Ring(c + Front * 0.015f, Front, boss * 0.92f, boss * 0.17f, 10, metalHi);
                    break;
                case 4: // set stone with high-contrast bezel
                    g.Tube(c + Front * 0.004f, c + Front * 0.022f, boss * 0.84f, boss * 0.72f, g.Sides, metalAo);
                    g.Gem(c + Front * 0.022f, Front, boss * 0.50f, boss * 0.48f, WarmRidgeHighlight(g.Pal.Accent, 0.20f));
                    break;
                default: // beast boss: sculpted snout with horns
                    g.Ellipsoid(c + Front * 0.018f, new float3(boss * 0.94f, boss * 1.14f, boss * 0.68f), metalHi);
                    for (int side = -1; side <= 1; side += 2)
                        g.Spike(c + new float3(side * boss * 0.6f, boss * 0.6f, 0.022f), c + new float3(side * boss * 1.55f, boss * 1.65f, 0.056f), boss * 0.25f, 5, edgeHi);
                    g.Ball(c + new float3(0f, -boss * 0.5f, boss * 0.66f), boss * 0.23f, WarmRidgeHighlight(g.Pal.Accent, 0.20f));
                    break;
            }
        }


        // ---------------------------------------------------------------- Garments: 剪裁底型, 領, 袖／褲管, 下襬, 鑲邊, 護片


        private static void BuildUpper(Kit g)
        {
            GearLookSpec s = g.Spec;
            float h = g.Len;
            float sw = 0.2f * s.Width, waist = sw * (0.8f + s.Curvature * 0.2f);
            int cut = g.V6(0);
            (float hemY, float flare) = cut switch
            {
                0 => (-0.05f * h, 1.05f), // tunic
                1 => (-0.45f * h, 1.35f), // long coat
                2 => (0f, 1.02f),         // vest
                3 => (-0.6f * h, 1.5f),   // robe
                4 => (0.12f * h, 0.98f),  // cropped jacket
                _ => (-0.08f * h, 1.08f), // tunic under a cape
            };
            g.Loft(new[]
            {
                Sec(new float3(0f, hemY, 0f), new float3(waist * flare, 0f, 0f), new float3(0f, 0f, waist * 0.72f * math.min(flare, 1.2f))),
                Sec(new float3(0f, h * 0.45f, 0f), new float3(waist, 0f, 0f), new float3(0f, 0f, waist * 0.62f)),
                Sec(new float3(0f, h * 0.78f, 0f), new float3(sw * 0.98f, 0f, 0f), new float3(0f, 0f, sw * 0.6f)),
                Sec(new float3(0f, h * 0.92f, 0f), new float3(sw, 0f, 0f), new float3(0f, 0f, sw * 0.52f)),
                Sec(new float3(0f, h, 0f), new float3(sw * 0.45f, 0f, 0f), new float3(0f, 0f, sw * 0.4f)),
            }, g.Pal.Main, notch: false, square: true);
            // Follow the torso section so the sash stays flush on both short jackets and flared robes.
            g.Loft(new[]
            {
                Sec(Up * (h * 0.39f), new float3(waist * 1.10f, 0f, 0f), Front * (waist * 0.70f)),
                Sec(Up * (h * 0.49f), new float3(waist * 1.08f, 0f, 0f), Front * (waist * 0.69f)),
            }, g.Pal.Second, notch: false, square: true);
            float3 clasp = Up * (h * 0.44f) + Front * (waist * 0.69f);
            g.BevelSlab(clasp - Up * (h * 0.06f), clasp + Up * (h * 0.06f), waist * 0.27f, 0.012f, Front, g.Trim);
            g.Gem(clasp + Front * 0.012f, Front, math.min(waist * 0.19f, h * 0.05f), 0.014f, g.Pal.Accent);
            if (cut == 5) // cape panel falling behind from the shoulders
                g.Loft(new[]
                {
                    Sec(new float3(0f, h * 0.95f, -sw * 0.45f), new float3(sw * 1.05f, 0f, 0f), new float3(0f, 0f, 0.008f)),
                    Sec(new float3(0f, h * 0.3f, -sw * 0.75f), new float3(sw * 1.25f, 0f, 0f), new float3(0f, 0f, 0.008f)),
                    Sec(new float3(0f, -0.3f * h, -sw * 0.85f), new float3(sw * 1.35f * (0.9f + s.Curvature * 0.3f), 0f, 0f), new float3(0f, 0f, 0.008f)),
                }, g.Pal.Second, notch: false, square: true);
            if (cut != 2) Sleeves(g, g.V6(2), sw, h, cut == 3);
            Collar(g, g.V6(1), sw, h);
            Hem(g, g.V6(3), hemY, waist * flare, waist * 0.72f * math.min(flare, 1.2f));
            GarmentTrim(g, g.V6(4), hemY, h, waist, sw, upper: true);
            UpperPlates(g, g.V6(5), sw, waist, h);
            Patches(g, hemY, h * 0.9f, waist, waist * 0.65f);
        }


        private static void Sleeves(Kit g, int variant, float sw, float h, bool robe)
        {
            float bell = robe ? 1.4f : 1f;
            for (int side = -1; side <= 1; side += 2)
            {
                var sh = new float3(side * sw * 0.95f, h * 0.88f, 0f);
                var cuff = new float3(side * (sw + 0.07f), h * 0.3f, 0f);
                var elbow = math.lerp(sh, cuff, 0.5f);
                float r0 = 0.06f, r1 = 0.05f * (1f + g.Spec.Curvature * 0.5f) * bell;
                switch (variant)
                {
                    case 0: g.Tube(sh, cuff, r0, r1, 6, g.Pal.Main); break;
                    case 1: // short
                        g.Tube(sh, elbow, r0, r0 * 1.05f, 6, g.Pal.Main);
                        break;
                    case 2: // bell
                        g.Tube(sh, elbow, r0, r0 * 1.15f, 6, g.Pal.Main);
                        g.Tube(elbow, cuff - Up * 0.04f, r0 * 1.15f, r1 * 1.9f, 6, g.Pal.Main);
                        g.Tube(cuff - Up * 0.04f, cuff - Up * 0.055f, r1 * 1.92f, r1 * 1.92f, 6, g.Pal.Accent);
                        break;
                    case 3: // puffed shoulder
                        g.Ellipsoid(sh + new float3(side * 0.02f, -0.02f, 0f), new float3(0.085f, 0.08f, 0.08f), g.Pal.Main);
                        g.Tube(sh, cuff, r0 * 0.8f, r1 * 0.75f, 6, g.Pal.Second);
                        break;
                    case 4: // rolled cuffs
                        g.Tube(sh, math.lerp(sh, cuff, 0.7f), r0, r1, 6, g.Pal.Main);
                        g.Tube(math.lerp(sh, cuff, 0.62f), math.lerp(sh, cuff, 0.74f), r1 * 1.3f, r1 * 1.3f, 6, g.Pal.Second);
                        break;
                    default: // PA-21: heroic thickened armored bracer (+14% radius, AO cuff collar + warm beveled ridge)
                        g.Tube(sh, elbow, r0, r0, 6, g.Pal.Main);
                        var bracerTop = math.lerp(sh, cuff, 0.58f);
                        g.Tube(bracerTop, cuff, r1 * 1.19f, r1 * 1.28f, 6, g.Pal.Metal);
                        g.Ring(bracerTop, Up, r1 * 1.22f, 0.006f, 6, CoolSteelAo(g.Pal.Metal, 0.30f));
                        g.BevelSlab(math.lerp(sh, cuff, 0.60f) + Front * r1 * 1.24f, cuff + Front * r1 * 1.30f,
                            r1 * 0.32f, 0.005f, Front, WarmRidgeHighlight(g.Pal.Edge, 0.24f), 0.24f);
                        break;
                }
            }
        }


        private static void Collar(Kit g, int variant, float sw, float h)
        {
            Color c = g.Pal.Second;
            switch (variant)
            {
                case 0: g.Tube(new float3(0f, h * 0.97f, 0f), new float3(0f, h * 1.03f, 0f), sw * 0.5f, sw * 0.42f, 8, c); break;
                case 1: // high stand collar
                    g.Tube(new float3(0f, h * 0.96f, 0f), new float3(0f, h * 1.12f, 0f), sw * 0.46f, sw * 0.5f, 8, c);
                    g.Ring(new float3(0f, h * 1.12f, 0f), Up, sw * 0.5f, 0.005f, 8, g.Pal.Accent);
                    break;
                case 2: // hood bunched behind the neck
                    g.Ellipsoid(new float3(0f, h * 0.98f, -sw * 0.45f), new float3(sw * 0.6f, sw * 0.35f, sw * 0.32f), c);
                    break;
                case 3: // shawl lapels
                    for (int side = -1; side <= 1; side += 2)
                        g.Bar(new float3(side * sw * 0.42f, h * 0.99f, sw * 0.35f), new float3(side * sw * 0.05f, h * 0.6f, sw * 0.58f), sw * 0.14f, 0.006f,
                            new float3(side * 0.3f, 0.2f, 1f), c);
                    break;
                case 4: // V neck edged in the accent colour
                    for (int side = -1; side <= 1; side += 2)
                        g.Bar(new float3(side * sw * 0.38f, h * 1.0f, sw * 0.32f), new float3(0f, h * 0.72f, sw * 0.56f), 0.01f, 0.004f, Front, g.Pal.Accent);
                    break;
                default: // fur ruff
                    g.Ring(new float3(0f, h * 0.97f, 0f), Up, sw * 0.62f, sw * 0.16f, 10, Color.Lerp(g.Pal.Wrap, Color.white, 0.25f));
                    break;
            }
        }


        // `rx`, `rz`: half extents of the hem's rounded-square section.
        private static void Hem(Kit g, int variant, float y, float rx, float rz)
        {
            float r = math.max(rx, rz);
            switch (variant)
            {
                case 0:
                    g.Tube(new float3(0f, y, 0f), new float3(0f, y + 0.02f, 0f), rx * 1.04f, rx * 1.04f, 10, g.Pal.Second);
                    break;
                case 1: // swallow tails behind
                    for (int side = -1; side <= 1; side += 2)
                        g.Spike(new float3(side * rx * 0.35f, y + 0.04f, -rz * 0.9f), new float3(side * rx * 0.5f, y - r * 0.9f, -rz * 1.1f), rx * 0.3f, 4, g.Pal.Main);
                    break;
                case 2: // side slits
                    for (int side = -1; side <= 1; side += 2)
                        g.Bar(new float3(side * rx * 1.02f, y, 0f), new float3(side * rx * 1.0f, y + r * 0.6f, 0f), 0.012f, 0.004f, new float3(side, 0f, 0f), Soot);
                    break;
                case 3: // dagged edge
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k * math.PI / 4f;
                        var at = new float3(math.sin(a) * rx * 0.98f, y + 0.01f, math.cos(a) * rz * 0.98f);
                        g.Spike(at, at - Up * (0.05f + 0.03f * (k % 2)), 0.028f, 3, g.Pal.Main);
                    }
                    break;
                case 4: // layered underskirt
                    g.Tube(new float3(0f, y - 0.05f, 0f), new float3(0f, y + 0.02f, 0f), rx * 1.08f, rx * 1.0f, 10, g.Pal.Second);
                    g.Tube(new float3(0f, y - 0.055f, 0f), new float3(0f, y - 0.04f, 0f), rx * 1.1f, rx * 1.1f, 10, g.Pal.Accent);
                    break;
                default: // asymmetric wrap panel
                    g.Box(new float3(rx * 0.45f, y + r * 0.35f, rz * 1.02f), new float3(rx * 0.55f, r * 0.4f, 0.004f), g.Pal.Second, 0f, 0.35f);
                    break;
            }
        }


        private static void GarmentTrim(Kit g, int variant, float hemY, float topY, float waist, float sw, bool upper)
        {
            switch (variant)
            {
                case 0: // bands
                {
                    int bands = (int)math.round(g.Spec.MotifDensity * 3f);
                    for (int k = 0; k < bands; k++)
                    {
                        float y = hemY + 0.03f + k * 0.035f;
                        g.Tube(new float3(0f, y, 0f), new float3(0f, y + 0.018f, 0f), waist * 1.1f, waist * 1.1f, 8, g.Pal.Accent);
                    }
                    break;
                }
                case 1: // motif row across the front of the hem
                    Engrave(g, new Plate(new float3(0f, hemY + 0.07f, waist * 0.8f), new float3(1f, 0f, 0f), Up, Front, waist * 0.8f, 0.045f),
                        g.Spec.Motif.Region, 0, g.Pal.Accent);
                    break;
                case 2: // motif panel on the chest or thigh
                {
                    float y = upper ? topY * 0.68f : topY * 0.6f;
                    float z = upper ? sw * 0.62f : waist * 0.5f;
                    float x = upper ? sw * 0.38f : waist * 0.48f;
                    Engrave(g, new Plate(new float3(x, y, z), Up, new float3(1f, 0f, 0f), Front, 0.06f, 0.05f), g.Spec.Motif.Region, 1, g.Pal.Accent);
                    break;
                }
                case 3: // placket and buttons
                {
                    float z = waist * 0.72f;
                    g.Bar(new float3(0f, hemY + 0.02f, z), new float3(0f, topY * 0.95f, upper ? waist * 0.7f : z), 0.012f, 0.003f, Front, g.Pal.Second);
                    int buttons = 3 + (int)math.round(g.Spec.MotifDensity * 3f);
                    for (int k = 0; k < buttons; k++)
                    {
                        float y = math.lerp(hemY + 0.06f, topY * 0.9f, (k + 0.5f) / buttons);
                        g.Ball(new float3(0.0f, y, z + 0.006f), 0.008f, g.Era == ArchEra.Primal ? g.Pal.Wrap : g.Pal.Edge);
                    }
                    break;
                }
                case 4: // diagonal sash
                    g.Bar(new float3(-waist * 1.0f, upper ? topY * 0.9f : topY * 0.9f, waist * 0.5f), new float3(waist * 1.0f, upper ? topY * 0.25f : topY * 0.65f, waist * 0.6f),
                        0.03f, 0.006f, Front, g.Pal.Accent);
                    break;
                default: // side piping
                    for (int side = -1; side <= 1; side += 2)
                        g.Bar(new float3(side * waist * 1.02f, hemY + 0.02f, 0f), new float3(side * (upper ? sw * 1.0f : waist * 0.95f), topY * 0.85f, 0f),
                            0.007f, 0.004f, new float3(side, 0f, 0f), g.Pal.Accent);
                    break;
            }
        }


        private static void UpperPlates(Kit g, int variant, float sw, float waist, float h)
        {
            // PA-21: Clash Royale heroic upper armor (+15–18% plate thickness, 1-step bevels, warm ridge + cool steel-indigo AO).
            Color metalHi = WarmRidgeHighlight(g.Pal.Metal, 0.16f);
            Color metalAo = CoolSteelAo(g.Pal.Metal, 0.30f);
            Color edgeHi = WarmRidgeHighlight(g.Pal.Edge, 0.25f);
            switch (variant)
            {
                case 1: // heroic pauldrons (chunky +16% dome, AO lower lame, thick warm-lit rim & crest)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var at = new float3(side * sw * 1.02f, h * 0.90f, 0f);
                        g.Ellipsoid(at, new float3(0.105f, 0.064f, 0.094f), metalHi);
                        g.Ellipsoid(at + new float3(side * 0.022f, -0.048f, 0f), new float3(0.088f, 0.042f, 0.082f), metalAo);
                        g.Ring(at + new float3(0f, 0.016f, 0f), new float3(side * 0.6f, 1f, 0f), 0.086f, 0.0065f, 8, edgeHi);
                        g.BevelSlab(at + new float3(-side * 0.035f, 0.048f, -0.055f), at + new float3(side * 0.035f, 0.048f, 0.055f),
                            0.010f, 0.008f, Up, edgeHi, 0.26f);
                    }
                    break;
                case 2: // heroic breastplate (+16% depth, AO waist lip + crisp central keel ridge)
                    g.Loft(new[]
                    {
                        Sec(new float3(0f, h * 0.42f, waist * 0.65f), new float3(waist * 0.88f, 0f, 0f), new float3(0f, 0f, 0.012f)),
                        Sec(new float3(0f, h * 0.70f, sw * 0.69f), new float3(sw * 0.88f, 0f, 0f), new float3(0f, 0f, 0.017f)),
                        Sec(new float3(0f, h * 0.88f, sw * 0.57f), new float3(sw * 0.73f, 0f, 0f), new float3(0f, 0f, 0.012f)),
                    }, metalHi, notch: false, square: true);
                    BevelPlate(g, new float3(0f, h * 0.42f, waist * 0.66f), new float3(waist * 0.84f, 0.016f, 0.014f), metalAo, bevel: 0.24f);
                    g.BevelSlab(new float3(0f, h * 0.44f, waist * 0.70f), new float3(0f, h * 0.87f, sw * 0.62f), 0.009f, 0.0065f, Front, edgeHi, 0.26f);
                    break;
                case 3: // heroic beveled scale lames (+16% scale thickness, alternating warm ridge & cool AO rows)
                    for (int row = 0; row < 4; row++)
                        for (int col = -2; col <= 2; col++)
                        {
                            float y = h * (0.5f + row * 0.09f);
                            float x = (col + (row % 2) * 0.5f) * sw * 0.3f;
                            Color scaleCol = row % 2 == 0 ? metalHi : metalAo;
                            BevelPlate(g, new float3(x, y, sw * 0.63f + 0.005f), new float3(sw * 0.158f, h * 0.056f, 0.0062f), scaleCol, bevel: 0.26f);
                        }
                    break;
                case 4: // belt with beveled buckle & chunky pouches
                    g.Tube(new float3(0f, h * 0.06f, 0f), new float3(0f, h * 0.125f, 0f), waist * 1.09f, waist * 1.09f, 10, g.Pal.Wrap);
                    BevelPlate(g, new float3(0f, h * 0.092f, waist * 0.80f), new float3(0.026f, 0.024f, 0.0085f), edgeHi, bevel: 0.24f);
                    for (int side = -1; side <= 1; side += 2)
                        BevelPlate(g, new float3(side * waist * 0.76f, h * 0.03f, waist * 0.46f), new float3(0.046f, 0.050f, 0.029f),
                            CoolSteelAo(g.Pal.Wrap, 0.18f), side * 0.6f, bevel: 0.22f);
                    break;
                case 5: // cross straps with beveled buckle
                    g.Bar(new float3(-sw * 0.9f, h * 0.95f, sw * 0.51f), new float3(waist * 0.9f, h * 0.15f, waist * 0.69f), 0.021f, 0.0052f, Front, g.Pal.Wrap);
                    g.Bar(new float3(sw * 0.9f, h * 0.95f, -sw * 0.51f), new float3(-waist * 0.9f, h * 0.15f, -waist * 0.69f), 0.021f, 0.0052f, -Front, g.Pal.Wrap);
                    BevelPlate(g, new float3(0f, h * 0.55f, waist * 0.74f), new float3(0.024f, 0.024f, 0.0085f), edgeHi, bevel: 0.24f);
                    break;
            }
        }


        private static void BuildLower(Kit g)
        {
            GearLookSpec s = g.Spec;
            float h = g.Len;
            float hip = 0.17f * s.Width;
            float beltY = h - 0.08f;
            int cut = g.V6(0);
            float hemY = 0f, hemR = hip;
            switch (cut)
            {
                case 1: // skirt
                case 4: // pleated kilt
                {
                    float flare = 1.2f + s.Curvature * 0.5f;
                    float bottom = cut == 4 ? h * 0.42f : h * 0.15f;
                    g.Loft(new[]
                    {
                        Sec(new float3(0f, bottom, 0f), new float3(hip * flare, 0f, 0f), new float3(0f, 0f, hip * flare * 0.8f)),
                        Sec(new float3(0f, beltY, 0f), new float3(hip, 0f, 0f), new float3(0f, 0f, hip * 0.7f)),
                    }, g.Pal.Main, notch: false, square: true);
                    if (cut == 4)
                    {
                        for (int k = 0; k < 10; k++) // box pleats
                        {
                            float a = k * math.PI / 5f;
                            var lo = new float3(math.sin(a) * hip * flare * 1.01f, bottom + 0.01f, math.cos(a) * hip * flare * 0.81f);
                            var hi = new float3(math.sin(a) * hip * 1.01f, beltY - 0.02f, math.cos(a) * hip * 0.71f);
                            g.Bar(lo, hi, 0.006f, 0.003f, new float3(math.sin(a), 0f, math.cos(a)), Mul(g.Pal.Main, 0.72f));
                        }
                        Legs(g, hip, beltY * 0.5f, 0f, 0.8f, g.Pal.Second, 0f);
                    }
                    hemY = bottom;
                    hemR = hip * flare;
                    break;
                }
                case 2: // hakama: wide flared legs
                    Legs(g, hip, beltY, 0f, 1.5f + s.Curvature * 0.4f, g.Pal.Main, 0.4f);
                    hemR = hip * 1.2f;
                    break;
                case 3: // shorts over leggings
                    Legs(g, hip, beltY, h * 0.5f, 1.05f, g.Pal.Main, 0f);
                    Legs(g, hip * 0.85f, h * 0.55f, 0f, 0.85f, g.Pal.Second, 0f);
                    break;
                case 5: // baggy, gathered at the ankle
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var top = new float3(side * hip * 0.48f, beltY, 0f);
                        var knee = new float3(side * hip * 0.6f, h * 0.35f, 0f);
                        var ankle = new float3(side * hip * 0.52f, 0.04f, 0f);
                        g.Tube(top, knee, hip * 0.58f, hip * 0.62f, 6, g.Pal.Main);
                        g.Tube(knee, ankle, hip * 0.62f, hip * 0.3f, 6, g.Pal.Main);
                        g.Tube(ankle, ankle - Up * 0.04f, hip * 0.32f, hip * 0.32f, 6, g.Pal.Second);
                    }
                    break;
                default: // trousers
                    Legs(g, hip, beltY, 0f, 1f, g.Pal.Main, 0f);
                    break;
            }


            Waistband(g, g.V6(1), hip, beltY, h);
            if (cut != 1 && cut != 4) Legwear(g, g.V6(2), hip, h);
            LowerHem(g, g.V6(3), hemY, hemR, cut == 1 || cut == 4, hip);
            GarmentTrim(g, g.V6(4), hemY, beltY, hip, hip, upper: false);
            LowerPlates(g, g.V6(5), hip, beltY, h);
            Patches(g, hemY, h * 0.8f, hip, hip * 0.7f);
        }


        private static void Legs(Kit g, float hip, float top, float bottom, float flare, Color c, float pleat)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                var a = new float3(side * hip * 0.48f, top, 0f);
                var b = new float3(side * hip * (0.5f + g.Spec.Curvature * 0.2f) * math.max(1f, flare * 0.8f), bottom, 0f);
                g.Tube(a, b, hip * 0.55f, hip * 0.38f * flare, 6, c);
                if (pleat > 0f)
                    for (int k = -1; k <= 1; k++)
                        g.Bar(a + new float3(k * hip * 0.15f, 0f, hip * 0.5f), b + new float3(k * hip * 0.3f * flare, 0f, hip * 0.38f * flare),
                            0.004f, 0.003f, Front, Mul(c, 0.74f));
            }
        }


        private static void Waistband(Kit g, int variant, float hip, float beltY, float h)
        {
            float top = h;
            switch (variant)
            {
                case 0: g.Tube(new float3(0f, beltY, 0f), new float3(0f, top, 0f), hip * 1.02f, hip, 8, g.Pal.Second); break;
                case 1: // sash with hanging tails
                    g.Tube(new float3(0f, beltY, 0f), new float3(0f, top, 0f), hip * 1.05f, hip * 1.02f, 8, g.Pal.Accent);
                    for (int k = 0; k < 2; k++)
                        g.Box(new float3(hip * 0.55f + k * 0.03f, beltY - 0.12f, hip * 0.75f), new float3(0.018f, 0.12f, 0.003f), g.Pal.Accent, 0f, 0.1f + k * 0.12f);
                    break;
                case 2: // wide obi
                    g.Tube(new float3(0f, beltY - 0.06f, 0f), new float3(0f, top, 0f), hip * 1.06f, hip * 1.04f, 8, g.Pal.Second);
                    g.Tube(new float3(0f, beltY - 0.01f, 0f), new float3(0f, beltY + 0.01f, 0f), hip * 1.08f, hip * 1.08f, 8, g.Pal.Accent);
                    g.Box(new float3(0f, beltY - 0.02f, -hip * 0.78f), new float3(0.07f, 0.05f, 0.03f), g.Pal.Second);
                    break;
                case 3: // rope cord with a knot
                    g.Tube(new float3(0f, beltY, 0f), new float3(0f, top, 0f), hip, hip * 0.98f, 8, g.Pal.Main);
                    g.Ring(new float3(0f, beltY + 0.03f, 0f), Up, hip * 1.04f, 0.008f, 10, g.Pal.Wrap);
                    g.Ball(new float3(hip * 0.4f, beltY + 0.03f, hip * 0.72f), 0.016f, g.Pal.Wrap);
                    g.Tube(new float3(hip * 0.4f, beltY + 0.02f, hip * 0.74f), new float3(hip * 0.45f, beltY - 0.14f, hip * 0.76f), 0.005f, 0.008f, 4, g.Pal.Wrap);
                    break;
                case 4: // buckle belt
                    g.Tube(new float3(0f, beltY, 0f), new float3(0f, top, 0f), hip * 1.03f, hip * 1.01f, 8, g.Pal.Wrap);
                    BevelPlate(g, new float3(0f, (beltY + top) * 0.5f, hip * 0.75f), new float3(0.034f, 0.034f, 0.008f), WarmRidgeHighlight(g.Pal.Edge, 0.24f), bevel: 0.24f);
                    g.Box(new float3(0f, (beltY + top) * 0.5f, hip * 0.756f), new float3(0.019f, 0.019f, 0.007f), CoolSteelAo(g.Pal.Wrap, 0.22f));
                    break;
                default: // belt with pouches
                    g.Tube(new float3(0f, beltY, 0f), new float3(0f, top, 0f), hip * 1.03f, hip * 1.01f, 8, g.Pal.Wrap);
                    for (int side = -1; side <= 1; side += 2)
                        BevelPlate(g, new float3(side * hip * 0.8f, beltY - 0.04f, hip * 0.35f), new float3(0.040f, 0.045f, 0.026f), CoolSteelAo(g.Pal.Wrap, 0.18f), side * 0.9f, bevel: 0.22f);
                    break;
            }
        }


        private static void Legwear(Kit g, int variant, float hip, float h)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * hip * 0.52f;
                var ankle = new float3(x, 0.02f, 0f);
                var shin = new float3(x, h * 0.32f, 0f);
                float r = hip * 0.42f;
                switch (variant)
                {
                    case 1: // puttee wraps
                        for (int k = 0; k < 5; k++)
                        {
                            float y = math.lerp(ankle.y, shin.y, k / 5f);
                            g.Tube(new float3(x, y, 0f), new float3(x, y + 0.035f, 0f), r * 1.05f, r * 1.08f, 6, k % 2 == 0 ? g.Pal.Wrap : Mul(g.Pal.Wrap, 0.85f));
                        }
                        break;
                    case 2: // boot tops
                        g.Tube(ankle, shin, r * 1.12f, r * 1.25f, 7, g.Pal.Wrap);
                        g.Tube(shin, shin + Up * 0.03f, r * 1.32f, r * 1.32f, 7, Mul(g.Pal.Wrap, 0.8f));
                        break;
                    case 3: // rolled cuffs
                        g.Tube(ankle + Up * 0.03f, ankle + Up * 0.08f, r * 1.12f, r * 1.12f, 6, g.Pal.Second);
                        break;
                    case 4: // flared bell bottoms
                        g.Tube(ankle + Up * 0.12f, ankle - Up * 0.01f, r * 1.0f, r * 1.5f, 6, g.Pal.Main);
                        break;
                    case 5: // PA-21: heroic beveled greaves (+16% plate thickness, AO ankle/knee collars + bright shin ridge)
                        BevelPlate(g, math.lerp(ankle, shin, 0.55f) + Front * r * 1.08f,
                            new float3(r * 0.90f, (shin.y - ankle.y) * 0.47f, 0.0115f), WarmRidgeHighlight(g.Pal.Metal, 0.15f), bevel: 0.24f);
                        g.Tube(ankle + Up * 0.018f, ankle + Up * 0.034f, r * 1.18f, r * 1.16f, 7, CoolSteelAo(g.Pal.Metal, 0.30f));
                        g.Tube(shin - Up * 0.018f, shin, r * 1.20f, r * 1.23f, 7, CoolSteelAo(g.Pal.Metal, 0.28f));
                        g.BevelSlab(ankle + Up * 0.03f + Front * r * 1.17f, shin + Front * r * 1.17f,
                            0.006f, 0.0052f, Front, WarmRidgeHighlight(g.Pal.Edge, 0.25f), 0.26f);
                        break;
                }
            }
        }


        private static void LowerHem(Kit g, int variant, float y, float r, bool skirt, float hip)
        {
            if (skirt)
            {
                Hem(g, variant, y, r, r * 0.8f);
                return;
            }
            for (int side = -1; side <= 1; side += 2)
            {
                var c = new float3(side * hip * 0.52f, y, 0f);
                float rr = hip * 0.42f;
                switch (variant)
                {
                    case 0: g.Tube(c, c + Up * 0.02f, rr * 1.12f, rr * 1.12f, 6, g.Pal.Second); break;
                    case 1: g.Tube(c, c + Up * 0.05f, rr * 1.15f, rr * 1.12f, 6, g.Pal.Accent); break;
                    case 2: g.Bar(c + new float3(side * rr, 0f, 0f), c + new float3(side * rr, 0.12f, 0f), 0.008f, 0.004f, new float3(side, 0f, 0f), Soot); break;
                    case 3:
                        for (int k = 0; k < 4; k++)
                        {
                            float a = k * math.PI / 2f + 0.4f;
                            var at = c + new float3(math.sin(a) * rr, 0.03f, math.cos(a) * rr);
                            g.Spike(at, at - Up * 0.05f, 0.022f, 3, g.Pal.Main);
                        }
                        break;
                    case 4:
                        g.Tube(c, c + Up * 0.015f, rr * 1.14f, rr * 1.14f, 6, g.Pal.Second);
                        g.Tube(c + Up * 0.03f, c + Up * 0.042f, rr * 1.12f, rr * 1.12f, 6, g.Pal.Accent);
                        break;
                    default:
                        g.Box(c + new float3(0f, 0.08f, rr * 1.02f), new float3(rr * 0.7f, 0.06f, 0.004f), g.Pal.Second, 0f, side * 0.4f);
                        break;
                }
            }
        }


        private static void LowerPlates(Kit g, int variant, float hip, float beltY, float h)
        {
            // PA-21: Heroic lower armor (+15–17% plate thickness, 1-step bevels, warm ridge + cool steel-indigo AO).
            Color metalHi = WarmRidgeHighlight(g.Pal.Metal, 0.16f);
            Color metalAo = CoolSteelAo(g.Pal.Metal, 0.30f);
            Color edgeHi = WarmRidgeHighlight(g.Pal.Edge, 0.25f);
            switch (variant)
            {
                case 1: // heroic beveled tassets (alternating warm-lit & cool-AO overlapping lames)
                    for (int side = -1; side <= 1; side += 2)
                        for (int k = 0; k < 3; k++)
                            BevelPlate(g, new float3(side * hip * 0.55f, beltY - 0.05f - k * 0.056f, hip * 0.73f + k * 0.005f),
                                new float3(hip * 0.42f, 0.034f, 0.0072f), k % 2 == 0 ? metalHi : metalAo, 0f, side * 0.08f, 0.26f);
                    break;
                case 2: // heroic knee guards (+16% volume, AO backing ring + warm vertical ridge)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var knee = new float3(side * hip * 0.55f, h * 0.38f, hip * 0.43f);
                        g.Tube(knee - Front * 0.006f, knee + Front * 0.004f, hip * 0.37f, hip * 0.34f, 8, metalAo);
                        g.Ellipsoid(knee, new float3(hip * 0.35f, hip * 0.37f, hip * 0.20f), metalHi);
                        g.BevelSlab(knee + new float3(0f, -hip * 0.26f, hip * 0.17f), knee + new float3(0f, hip * 0.26f, hip * 0.17f),
                            0.0065f, 0.0055f, Front, edgeHi, 0.26f);
                    }
                    break;
                case 3: // thigh pouch
                    BevelPlate(g, new float3(hip * 0.86f, h * 0.6f, hip * 0.1f), new float3(0.035f, 0.056f, 0.046f), CoolSteelAo(g.Pal.Wrap, 0.16f), bevel: 0.22f);
                    g.Tube(new float3(hip * 0.55f, h * 0.62f, 0f), new float3(hip * 0.55f, h * 0.655f, 0f), hip * 0.64f, hip * 0.64f, 8, g.Pal.Wrap);
                    break;
                case 4: // beveled chaps panels
                    for (int side = -1; side <= 1; side += 2)
                        BevelPlate(g, new float3(side * hip * 0.55f, h * 0.45f, hip * 0.51f), new float3(hip * 0.39f, h * 0.31f, 0.0072f),
                            g.Pal.Wrap, 0f, side * 0.05f, 0.22f);
                    break;
                case 5: // beveled loincloth panel
                    BevelPlate(g, new float3(0f, beltY - h * 0.22f, hip * 0.79f), new float3(hip * 0.44f, h * 0.22f, 0.0062f), g.Pal.Accent, bevel: 0.22f);
                    Engrave(g, new Plate(new float3(0f, beltY - h * 0.2f, hip * 0.802f), Up, new float3(1f, 0f, 0f), Front, h * 0.15f, hip * 0.3f), g.Spec.Motif.Region, 0, g.Pal.Main);
                    break;
            }
        }


        // ---------------------------------------------------------------- Ornaments: 底型, 主飾, 垂飾


        private static void BuildHeadwear(Kit g)
        {
            GearLookSpec s = g.Spec;
            float r = 0.11f * s.Width;
            float top; // height of the crown, where the main ornament sits
            switch (g.V6(0))
            {
                case 0: // brimmed hat
                    g.Tube(new float3(0f, 0f, 0f), new float3(0f, 0.012f, 0f), r * (1.5f + s.Curvature * 0.8f), r * (1.5f + s.Curvature * 0.8f), 12, g.Pal.Main);
                    g.Tube(new float3(0f, 0.01f, 0f), new float3(0f, g.Len * 0.5f, 0f), r, r * 0.85f, 10, g.Pal.Main);
                    g.Tube(new float3(0f, 0.012f, 0f), new float3(0f, 0.04f, 0f), r * 1.02f, r * 1.0f, 10, g.Pal.Second);
                    top = g.Len * 0.5f;
                    break;
                case 1: // PA-26 rev 3: Open-face barbute knight helm with genuine carved visor cavity (no pasted black bars)
                    // Upper helmet dome above brow line
                    g.Ellipsoid(new float3(0f, r * 0.58f, 0f), new float3(r * 1.06f, r * 0.72f, r * 1.08f), WarmRidgeHighlight(g.Pal.Metal, 0.16f));
                    // Flush conformal brow rim
                    g.Ring(new float3(0f, r * 0.28f, 0f), Up, r * 1.07f, 0.009f, 14, WarmRidgeHighlight(g.Pal.Edge, 0.22f));
                    // Recessed dark interior liner cavity behind the open face cutout
                    g.Tube(new float3(0f, -r * 0.48f, -r * 0.04f), new float3(0f, r * 0.32f, -r * 0.04f), r * 0.84f, r * 0.84f, 12, CoolSteelAo(Soot, 0.40f));
                    // Open-arc cheek & rear nape walls wrapping from -130° around back to +130°, leaving a genuine front T-opening
                    for (int k = 0; k < 10; k++)
                    {
                        float a0 = math.lerp(0.55f, math.PI * 2f - 0.55f, k / 10f);
                        float a1 = math.lerp(0.55f, math.PI * 2f - 0.55f, (k + 1) / 10f);
                        float am = (a0 + a1) * 0.5f;
                        float3 midP = new float3(math.sin(am) * r * 1.04f, -r * 0.12f, math.cos(am) * r * 1.04f);
                        BevelPlate(g, midP, new float3(r * 0.28f, r * 0.44f, 0.012f), WarmRidgeHighlight(g.Pal.Metal, 0.10f), -am, bevel: 0.22f);
                    }
                    // Sculpted central nasal guard bar bridging the open visor
                    BevelPlate(g, new float3(0f, r * 0.04f, r * 1.04f), new float3(0.014f, r * 0.38f, 0.011f), WarmRidgeHighlight(g.Pal.Edge, 0.25f), bevel: 0.26f);
                    top = r * 1.32f;
                    break;
                case 2: // hood or cap
                    g.Tube(new float3(0f, 0f, -0.02f), new float3(0f, g.Len * 0.8f, -r * s.Curvature), r * 1.05f, 0.01f, 8, g.Pal.Main);
                    g.Ring(new float3(0f, 0.01f, -0.02f), Up, r * 1.07f, 0.008f, 10, g.Pal.Second);
                    top = g.Len * 0.5f;
                    break;
                case 3: // circlet
                    g.Ring(new float3(0f, 0.03f, 0f), Up, r, 0.0095f, 10, WarmRidgeHighlight(g.Pal.Metal, 0.20f));
                    top = 0.05f;
                    break;
                case 4: // wrapped turban
                    for (int k = 0; k < 4; k++)
                        g.Ellipsoid(new float3(0f, 0.02f + k * 0.03f, 0f), new float3(r * (1.12f - k * 0.1f), 0.028f, r * (1.08f - k * 0.1f)), k % 2 == 0 ? g.Pal.Main : g.Pal.Second);
                    top = 0.13f;
                    break;
                default: // conical hat
                    g.Tube(new float3(0f, 0f, 0f), new float3(0f, g.Len * (0.45f + s.Curvature * 0.3f), 0f), r * (1.4f + s.Curvature * 0.5f), 0.004f, 12, g.Pal.Main);
                    g.Ring(new float3(0f, 0.02f, 0f), Up, r * 1.1f, 0.006f, 10, g.Pal.Second);
                    top = g.Len * (0.45f + s.Curvature * 0.3f) * 0.6f;
                    break;
            }


            int bands = (int)math.round(s.MotifDensity * 2f);
            for (int k = 0; k < bands; k++)
                g.Tube(new float3(0f, 0.02f + k * 0.03f, 0f), new float3(0f, 0.035f + k * 0.03f, 0f), r * 1.02f, r * 1.02f, 10, g.Pal.Accent);


            // 主飾.
            var front = new float3(0f, math.min(top, 0.06f), r * 1.02f);
            switch (g.V6(1))
            {
                case 1: // plume
                    g.Loft(new[]
                    {
                        Sec(new float3(r * 0.5f, top * 0.6f, 0f), new float3(0.004f, 0f, 0f), new float3(0f, 0f, 0.003f)),
                        Sec(new float3(r * 0.7f, top + 0.06f, -0.03f), new float3(0.022f, 0f, 0f), new float3(0f, 0f, 0.004f)),
                        Sec(new float3(r * 0.8f, top + 0.12f, -0.09f), new float3(0.003f, 0f, 0f), new float3(0f, 0f, 0.002f)),
                    }, g.Pal.Accent, notch: false);
                    break;
                case 2: g.Gem(front, Front, 0.016f, 0.014f, g.Pal.Accent); break;
                case 3: // horns
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float3 b = new float3(side * r * 0.7f, top * 0.7f, 0f);
                        float3 m = b + new float3(side * 0.05f, 0.04f, 0f);
                        g.Tube(b, m, 0.016f, 0.011f, 6, g.Pal.Edge);
                        g.Spike(m, m + new float3(side * 0.01f, 0.06f, -0.02f), 0.011f, 6, g.Pal.Edge);
                    }
                    break;
                case 4: // crest ridge
                    BevelPlate(g, new float3(0f, top + 0.022f, 0f), new float3(0.008f, 0.028f, r * 0.82f), WarmRidgeHighlight(g.Pal.Accent, 0.18f), bevel: 0.24f);
                    break;
                case 5: // motif badge
                    g.Tube(front - Front * 0.003f, front + Front * 0.004f, 0.024f, 0.024f, 8, g.Pal.Metal);
                    Engrave(g, new Plate(front + Front * 0.005f, Up, new float3(1f, 0f, 0f), Front, 0.018f, 0.018f), s.Motif.Region, 0, g.Pal.Accent);
                    break;
            }


            // 垂飾.
            switch (g.V6(2))
            {
                case 1: // side tassels
                    for (int side = -1; side <= 1; side += 2)
                        g.Tube(new float3(side * r * 1.02f, 0.02f, 0f), new float3(side * r * 1.08f, -0.08f, 0f), 0.006f, 0.014f, 5, g.Pal.Accent);
                    break;
                case 2: // chin cords
                    g.Ring(new float3(0f, -0.04f, 0.02f), new float3(0f, 0.2f, 1f), r * 0.95f, 0.003f, 8, g.Pal.Wrap, math.PI * 0.05f, math.PI * 0.95f);
                    break;
                case 3: // back ribbons
                    for (int side = -1; side <= 1; side += 2)
                        g.Box(new float3(side * 0.02f, -0.04f, -r * 1.02f), new float3(0.012f, 0.07f, 0.0015f), g.Pal.Accent, 0f, side * 0.18f);
                    break;
                case 4: // stepped neck curtain behind
                    for (int k = 0; k < 2; k++)
                        g.Box(new float3(0f, -0.015f - k * 0.035f, -r * (0.98f + k * 0.08f)), new float3(r * (0.75f + k * 0.1f), 0.022f, 0.003f),
                            k == 0 ? g.Pal.Main : g.Pal.Second, 0f, 0f);
                    break;
                case 5: // ear beads
                    for (int side = -1; side <= 1; side += 2)
                        for (int k = 0; k < 3; k++)
                            g.Ball(new float3(side * r * 1.0f, 0.0f - k * 0.02f, 0f), 0.007f, k == 2 ? g.Pal.Accent : g.Pal.Metal);
                    break;
            }
                    // PA-26: Headwear belongs to Garment (防具裝備, 6 slots) — use slots 3..5 for Clash Royale armor brow/cheek/neck guards.
            if (s.PartVariants.Count >= 6)
            {
                Color armHi = WarmRidgeHighlight(g.Pal.Metal, 0.20f);
                Color armAo = CoolSteelAo(g.Pal.Metal, 0.28f);
                switch (g.V6(3)) // Brow visor / faceguard
                {
                    case 1: BevelPlate(g, new float3(0f, 0.045f, r * 1.04f), new float3(r * 0.78f, 0.018f, 0.016f), armHi, bevel: 0.26f); break;
                    case 2: BevelPlate(g, new float3(0f, 0.02f, r * 1.05f), new float3(0.018f, r * 0.44f, 0.014f), g.Pal.Edge, bevel: 0.26f); break;
                    case 3:
                        for (int side = -1; side <= 1; side += 2)
                            BevelPlate(g, new float3(side * r * 0.48f, 0.03f, r * 0.96f), new float3(r * 0.34f, 0.022f, 0.014f), armAo, side * 0.22f, bevel: 0.24f);
                        break;
                    case 4: g.Ring(new float3(0f, 0.055f, 0f), Up, r * 1.08f, 0.010f, 10, armHi); break;
                    case 5: BevelPlate(g, new float3(0f, -0.01f, r * 1.02f), new float3(r * 0.62f, 0.032f, 0.016f), armAo, bevel: 0.26f); break;
                }
                if (g.V6(4) >= 2) // Side ear/cheek armor plates
                {
                    for (int side = -1; side <= 1; side += 2)
                        BevelPlate(g, new float3(side * r * 0.96f, -0.02f, r * 0.14f), new float3(0.012f, r * 0.46f, r * 0.36f),
                            g.V6(4) % 2 == 0 ? armHi : armAo, side * 0.25f, bevel: 0.25f);
                }
                if (g.V6(5) >= 2) // Neck nape guard (gorget)
                {
                    BevelPlate(g, new float3(0f, -0.045f, -r * 0.90f), new float3(r * 0.78f, 0.042f, 0.016f), armAo, bevel: 0.24f);
                }
            }
        }

        private static void BuildCharm(Kit g)
        {
            GearLookSpec s = g.Spec;
            // REQ: gear-looks.md#宙獸飾品 — a small charm: a hanger, a pendant below it, something dangling.
            float size = g.Len * 0.5f;
            var hang = new float3(0f, size * 0.25f, 0f);
            switch (g.V6(0)) // 底型: the hanger
            {
                case 0: g.Ring(hang, Front, size * 0.25f, 0.003f, 8, g.Pal.Metal); break;
                case 1: // chain links
                    for (int k = 0; k < 3; k++)
                        g.Ring(hang + Up * (size * 0.5f - k * size * 0.22f), k % 2 == 0 ? Front : new float3(1f, 0f, 0f), size * 0.1f, 0.0022f, 6, g.Pal.Metal);
                    break;
                case 2: // cord knot
                    g.Tube(hang + Up * size * 0.6f, hang - Up * size * 0.1f, 0.0025f, 0.0025f, 4, g.Pal.Wrap);
                    g.Ball(hang, size * 0.1f, g.Pal.Wrap);
                    break;
                case 3: // clasp bar
                    g.Box(hang + Up * size * 0.1f, new float3(size * 0.28f, size * 0.05f, size * 0.05f), g.Pal.Metal);
                    break;
                case 4: // bead string
                    for (int k = 0; k < 5; k++)
                    {
                        float a = math.PI * (0.15f + k * 0.175f);
                        g.Ball(hang + new float3(math.cos(a) * size * 0.35f, math.sin(a) * size * 0.35f, 0f), size * 0.06f, k % 2 == 0 ? g.Pal.Accent : g.Pal.Main);
                    }
                    break;
                default: // open torc
                    g.Ring(hang + Up * size * 0.1f, Front, size * 0.4f, 0.004f, 10, g.Pal.Metal, 0.5f, 2f * math.PI - 0.5f);
                    break;
            }


            float3 c = new float3(0f, -size * 0.45f, 0f);
            switch (g.V6(1)) // 主飾: the pendant
            {
                case 0: g.Ball(c, size * 0.42f, g.Pal.Accent); break;
                case 1: g.Spike(c + new float3(0f, size * 0.4f, 0f), c - new float3(0f, size * 0.6f, 0f), size * 0.35f, 6, g.Pal.Accent); break;
                case 2: g.Box(c, new float3(size * 0.32f, size * 0.42f, 0.004f), g.Pal.Main, 0f, math.PI / 4f); break;
                case 3: // medallion carrying the region motif
                    g.Tube(c + new float3(0f, 0f, -0.004f), c + new float3(0f, 0f, 0.004f), size * 0.4f, size * 0.4f, 8, g.Pal.Metal);
                    Engrave(g, new Plate(c + Front * 0.005f, Up, new float3(1f, 0f, 0f), Front, size * 0.3f, size * 0.3f), s.Motif.Region, g.V6(2) & 1, g.Pal.Accent);
                    break;
                case 4: // crescent
                    for (int k = 0; k < 6; k++)
                    {
                        float a0 = math.lerp(-2.4f, 2.4f, k / 6f), a1 = math.lerp(-2.4f, 2.4f, (k + 1) / 6f);
                        g.Tube(c + new float3(math.sin(a0), -math.cos(a0), 0f) * size * 0.38f, c + new float3(math.sin(a1), -math.cos(a1), 0f) * size * 0.38f,
                            size * 0.1f * math.cos(a0 * 0.5f) + 0.002f, size * 0.1f * math.cos(a1 * 0.5f) + 0.002f, 5, g.Pal.Accent);
                    }
                    break;
                default: // star
                    g.Ball(c, size * 0.16f, g.Pal.Accent);
                    for (int k = 0; k < 5; k++)
                    {
                        float a = k * 2f * math.PI / 5f;
                        g.Spike(c, c + new float3(math.sin(a), math.cos(a), 0f) * size * 0.45f, size * 0.1f, 4, g.Pal.Accent);
                    }
                    break;
            }
            if (s.MotifDensity > 0.5f) g.Ball(c + new float3(0f, 0f, 0.006f), size * 0.14f, g.Pal.Main);


            var tip = c - Up * size * 0.45f;
            switch (g.V6(2)) // 垂飾
            {
                case 1: g.Tube(tip, tip - Up * size * 0.5f, size * 0.05f, size * 0.14f, 5, g.Pal.Main); break;
                case 2:
                    for (int k = 0; k < 3; k++) g.Ball(tip - Up * size * (0.12f + k * 0.14f), size * 0.06f, k == 1 ? g.Pal.Main : g.Pal.Metal);
                    break;
                case 3: g.Box(tip - Up * size * 0.35f, new float3(size * 0.08f, size * 0.32f, 0.0012f), g.Pal.Second, 0f, 0.2f); break;
                case 4: // bell
                    g.Tube(tip - Up * size * 0.05f, tip - Up * size * 0.3f, size * 0.05f, size * 0.16f, 8, g.Pal.Metal);
                    g.Ball(tip - Up * size * 0.32f, size * 0.04f, g.Pal.Edge);
                    break;
                case 5: // twin chains
                    for (int side = -1; side <= 1; side += 2)
                        g.Tube(tip + new float3(side * size * 0.1f, 0f, 0f), tip + new float3(side * size * 0.2f, -size * 0.5f, 0f), 0.0018f, 0.0018f, 4, g.Pal.Metal);
                    break;
            }
        }


        private static void BuildGloves(Kit g)
        {
            GearLookSpec s = g.Spec;
            // PA-21: Clash Royale heroic gauntlets (+15% cuff/palm bulk, 1-step chamfered plates, warm ridge + cool steel-indigo AO).
            float cuff = s.Width * 0.055f;
            float palm = s.Width * 0.060f;
            float len = g.Len * 0.75f;
            Color metalHi = WarmRidgeHighlight(g.Pal.Metal, 0.18f);
            Color metalAo = CoolSteelAo(g.Pal.Metal, 0.30f);
            Color edgeHi = WarmRidgeHighlight(g.Pal.Edge, 0.26f);
            Color wrapAo = CoolSteelAo(g.Pal.Wrap, 0.24f);


            // Forearm gauntlet cuff & palm body (6 distinct variants)
            switch (g.V6(0))
            {
                case 0: // leather vambrace
                    g.Tube(new float3(0f, -len * 0.65f, 0f), new float3(0f, 0f, 0f), cuff * 0.96f, cuff * 0.86f, 8, wrapAo);
                    BevelPlate(g, new float3(0f, len * 0.22f, 0f), new float3(palm, len * 0.31f, s.Thickness * 0.029f), g.Pal.Main, bevel: 0.24f);
                    break;
                case 1: // plated gauntlet
                    g.Tube(new float3(0f, -len * 0.70f, 0f), new float3(0f, -len * 0.05f, 0f), cuff * 1.14f, cuff * 0.92f, 8, metalAo);
                    BevelPlate(g, new float3(0f, len * 0.20f, 0f), new float3(palm * 1.06f, len * 0.35f, s.Thickness * 0.035f), metalHi, bevel: 0.26f);
                    break;
                case 2: // segmented claw bracer
                    for (int k = 0; k < 3; k++)
                        g.Tube(new float3(0f, -len * (0.60f - k * 0.18f), 0f), new float3(0f, -len * (0.44f - k * 0.18f), 0f),
                            cuff * 1.02f, cuff * 0.97f, 8, k % 2 == 0 ? g.Pal.Main : CoolSteelAo(g.Pal.Second, 0.26f));
                    BevelPlate(g, new float3(0f, len * 0.18f, 0f), new float3(palm, len * 0.29f, s.Thickness * 0.028f), g.Pal.Second, bevel: 0.24f);
                    break;
                case 3: // flared cavalier cuff
                    g.Tube(new float3(0f, -len * 0.60f, 0f), new float3(0f, 0.02f, 0f), cuff * 1.36f, cuff * 0.82f, 8, CoolSteelAo(g.Pal.Second, 0.18f));
                    BevelPlate(g, new float3(0f, len * 0.20f, 0f), new float3(palm * 0.96f, len * 0.27f, s.Thickness * 0.026f), g.Pal.Main, bevel: 0.24f);
                    break;
                case 4: // reinforced split vambrace
                    BevelPlate(g, new float3(0f, -len * 0.25f, 0f), new float3(cuff * 1.12f, len * 0.45f, s.Thickness * 0.046f), metalAo, bevel: 0.24f);
                    BevelPlate(g, new float3(0f, len * 0.24f, 0f), new float3(palm * 1.12f, len * 0.23f, s.Thickness * 0.031f), g.Pal.Wrap, bevel: 0.24f);
                    break;
                default: // fingerless grip glove
                    g.Tube(new float3(0f, -len * 0.35f, 0f), new float3(0f, len * 0.08f, 0f), cuff * 0.90f, palm * 0.94f, 8, g.Pal.Main);
                    g.Ring(new float3(0f, -len * 0.34f, 0f), Up, cuff * 0.94f, 0.006f, 8, wrapAo);
                    break;
            }


            // Knuckle / dorsal accent (6 distinct variants)
            switch (g.V6(1))
            {
                case 0:
                    g.Ring(new float3(0f, -len * 0.08f, 0f), Up, cuff * 0.96f, 0.0095f, 8, WarmRidgeHighlight(g.Pal.Accent, 0.18f));
                    break;
                case 1:
                    BevelPlate(g, new float3(0f, len * 0.35f, s.Thickness * 0.035f), new float3(palm * 1.08f, 0.018f, 0.015f), edgeHi, bevel: 0.26f);
                    break;
                case 2:
                    g.Gem(new float3(0f, len * 0.15f, s.Thickness * 0.037f), Front, 0.016f, 0.012f, WarmRidgeHighlight(g.Pal.Accent, 0.20f));
                    break;
                case 3:
                    for (int k = -1; k <= 1; k++)
                        g.Ball(new float3(k * palm * 0.35f, len * 0.38f, s.Thickness * 0.035f), 0.0095f, edgeHi);
                    break;
                case 4:
                    BevelPlate(g, new float3(0f, len * 0.12f, s.Thickness * 0.039f), new float3(palm * 0.68f, len * 0.17f, 0.010f), WarmRidgeHighlight(g.Pal.Second, 0.16f), bevel: 0.24f);
                    break;
                default:
                    g.Ring(new float3(0f, len * 0.20f, 0f), Up, palm * 1.04f, 0.0075f, 8, edgeHi);
                    break;
            }


            // Trim / wrist spikes (6 distinct variants)
            switch (g.V6(2))
            {
                case 0:
                    g.Tube(new float3(0f, -len * 0.68f, 0f), new float3(0f, -len * 0.57f, 0f), cuff * 1.18f, cuff * 1.18f, 8, WarmRidgeHighlight(g.Pal.Accent, 0.16f));
                    break;
                case 1:
                    for (int k = -1; k <= 1; k += 2)
                        g.Spike(new float3(k * cuff * 0.80f, -len * 0.35f, 0f), new float3(k * cuff * 1.40f, -len * 0.45f, 0f), 0.014f, 4, edgeHi);
                    break;
                case 2:
                    g.Ring(new float3(0f, -len * 0.52f, 0f), Up, cuff * 1.15f, 0.0085f, 8, metalHi);
                    break;
                case 3:
                    for (int k = 0; k < 2; k++)
                        BevelPlate(g, new float3(cuff * 0.88f, -len * (0.20f + k * 0.18f), 0f), new float3(0.0145f, 0.029f, 0.021f), edgeHi, bevel: 0.24f);
                    break;
                case 4:
                    g.Spike(new float3(0f, len * 0.38f, s.Thickness * 0.035f), new float3(0f, len * 0.56f, s.Thickness * 0.046f), 0.012f, 4, WarmRidgeHighlight(g.Pal.Accent, 0.20f));
                    break;
                default:
                    g.Ball(new float3(cuff * 0.92f, -len * 0.30f, 0f), 0.0165f, WarmRidgeHighlight(g.Pal.Accent, 0.20f));
                    break;
            }
            // PA-26: Gloves belong to Garment (防具裝備, 6 slots) — use slots 3..5 for forearm buckler, knuckle claws & elbow guard.
            if (s.PartVariants.Count >= 6)
            {
                switch (g.V6(3)) // Forearm dorsal shield plate
                {
                    case 1: case 3: case 5:
                        BevelPlate(g, new float3(0f, -len * 0.32f, s.Thickness * 0.052f), new float3(cuff * 0.92f, len * 0.34f, 0.014f), metalHi, bevel: 0.26f);
                        break;
                    case 2: case 4:
                        g.Ring(new float3(0f, -len * 0.24f, 0f), Up, cuff * 1.14f, 0.010f, 8, edgeHi);
                        break;
                }
                if (g.V6(4) >= 2) // Armored finger / knuckle ridge guards
                {
                    for (int k = -1; k <= 1; k++)
                        g.Spike(new float3(k * palm * 0.34f, len * 0.42f, s.Thickness * 0.032f),
                                new float3(k * palm * 0.36f, len * 0.56f, s.Thickness * 0.044f), 0.0085f, 4, edgeHi);
                }
                if (g.V6(5) >= 2) // Elbow flare guard
                {
                    BevelPlate(g, new float3(0f, -len * 0.72f, -s.Thickness * 0.02f), new float3(cuff * 1.18f, len * 0.14f, 0.016f), metalAo, bevel: 0.26f);
                }
            }
            // PA-26 rev 3: Anatomically proportional articulated 4 fingers (index/middle/ring/pinky) + opposable thumb.
            float[] fLen = { 0.88f, 1.00f, 0.92f, 0.74f };
            float[] fX   = { -0.72f, -0.24f, 0.24f, 0.70f };
            float knY = len * 0.42f;
            for (int fi = 0; fi < 4; fi++)
            {
                float fx = fX[fi] * palm * 0.92f;
                float fl = len * 0.34f * fLen[fi];
                float fr = palm * (fi == 3 ? 0.17f : 0.20f);
                float3 p0 = new float3(fx, knY, 0f);
                float3 p1 = new float3(fx, knY + fl * 0.56f, fl * 0.14f);
                float3 p2 = new float3(fx, knY + fl, fl * 0.04f);
                g.Ball(p0, fr * 1.08f, edgeHi);
                g.Tube(p0, p1, fr, fr * 0.88f, 6, metalHi);
                g.Tube(p1, p2, fr * 0.86f, fr * 0.66f, 6, metalAo);
                g.Ball(p2, fr * 0.68f, edgeHi);
            }
            // Opposable thumb emerging from palm side
            float3 t0 = new float3(-palm * 0.95f, len * 0.10f, palm * 0.12f);
            float3 t1 = new float3(-palm * 1.48f, len * 0.26f, palm * 0.32f);
            float3 t2 = new float3(-palm * 1.56f, len * 0.44f, palm * 0.42f);
            g.Tube(t0, t1, palm * 0.24f, palm * 0.20f, 6, metalHi);
            g.Tube(t1, t2, palm * 0.19f, palm * 0.15f, 6, edgeHi);
        }
    }
}