using System.Collections.Generic;
using Cosmimera.Core.Random;
using Unity.Mathematics;
using UnityEngine;


namespace Cosmimera.Bootstrap.Demo
{
    // Parts shared by several item families: grips, pommels, guards, blades, region motifs, era craft and wear.
    // Each switch over a part variant has exactly GearLooks.VariantsPerSlot cases; append new shapes at the end and
    // raise VariantsPerSlot (and GearLooks.GeneratorVersion) together.
    // PA-22 (Wave 22): Clash Royale miniature-sculpture upgrade — 1-step chamfered BevelSlab heroic parts, warm gold /
    // silver-white ridge highlights, and cool steel-indigo inner-edge AO (+0 shader passes, +0 VRAM, Pcg32-deterministic).
    public static partial class GearMeshes
    {
        private static readonly Color WarmGoldRidge = new Color(1.00f, 0.92f, 0.68f, 1f);
        private static readonly Color SilverWhiteRidge = new Color(0.95f, 0.97f, 1.00f, 1f);
        private static readonly Color CoolSteelIndigoAo = new Color(0.11f, 0.15f, 0.26f, 1f);


        // PA-22: Warm gold / silver-white sculpted ridge highlight that respects era, age and damage.
        private static Color SculptRidge(Kit g, Color baseCol, Color edgeCol, float lift = 0.55f)
        {
            Color c = Color.Lerp(baseCol, edgeCol, lift);
            float sheen = 0.28f * (1f - g.Spec.Damage * 0.55f) * (1f - g.Spec.Age * 0.35f);
            bool warm = c.r > c.b + 0.08f;
            Color o = Color.Lerp(c, warm ? WarmGoldRidge : SilverWhiteRidge, math.saturate(sheen));
            o.a = 1f;
            return o;
        }


        // PA-22: Cool steel-indigo inner-edge AO preserving PA-13 darkening floors without muddy grey crevices.
        private static Color SteelIndigoAo(Color c, float factor, float indigoMix = 0.22f)
        {
            Color o = Color.Lerp(Mul(c, factor), CoolSteelIndigoAo, math.saturate(indigoMix));
            o.a = 1f;
            return o;
        }


        // PA-22: Compact recessed AO neck collar separating pommels from grips at 6-12m top-down view.
        private static void PommelCollar(Kit g, float3 at, float r)
        {
            Color ao = SteelIndigoAo(g.Pal.Metal, 0.72f);
            g.BevelSlab(at + new float3(0f, r * 0.58f, 0f), at + new float3(0f, r * 0.90f, 0f),
                r * 0.78f, r * 0.78f, new float3(0f, 0f, 1f), ao, 0.26f);
        }


        // ---------------------------------------------------------------- grips


        // REQ: gear-looks.md#部件槽 (握柄／握把纏繩).
        private static void Grip(Kit g, int variant, float y0, float y1, float r)
        {
            Color wood = g.Pal.Second;
            // Hands polish the middle of an old grip (gear-looks.md#五軸 新舊: 握把磨亮).
            Color wrap = Color.Lerp(g.Pal.Wrap, g.Pal.Edge, g.Spec.Age * 0.35f);
            Color ferruleHi = SculptRidge(g, g.Pal.Metal, g.Pal.Edge, 0.42f);
            Color ferruleAo = SteelIndigoAo(g.Pal.Metal, 0.74f);
            float len = y1 - y0;
            switch (variant)
            {
                case 0: // leather rings
                    g.Tube(new float3(0f, y0, 0f), new float3(0f, y1, 0f), r, r * 1.08f, g.Sides, SteelIndigoAo(wood, 0.84f, 0.16f));
                    Wraps(g, y0, len, r, wrap);
                    break;
                case 1: // spiral cord (preserves PA-13 0.72f cord shadow depth with 1-step beveled heroic wraps)
                {
                    g.Tube(new float3(0f, y0, 0f), new float3(0f, y1, 0f), r * 1.02f, r * 1.06f, g.Sides, wrap);
                    Color cordShadow = SteelIndigoAo(wrap, 0.72f, 0.18f);
                    for (int k = 0; k < 6; k++)
                    {
                        float a0 = k * 1.9f, a1 = a0 + 1.9f, am = (a0 + a1) * 0.5f;
                        float ya = y0 + len * k / 6f, yb = y0 + len * (k + 1) / 6f;
                        float3 radN = math.normalizesafe(new float3(math.cos(am), 0f, math.sin(am)), new float3(0f, 0f, 1f));
                        g.BevelSlab(new float3(math.cos(a0) * r * 1.08f, ya, math.sin(a0) * r * 1.08f),
                            new float3(math.cos(a1) * r * 1.08f, yb, math.sin(a1) * r * 1.08f),
                            r * 0.28f, r * 0.16f, radN, cordShadow, 0.26f);
                    }
                    g.BevelSlab(new float3(0f, y0 - 0.008f, 0f), new float3(0f, y0 + 0.006f, 0f), r * 1.20f, r * 1.20f, new float3(0f, 0f, 1f), ferruleAo, 0.26f);
                    g.BevelSlab(new float3(0f, y1 - 0.006f, 0f), new float3(0f, y1 + 0.008f, 0f), r * 1.20f, r * 1.20f, new float3(0f, 0f, 1f), ferruleHi, 0.26f);
                    break;
                }
                case 2: // ribbed, metal ferrules at both ends
                    g.Tube(new float3(0f, y0, 0f), new float3(0f, y1, 0f), r * 0.94f, r * 0.96f, g.Sides, SteelIndigoAo(wood, 0.68f));
                    for (int k = 0; k < 5; k++)
                    {
                        float ya = y0 + len * k / 5f, yb = y0 + len * (k + 0.78f) / 5f;
                        g.Tube(new float3(0f, ya, 0f), new float3(0f, yb, 0f), r * 1.08f, r * 1.16f, g.Sides, wrap);
                    }
                    g.BevelSlab(new float3(0f, y0 - 0.012f, 0f), new float3(0f, y0 + 0.010f, 0f), r * 1.32f, r * 1.32f, new float3(0f, 0f, 1f), ferruleHi, 0.28f);
                    g.BevelSlab(new float3(0f, y1 - 0.010f, 0f), new float3(0f, y1 + 0.012f, 0f), r * 1.32f, r * 1.32f, new float3(0f, 0f, 1f), ferruleHi, 0.28f);
                    break;
                case 3: // diamond cross-wrap over a lighter core
                    g.Tube(new float3(0f, y0, 0f), new float3(0f, y1, 0f), r, r, g.Sides, g.Pal.Accent);
                    for (int k = 0; k < 4; k++)
                    {
                        float ya = y0 + len * k / 4f, yb = y0 + len * (k + 1) / 4f;
                        g.Bar(new float3(-r, ya, r * 0.6f), new float3(r, yb, r * 0.6f), r * 0.28f, r * 0.14f, new float3(0f, 0f, 1f), wrap);
                        g.Bar(new float3(r, ya, r * 0.6f), new float3(-r, yb, r * 0.6f), r * 0.28f, r * 0.14f, new float3(0f, 0f, 1f), wrap);
                        g.Bar(new float3(-r, ya, -r * 0.6f), new float3(r, yb, -r * 0.6f), r * 0.28f, r * 0.14f, new float3(0f, 0f, -1f), wrap);
                        g.Bar(new float3(r, ya, -r * 0.6f), new float3(-r, yb, -r * 0.6f), r * 0.28f, r * 0.14f, new float3(0f, 0f, -1f), wrap);
                    }
                    g.BevelSlab(new float3(0f, y0 - 0.008f, 0f), new float3(0f, y0 + 0.006f, 0f), r * 1.24f, r * 1.24f, new float3(0f, 0f, 1f), ferruleAo, 0.26f);
                    g.BevelSlab(new float3(0f, y1 - 0.006f, 0f), new float3(0f, y1 + 0.008f, 0f), r * 1.24f, r * 1.24f, new float3(0f, 0f, 1f), ferruleHi, 0.26f);
                    break;
                case 4: // bare turned wood, swelling toward the hand
                    g.Tube(new float3(0f, y0, 0f), new float3(0f, y0 + len * 0.5f, 0f), r, r * 1.20f, g.Sides, wood);
                    g.Tube(new float3(0f, y0 + len * 0.5f, 0f), new float3(0f, y1, 0f), r * 1.20f, r, g.Sides, wood);
                    g.BevelSlab(new float3(0f, y1 - 0.012f, 0f), new float3(0f, y1 - 0.005f, 0f), r * 1.18f, r * 1.18f, new float3(0f, 0f, 1f), ferruleAo, 0.24f);
                    g.BevelSlab(new float3(0f, y1 - 0.006f, 0f), new float3(0f, y1 + 0.014f, 0f), r * 1.30f, r * 1.30f, new float3(0f, 0f, 1f), ferruleHi, 0.28f);
                    break;
                default: // fine wire binding (chunkier readable wire bands over cool-indigo AO core, capped at 12 for 6-12m clarity)
                {
                    g.Tube(new float3(0f, y0, 0f), new float3(0f, y1, 0f), r, r, g.Sides, SteelIndigoAo(wood, 0.72f));
                    Color wireHi = SculptRidge(g, g.Pal.Metal, g.Pal.Edge, 0.65f);
                    int rings = math.min(8 + (int)(len / 0.03f), 12);
                    for (int k = 0; k < rings; k++)
                    {
                        float y = y0 + len * (k + 0.5f) / rings;
                        g.Tube(new float3(0f, y - 0.0035f, 0f), new float3(0f, y + 0.0035f, 0f), r * 1.15f, r * 1.15f, 6, wireHi);
                    }
                    break;
                }
            }


            if (g.Era == ArchEra.Primal) Lashing(g, y0 + len * 0.5f, r);
        }


        // Binding rings: denser with ornament. PA-22: 2-tier sculpted leather band with recessed cool-indigo AO lip.
        private static void Wraps(Kit g, float y0, float length, float r, Color c)
        {
            int rings = 1 + (int)math.round(g.Spec.MotifDensity * 3f) + (g.Era == ArchEra.Primal ? 2 : 0);
            Color aoLip = SteelIndigoAo(c, 0.70f, 0.20f);
            for (int k = 0; k < rings; k++)
            {
                float y = y0 + length * (k + 0.5f) / rings;
                g.Tube(new float3(0f, y - 0.009f, 0f), new float3(0f, y - 0.0045f, 0f), r * 1.12f, r * 1.22f, g.Sides, aoLip);
                g.Tube(new float3(0f, y - 0.0045f, 0f), new float3(0f, y + 0.0075f, 0f), r * 1.22f, r * 1.16f, g.Sides, c);
            }
        }


        // Crossed sinew lashing: primal gear is tied together, not riveted.
        private static void Lashing(Kit g, float y, float r)
        {
            g.Bar(new float3(-r * 1.2f, y - r * 1.6f, r * 1.05f), new float3(r * 1.2f, y + r * 1.6f, r * 1.05f), r * 0.34f, r * 0.17f, new float3(0f, 0f, 1f), g.Pal.Wrap);
            g.Bar(new float3(r * 1.2f, y - r * 1.6f, r * 1.05f), new float3(-r * 1.2f, y + r * 1.6f, r * 1.05f), r * 0.34f, r * 0.17f, new float3(0f, 0f, 1f), g.Pal.Wrap);
        }


        // ---------------------------------------------------------------- pommels and butt caps


        private static void Pommel(Kit g, int variant, float3 at, float r)
        {
            Color m = g.Pal.Metal;
            Color ridge = SculptRidge(g, m, g.Pal.Edge, 0.52f);
            Color ao = SteelIndigoAo(m, 0.74f);
            switch (variant)
            {
                case 0: // heroic ringed orb counterweight
                    PommelCollar(g, at, r);
                    g.Ellipsoid(at, new float3(r * 1.12f, r * 1.04f, r * 1.12f), m);
                    g.BevelSlab(at - new float3(0f, r * 0.26f, 0f), at + new float3(0f, r * 0.26f, 0f),
                        r * 1.22f, r * 1.22f, new float3(0f, 0f, 1f), ridge, 0.30f);
                    break;
                case 1: // 1-step chamfered diamond block (45-deg rotated via diagonal normal)
                {
                    PommelCollar(g, at, r);
                    var diagN = new float3(0.70710678f, 0f, 0.70710678f);
                    g.BevelSlab(at - new float3(0f, r * 0.90f, 0f), at + new float3(0f, r * 0.90f, 0f),
                        r * 1.12f, r * 1.12f, diagN, m, 0.32f);
                    g.BevelSlab(at - new float3(0f, r * 0.22f, 0f), at + new float3(0f, r * 0.22f, 0f),
                        r * 1.22f, r * 1.22f, diagN, ridge, 0.28f);
                    break;
                }
                case 2: // beveled counterweight crown with faceted spike
                    g.BevelSlab(at + new float3(0f, r * 0.24f, 0f), at + new float3(0f, r * 0.72f, 0f),
                        r * 1.14f, r * 1.14f, new float3(0f, 0f, 1f), ridge, 0.28f);
                    g.BevelSlab(at + new float3(0f, r * 0.08f, 0f), at + new float3(0f, r * 0.28f, 0f),
                        r * 0.96f, r * 0.96f, new float3(0f, 0f, 1f), ao, 0.24f);
                    g.Spike(at + new float3(0f, r * 0.32f, 0f), at - new float3(0f, r * 1.65f, 0f), r * 1.08f, 6, m);
                    break;
                case 3: // sculpted wheel disc with beveled rim & twin-sided gem
                    PommelCollar(g, at, r);
                    g.Tube(at + new float3(0f, 0f, -r * 0.44f), at + new float3(0f, 0f, r * 0.44f), r * 1.22f, r * 1.22f, 8, ao);
                    g.Ring(at, new float3(0f, 0f, 1f), r * 1.18f, r * 0.26f, 8, ridge);
                    g.Gem(at + new float3(0f, 0f, r * 0.42f), new float3(0f, 0f, 1f), r * 0.50f, r * 0.44f, g.Pal.Accent);
                    g.Gem(at - new float3(0f, 0f, r * 0.42f), new float3(0f, 0f, -1f), r * 0.50f, r * 0.44f, g.Pal.Accent);
                    break;
                case 4: // ring loop with beveled clasp and hanging tassel
                    PommelCollar(g, at, r);
                    g.Ring(at - new float3(0f, r * 0.9f, 0f), new float3(0f, 0f, 1f), r * 0.92f, r * 0.28f, 8, ridge);
                    g.BevelSlab(at - new float3(0f, r * 1.95f, 0f), at - new float3(0f, r * 1.55f, 0f),
                        r * 0.44f, r * 0.44f, new float3(0f, 0f, 1f), ao, 0.26f);
                    g.Tube(at - new float3(0f, r * 1.85f, 0f), at - new float3(r * 0.4f, r * 4f, 0f), r * 0.38f, r * 0.58f, 5, g.Pal.Accent);
                    break;
                default: // fishtail: flat-profiled 1-step beveled twin blades with center boss
                    PommelCollar(g, at, r);
                    g.BevelSlab(at, at + new float3(-r * 1.34f, -r * 1.24f, 0f), r * 0.42f, r * 0.26f, new float3(0f, 0f, 1f), ridge, 0.28f);
                    g.BevelSlab(at, at + new float3(r * 1.34f, -r * 1.24f, 0f), r * 0.42f, r * 0.26f, new float3(0f, 0f, 1f), ridge, 0.28f);
                    g.Ball(at, r * 0.60f, g.Pal.Accent);
                    break;
            }
        }


        // ---------------------------------------------------------------- guards


        private static void Guard(Kit g, int variant, float y, float width)
        {
            Color m = g.Pal.Metal;
            Color ridge = SculptRidge(g, m, g.Pal.Edge, 0.58f);
            Color ao = SteelIndigoAo(m, 0.72f);
            switch (variant)
            {
                case 0: // straight cross: flat-profiled 1-step chamfered slab + central AO collar & heroic ridge boss + beveled tips
                    g.BevelSlab(new float3(0f, y - 0.015f, 0f), new float3(0f, y + 0.015f, 0f),
                        width * 0.54f, 0.019f, new float3(0f, 0f, 1f), m, 0.26f);
                    g.BevelSlab(new float3(0f, y - 0.022f, 0f), new float3(0f, y - 0.012f, 0f),
                        width * 0.16f, 0.017f, new float3(0f, 0f, 1f), ao, 0.24f);
                    g.BevelSlab(new float3(0f, y - 0.016f, 0f), new float3(0f, y + 0.021f, 0f),
                        width * 0.13f, 0.023f, new float3(0f, 0f, 1f), ridge, 0.30f);
                    for (int side = -1; side <= 1; side += 2)
                        g.BevelSlab(new float3(side * width * 0.45f, y, 0f), new float3(side * width * 0.57f, y, 0f),
                            0.019f, 0.018f, new float3(0f, 0f, 1f), ridge, 0.28f);
                    break;
                case 1: // crescent, tips toward the blade: symmetric flat-thickness beveled wings + recessed AO center & bright crest
                    g.BevelSlab(new float3(0f, y - 0.018f, 0f), new float3(0f, y + 0.014f, 0f),
                        width * 0.16f, 0.019f, new float3(0f, 0f, 1f), ao, 0.24f);
                    g.BevelSlab(new float3(0f, y - 0.010f, 0f), new float3(0f, y + 0.020f, 0f),
                        width * 0.11f, 0.022f, new float3(0f, 0f, 1f), ridge, 0.30f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        g.BevelSlab(new float3(0f, y, 0f), new float3(side * width * 0.32f, y + 0.012f, 0f),
                            0.017f, 0.017f, new float3(0f, 0f, 1f), m, 0.26f);
                        g.BevelSlab(new float3(side * width * 0.29f, y + 0.011f, 0f), new float3(side * width * 0.57f, y + 0.039f, 0f),
                            0.013f, 0.013f, new float3(0f, 0f, 1f), ridge, 0.28f);
                    }
                    break;
                case 2: // disc (tsuba): 2-step chamfered flat disc with cool-indigo underside AO, warm top bevel & habaki collar
                    g.Tube(new float3(0f, y - 0.010f, 0f), new float3(0f, y - 0.004f, 0f), width * 0.28f, width * 0.34f, 10, ao);
                    g.Tube(new float3(0f, y - 0.004f, 0f), new float3(0f, y + 0.005f, 0f), width * 0.34f, width * 0.34f, 10, m);
                    g.Tube(new float3(0f, y + 0.005f, 0f), new float3(0f, y + 0.010f, 0f), width * 0.34f, width * 0.28f, 10, ridge);
                    g.Ring(new float3(0f, y, 0f), new float3(0f, 1f, 0f), width * 0.34f, 0.0065f, 10, g.Pal.Accent);
                    g.BevelSlab(new float3(0f, y + 0.006f, 0f), new float3(0f, y + 0.022f, 0f),
                        width * 0.13f, 0.014f, new float3(0f, 0f, 1f), ridge, 0.26f);
                    break;
                case 3: // stub: chunky 1-step chamfered guard block + AO under-collar & top ridge plate
                    g.BevelSlab(new float3(0f, y - 0.025f, 0f), new float3(0f, y - 0.015f, 0f),
                        width * 0.20f, 0.016f, new float3(0f, 0f, 1f), ao, 0.24f);
                    g.BevelSlab(new float3(0f, y - 0.019f, 0f), new float3(0f, y + 0.019f, 0f),
                        width * 0.29f, 0.020f, new float3(0f, 0f, 1f), m, 0.28f);
                    g.BevelSlab(new float3(0f, y + 0.013f, 0f), new float3(0f, y + 0.023f, 0f),
                        width * 0.24f, 0.017f, new float3(0f, 0f, 1f), ridge, 0.28f);
                    break;
                case 4: // swept quillons curling back toward the hand, with beveled hub & bolder knuckle ring
                    g.BevelSlab(new float3(0f, y - 0.016f, 0f), new float3(0f, y + 0.014f, 0f),
                        width * 0.15f, 0.017f, new float3(0f, 0f, 1f), ao, 0.26f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        g.BevelSlab(new float3(0f, y, 0f), new float3(side * width * 0.41f, y + 0.013f, 0f),
                            0.011f, 0.010f, new float3(0f, 0f, 1f), m, 0.26f);
                        g.BevelSlab(new float3(side * width * 0.39f, y + 0.012f, 0f), new float3(side * width * 0.53f, y - 0.032f, 0f),
                            0.009f, 0.008f, new float3(0f, 0f, 1f), ridge, 0.28f);
                    }
                    g.Ring(new float3(0f, y - 0.01f, 0.025f), new float3(1f, 0f, 0f), 0.021f, 0.0065f, 6, ridge, 0f, math.PI);
                    break;
                default: // flared wings with sculpted ridge edges, AO center bezel & twin-sided set stone
                    g.BevelSlab(new float3(0f, y - 0.018f, 0f), new float3(0f, y + 0.020f, 0f),
                        width * 0.14f, 0.017f, new float3(0f, 0f, 1f), ao, 0.26f);
                    for (int side = -1; side <= 1; side += 2)
                        g.Loft(new[]
                        {
                            Sec(new float3(0f, y, 0f), new float3(0f, 0.016f, 0f), new float3(0f, 0f, 0.014f)),
                            Sec(new float3(side * width * 0.3f, y + 0.012f, 0f), new float3(0f, 0.02f, 0f), new float3(0f, 0f, 0.009f)),
                            Sec(new float3(side * width * 0.55f, y + 0.05f, 0f), new float3(0f, 0.005f, 0f), new float3(0f, 0f, 0.004f)),
                        }, m, notch: false, edge: ridge);
                    g.Gem(new float3(0f, y + 0.004f, 0.014f), new float3(0f, 0f, 1f), 0.013f, 0.012f, g.Pal.Accent);
                    g.Gem(new float3(0f, y + 0.004f, -0.014f), new float3(0f, 0f, -1f), 0.013f, 0.012f, g.Pal.Accent);
                    break;
            }
        }


        // ---------------------------------------------------------------- blades


        // A lozenge-section blade lofted along `dir`, bending sideways by `curve`; its profile comes from `shape` and its
        // flat carries the `face` treatment (fuller, region motif, ridge).
        private static void BladeAlong(Kit g, float3 root, float3 dir, float length, float width, int shape, float curve, int face)
        {
            // PA-26 rev 2: Smooth continuous blade-to-tip loft with proportional spine thickness taper (zero tip step).
            int segs = shape == 4 ? 18 : 14;
            float3 side = new float3(1f, 0f, 0f);
            float thick = width * 0.22f * g.Spec.Thickness;
            var sections = new List<(float3, float3, float3)>();
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float taper;
                float offset = 0f;
                switch (shape)
                {
                    case 0: taper = 1f + 0.16f * math.sin(t * math.PI) - t * t * 1.0f; break;        // leaf
                    case 1: // smooth clipped spear-point (continuous C1 transition into tip)
                        if (t < 0.74f) taper = 1f - 0.08f * (t / 0.74f);
                        else { float u = (t - 0.74f) / 0.26f; taper = 0.92f * (1f - u * u); }
                        break;
                    case 2: taper = math.sqrt(math.max(0f, 1f - t * t)); break;                      // round
                    case 3: taper = 1f - t * 0.55f; break;                                           // chisel
                    case 4: taper = (1f - t * t) * (1f + 0.16f * math.sin(t * math.PI * 7f)); break; // flamberge
                    default:                                                                         // cleaver: widens then curves cleanly to tip
                        taper = t < 0.80f ? 0.82f + 0.44f * t : 1.172f * (1f - math.pow((t - 0.80f) / 0.20f, 1.4f));
                        offset = 0.26f * t;
                        break;
                }
                taper = math.max(0f, taper) * (i == segs ? 1f : g.Wobble());
                if (i == segs && shape != 3) taper = 0f;
                // Continuous spine thickness: proportional to blade width taper & distal taper, converging cleanly to tip.
                float distal = 1f - 0.42f * t * t;
                float thickFactor = (i == segs && shape != 3) ? 0.015f : math.max(0.015f, math.pow(math.max(0.001f, taper), 0.78f) * distal);
                float3 c = root + dir * (t * length) + side * (curve * length * 0.25f * t * t + offset * width);
                sections.Add(Sec(c, side * width * taper, new float3(0f, 0f, thick * thickFactor)));
            }
            Color bladeEdge = SculptRidge(g, g.Pal.Metal, g.Pal.Edge, 0.70f);
            g.Loft(sections.ToArray(), g.Pal.Metal, notch: true, edge: bladeEdge);


            // REQ: gear-looks.md#部件槽 (刃面紋樣).
            // PA-22: Preserves PA-13 0.60f fuller depth via cool steel-indigo AO + adds flat-profiled BevelSlab fuller ridges.
            float3 mid = root + dir * (length * 0.42f) + side * (curve * length * 0.04f);
            float hu = length * 0.3f, hv = width * 0.42f;
            Color fullerAo = SteelIndigoAo(g.Pal.Metal, 0.60f, 0.26f);
            Color ridgeHi = SculptRidge(g, g.Pal.Metal, g.Pal.Edge, 0.72f);
            float fullerDepth = math.max(0.0018f, thick * 0.14f);
            float ridgeDepth = math.max(0.0024f, thick * 0.19f);
            for (int f = -1; f <= 1; f += 2)
            {
                var n = new float3(0f, 0f, f);
                float3 o = mid + n * (thick * 0.92f);
                switch (face)
                {
                    case 0: // single fuller flanked by twin sculpted bevel ridges
                        g.BevelSlab(o - dir * hu, o + dir * hu, width * 0.11f, fullerDepth, n, fullerAo, 0.22f);
                        for (int s = -1; s <= 1; s += 2)
                            g.BevelSlab(o - dir * (hu * 0.96f) + side * (s * width * 0.135f),
                                o + dir * (hu * 0.96f) + side * (s * width * 0.135f),
                                width * 0.036f, ridgeDepth, n, ridgeHi, 0.28f);
                        break;
                    case 1:
                        Engrave(g, new Plate(o, dir, side, n, hu, hv), g.Spec.Motif.Region, 0, g.Pal.Accent);
                        break;
                    case 2:
                        Engrave(g, new Plate(o, dir, side, n, hu, hv), g.Spec.Motif.Region, 1, g.Pal.Accent);
                        break;
                    case 3: // twin fullers separated by a crisp central raised ridge
                        g.BevelSlab(o - dir * hu + side * width * 0.20f, o + dir * hu * 0.8f + side * width * 0.20f, width * 0.068f, fullerDepth, n, fullerAo, 0.22f);
                        g.BevelSlab(o - dir * hu - side * width * 0.20f, o + dir * hu * 0.8f - side * width * 0.20f, width * 0.068f, fullerDepth, n, fullerAo, 0.22f);
                        g.BevelSlab(o - dir * (hu * 0.95f), o + dir * (hu * 0.85f), width * 0.048f, ridgeDepth * 1.1f, n, ridgeHi, 0.28f);
                        break;
                    case 4: // fuller with beveled edge ridges + motif plate at the root
                        g.BevelSlab(o, o + dir * hu, width * 0.095f, fullerDepth, n, fullerAo, 0.22f);
                        for (int s = -1; s <= 1; s += 2)
                            g.BevelSlab(o + side * (s * width * 0.115f), o + dir * (hu * 0.96f) + side * (s * width * 0.115f),
                                width * 0.032f, ridgeDepth, n, ridgeHi, 0.28f);
                        Engrave(g, new Plate(o - dir * hu * 0.6f, dir, side, n, hu * 0.35f, hv), g.Spec.Motif.Region, 0, g.Pal.Accent);
                        break;
                    default: // raised sculpted spine with cool-indigo root crease + inlaid motif beside it
                        g.BevelSlab(root + dir * 0.01f + n * (thick * 0.88f), root + dir * (length * 0.85f) + n * (thick * 0.45f),
                            width * 0.062f, math.max(0.0026f, thick * 0.21f), n, ridgeHi, 0.30f);
                        g.BevelSlab(root + dir * 0.02f + side * (width * 0.075f) + n * (thick * 0.82f),
                            root + dir * (length * 0.78f) + side * (width * 0.055f) + n * (thick * 0.40f),
                            width * 0.024f, fullerDepth * 0.85f, n, fullerAo, 0.20f);
                        Engrave(g, new Plate(o + side * width * 0.25f, dir, side, n, hu * 0.8f, hv * 0.45f), g.Spec.Motif.Region, 1, g.Pal.Accent);
                        break;
                }
            }


            Cracks(g, new Plate(mid + new float3(0f, 0f, thick * 0.95f), dir, side, new float3(0f, 0f, 1f), hu, hv));
        }


        // ---------------------------------------------------------------- region motifs


        // A flat patch of surface: centre, along (U), across (V), outward normal, half extents in metres.
        private readonly struct Plate
        {
            public readonly float3 O, U, V, N;
            public readonly float HalfU, HalfV;


            public Plate(float3 o, float3 u, float3 v, float3 n, float halfU, float halfV)
            {
                O = o;
                U = math.normalizesafe(u, new float3(0f, 1f, 0f));
                V = math.normalizesafe(v, new float3(1f, 0f, 0f));
                N = math.normalizesafe(n, new float3(0f, 0f, 1f));
                HalfU = halfU;
                HalfV = halfV;
            }


            public float3 At(float2 p) => O + U * p.x + V * p.y;
        }


        private static readonly List<(float2 a, float2 b)> MotifScratch = new List<(float2, float2)>();


        // REQ: gear-looks.md#地區與時代的器物語彙 — the region's signature motif, two forms each, inlaid on a plate.
        // Element count follows MotifDensity, layout jitter follows the look's own motif stream.
        private static void Engrave(Kit g, in Plate p, ArchRegion region, int form, Color col)
        {
            MotifScratch.Clear();
            MotifSegments(region, form & 1, p.HalfU, p.HalfV, g.Spec.MotifDensity, ref g.MotifRng, MotifScratch);
            float lw = math.clamp(math.min(p.HalfU, p.HalfV) * 0.09f, 0.0012f, 0.012f);
            float depth = lw * 0.45f;
            float3 lift = p.N * depth * 0.6f;
            foreach ((float2 a, float2 b) in MotifScratch)
                g.Bar(p.At(a) + lift, p.At(b) + lift, lw * 0.5f, depth, p.N, col);
        }


        private static void MotifSegments(ArchRegion region, int form, float hu, float hv, float density, ref Pcg32 rng,
            List<(float2 a, float2 b)> o)
        {
            int n = 2 + (int)math.round(density * 5f);
            switch (region)
            {
                case ArchRegion.Verdant when form == 0: // leaf veins: a midrib with alternating side veins
                    o.Add((new float2(-hu * 0.9f, 0f), new float2(hu * 0.9f, 0f)));
                    for (int i = 0; i < n; i++)
                    {
                        float x = math.lerp(-0.75f, 0.7f, (i + 0.5f) / n) * hu;
                        float s = i % 2 == 0 ? 1f : -1f;
                        o.Add((new float2(x, 0f), new float2(x + hu * 0.2f, s * hv * 0.75f)));
                    }
                    break;
                case ArchRegion.Verdant: // creeping vine with leaves at the crests
                {
                    float phase = rng.NextFloat() * math.PI;
                    const int segs = 10;
                    float2 prev = Vine(-1f, hu, hv, phase);
                    for (int i = 1; i <= segs; i++)
                    {
                        float2 next = Vine(-1f + 2f * i / segs, hu, hv, phase);
                        o.Add((prev, next));
                        if (i % (segs / math.min(n, segs)) == 0 && i < segs) Diamond(o, next + new float2(0f, math.sign(next.y + 1e-4f) * hv * 0.2f), math.min(hu, hv) * 0.2f);
                        prev = next;
                    }
                    break;
                }
                case ArchRegion.Lava when form == 0: // sawtooth band
                {
                    int teeth = 3 + n;
                    for (int i = 0; i < teeth; i++)
                    {
                        float x0 = math.lerp(-0.9f, 0.9f, (float)i / teeth) * hu, x1 = math.lerp(-0.9f, 0.9f, (float)(i + 1) / teeth) * hu;
                        float y0 = (i % 2 == 0 ? -0.6f : 0.6f) * hv, y1 = -y0;
                        o.Add((new float2(x0, y0), new float2(x1, y1)));
                    }
                    break;
                }
                case ArchRegion.Lava: // molten flow lines that fork like cooling cracks
                    for (int line = -1; line <= 1; line += 2)
                    {
                        float2 prev = new float2(-hu * 0.9f, line * hv * 0.35f);
                        for (int i = 1; i <= 6; i++)
                        {
                            var next = new float2(math.lerp(-0.9f, 0.9f, i / 6f) * hu, line * hv * 0.35f + (rng.NextFloat() - 0.5f) * hv * 0.45f);
                            o.Add((prev, next));
                            if (i <= n / 2) o.Add((next, next + new float2(hu * 0.12f, -line * hv * 0.3f)));
                            prev = next;
                        }
                    }
                    break;
                case ArchRegion.Ice when form == 0: // snow crystals
                {
                    int stars = 1 + n / 3;
                    float r = math.min(hv * 0.85f, hu / stars * 0.85f);
                    for (int s = 0; s < stars; s++)
                    {
                        var c = new float2(math.lerp(-hu, hu, (s + 0.5f) / stars), 0f);
                        for (int arm = 0; arm < 3; arm++)
                        {
                            float a = arm * math.PI / 3f;
                            var d = new float2(math.cos(a), math.sin(a)) * r;
                            o.Add((c - d, c + d));
                            if (density > 0.4f)
                                for (int end = -1; end <= 1; end += 2)
                                {
                                    float2 at = c + d * end * 0.6f;
                                    var tick = new float2(math.cos(a + 0.9f), math.sin(a + 0.9f)) * r * 0.25f;
                                    o.Add((at, at + tick * end));
                                }
                        }
                    }
                    break;
                }
                case ArchRegion.Ice: // overlapping scales
                {
                    int cols = 1 + n;
                    float s = math.min(hu / cols, hv * 0.5f);
                    for (int row = -1; row <= 1; row++)
                        for (int col = 0; col < cols; col++)
                        {
                            float x = math.lerp(-hu, hu, (col + 0.5f + (row & 1) * 0.5f) / (cols + 0.5f));
                            float y = row * s * 1.1f;
                            o.Add((new float2(x - s * 0.8f, y + s * 0.4f), new float2(x, y - s * 0.4f)));
                            o.Add((new float2(x, y - s * 0.4f), new float2(x + s * 0.8f, y + s * 0.4f)));
                        }
                    break;
                }
                case ArchRegion.Storm when form == 0: // lightning bolt
                {
                    int kinks = 3 + n / 2;
                    float2 prev = new float2(-hu * 0.9f, hv * 0.55f);
                    for (int i = 1; i <= kinks; i++)
                    {
                        float x = math.lerp(-0.9f, 0.9f, (float)i / kinks) * hu;
                        float y = (i % 2 == 0 ? 0.55f : -0.55f) * hv * (0.6f + 0.4f * rng.NextFloat());
                        var next = new float2(x, y);
                        o.Add((prev, next));
                        prev = next;
                    }
                    break;
                }
                case ArchRegion.Storm: // whirlwind spirals
                {
                    int count = math.clamp((int)math.round(hu / math.max(hv, 1e-4f)), 1, 3);
                    float r = math.min(hv * 0.9f, hu / count * 0.9f);
                    float turns = 1.4f + density;
                    for (int s = 0; s < count; s++)
                    {
                        var c = new float2(math.lerp(-hu, hu, (s + 0.5f) / count), 0f);
                        float2 prev = c;
                        for (int i = 1; i <= 14; i++)
                        {
                            float t = i / 14f;
                            float a = t * turns * 2f * math.PI * (s % 2 == 0 ? 1f : -1f);
                            float2 next = c + new float2(math.cos(a), math.sin(a)) * r * t;
                            o.Add((prev, next));
                            prev = next;
                        }
                    }
                    break;
                }
                case ArchRegion.Crystal when form == 0: // lozenge lattice
                {
                    int cells = 1 + n;
                    float cw = hu / cells;
                    for (int i = 0; i < cells; i++)
                        Diamond(o, new float2(-hu + cw * (2 * i + 1), 0f), cw, hv * 0.8f);
                    break;
                }
                case ArchRegion.Crystal: // cut-gem facets
                {
                    float r = math.min(hu, hv) * 0.9f;
                    int rings = 1 + n / 3;
                    for (int k = 1; k <= rings; k++) Diamond(o, float2.zero, r * k / rings, r * k / rings);
                    o.Add((new float2(-r, 0f), new float2(r, 0f)));
                    o.Add((new float2(0f, -r), new float2(0f, r)));
                    if (hu > hv * 2f)
                    {
                        o.Add((new float2(-hu * 0.9f, 0f), new float2(-r, 0f)));
                        o.Add((new float2(r, 0f), new float2(hu * 0.9f, 0f)));
                    }
                    break;
                }
                case ArchRegion.Twilight when form == 0: // cloud scrolls
                {
                    int clouds = 1 + n / 3;
                    float r = math.min(hv * 0.4f, hu / clouds * 0.3f);
                    for (int s = 0; s < clouds; s++)
                    {
                        var c = new float2(math.lerp(-hu, hu, (s + 0.5f) / clouds), -hv * 0.2f);
                        Arc(o, c + new float2(-r * 1.4f, 0f), r, 0f, math.PI, 4);
                        Arc(o, c + new float2(0f, r * 0.5f), r * 1.2f, 0f, math.PI, 5);
                        Arc(o, c + new float2(r * 1.4f, 0f), r, 0f, math.PI, 4);
                        o.Add((c + new float2(-r * 2.4f, 0f), c + new float2(r * 2.4f, 0f)));
                        Arc(o, c + new float2(r * 2.4f, -r * 0.5f), r * 0.5f, math.PI * 0.5f, -math.PI, 4);
                    }
                    break;
                }
                // REQ: gear-looks.md#地區與時代的器物語彙 (Q-A30).
                case ArchRegion.Ocean when form == 0: // batik dots: staggered rows of small lozenges
                {
                    int cols = 2 + n;
                    float rx = hu / cols * 0.35f;
                    for (int j = 0; j < 2; j++)
                    {
                        for (int i = 0; i < cols - j; i++)
                            Diamond(o, new float2(-hu + hu / cols * (2 * i + 1 + j), (j == 0 ? 0.4f : -0.4f) * hv), rx, math.min(rx, hv * 0.3f));
                    }
                    break;
                }
                case ArchRegion.Ocean: // breaking waves: crests curling over a swell line
                {
                    int waves = 1 + n / 2;
                    float r = math.min(hv * 0.55f, hu / waves * 0.45f);
                    float y = -hv * 0.35f;
                    o.Add((new float2(-hu * 0.95f, y), new float2(hu * 0.95f, y)));
                    for (int s = 0; s < waves; s++)
                    {
                        var c = new float2(math.lerp(-hu, hu, (s + 0.5f) / waves), y + r);
                        Arc(o, c, r, -math.PI * 0.5f, math.PI * 0.9f, 6);
                        Arc(o, c + new float2(-r * 0.35f, 0f), r * 0.45f, math.PI * 0.9f, math.PI * 2.2f, 4);
                    }
                    break;
                }
                case ArchRegion.Gale when form == 0: // narrow-loom strip: blocks of bars, upright and across in turn, between rails
                {
                    o.Add((new float2(-hu * 0.95f, hv * 0.8f), new float2(hu * 0.95f, hv * 0.8f)));
                    o.Add((new float2(-hu * 0.95f, -hv * 0.8f), new float2(hu * 0.95f, -hv * 0.8f)));
                    int blocks = 1 + n / 2;
                    float bw = hu * 2f / blocks;
                    for (int s = 0; s < blocks; s++)
                    {
                        float x0 = -hu + bw * s + bw * 0.15f;
                        for (int i = 0; i < 3; i++)
                        {
                            float t = (i + 0.5f) / 3f;
                            if ((s & 1) == 0) o.Add((new float2(x0 + bw * 0.7f * t, -hv * 0.6f), new float2(x0 + bw * 0.7f * t, hv * 0.6f)));
                            else o.Add((new float2(x0, math.lerp(-hv * 0.6f, hv * 0.6f, t)), new float2(x0 + bw * 0.7f, math.lerp(-hv * 0.6f, hv * 0.6f, t))));
                        }
                    }
                    break;
                }
                case ArchRegion.Gale: // nested chevrons in a row
                {
                    int count = 1 + n / 2;
                    float cw = hu * 2f / count;
                    for (int s = 0; s < count; s++)
                    {
                        float cx = -hu + cw * (s + 0.5f);
                        for (int k = 0; k < 2; k++)
                        {
                            float y = (k == 0 ? 0.5f : -0.1f) * hv;
                            o.Add((new float2(cx - cw * 0.4f, y - hv * 0.4f), new float2(cx, y)));
                            o.Add((new float2(cx, y), new float2(cx + cw * 0.4f, y - hv * 0.4f)));
                        }
                    }
                    break;
                }
                case ArchRegion.Radiant when form == 0: // paisley: a teardrop whose tip curls back, a lozenge inside
                {
                    int drops = 1 + n / 3;
                    float r = math.min(hv * 0.5f, hu / drops * 0.35f);
                    for (int s = 0; s < drops; s++)
                    {
                        var c = new float2(math.lerp(-hu, hu, (s + 0.5f) / drops) - r * 0.3f, -hv * 0.15f);
                        Arc(o, c, r, math.PI * 0.25f, math.PI * 1.9f, 7);
                        float2 tip = c + new float2(r * 1.1f, r * 1.3f);
                        o.Add((c + new float2(math.cos(math.PI * 0.25f), math.sin(math.PI * 0.25f)) * r, tip));
                        o.Add((c + new float2(math.cos(math.PI * 1.9f), math.sin(math.PI * 1.9f)) * r, tip));
                        Arc(o, tip + new float2(-r * 0.25f, 0f), r * 0.25f, 0f, math.PI, 3);
                        Diamond(o, c, r * 0.3f, r * 0.3f);
                    }
                    break;
                }
                case ArchRegion.Radiant: // rosette: a ring of pointed petals round a hub
                {
                    float r = math.min(hu, hv) * 0.9f;
                    int petals = 6 + 2 * (n / 3);
                    Arc(o, float2.zero, r * 0.25f, 0f, math.PI * 2f, 6);
                    for (int i = 0; i < petals; i++)
                    {
                        float a0 = math.PI * 2f * i / petals, a1 = math.PI * 2f * (i + 1) / petals;
                        float2 p0 = new float2(math.cos(a0), math.sin(a0)) * r * 0.3f;
                        float2 p1 = new float2(math.cos(a1), math.sin(a1)) * r * 0.3f;
                        float2 tip = new float2(math.cos((a0 + a1) * 0.5f), math.sin((a0 + a1) * 0.5f)) * r;
                        o.Add((p0, tip));
                        o.Add((tip, p1));
                    }
                    break;
                }
                case ArchRegion.Metropolis when form == 0: // barcode: bars at uneven spacing, some doubled
                {
                    int bars = 4 + n * 2;
                    float step = hu * 1.8f / bars;
                    for (int i = 0; i < bars; i++)
                    {
                        float bx = -hu * 0.9f + step * (i + 0.2f + 0.3f * rng.NextFloat());
                        o.Add((new float2(bx, -hv * 0.7f), new float2(bx, hv * 0.7f)));
                        if (rng.NextUInt(3) == 0) o.Add((new float2(bx + step * 0.18f, -hv * 0.7f), new float2(bx + step * 0.18f, hv * 0.7f)));
                    }
                    break;
                }
                case ArchRegion.Metropolis: // a row of hexagons, alternately raised and lowered
                {
                    float r = math.min(hv * 0.48f, hu / (1 + n) * 0.6f);
                    int cols = math.max(1, (int)(hu * 2f / (r * 1.8f)));
                    for (int i = 0; i < cols; i++)
                    {
                        var c = new float2(-hu + r * 0.9f + i * r * 1.8f, (i & 1) == 0 ? hv * 0.25f : -hv * 0.25f);
                        for (int k = 0; k < 6; k++)
                        {
                            float a0 = math.PI / 3f * k, a1 = math.PI / 3f * (k + 1);
                            o.Add((c + new float2(math.cos(a0), math.sin(a0)) * r, c + new float2(math.cos(a1), math.sin(a1)) * r));
                        }
                    }
                    break;
                }
                default: // upturned eaves: a band whose ends curl up
                {
                    float y = -hv * 0.3f;
                    float r = math.min(hv * 0.8f, hu * 0.25f);
                    o.Add((new float2(-hu + r, y), new float2(hu - r, y)));
                    Arc(o, new float2(-hu + r, y + r), r, -math.PI * 0.5f, -math.PI, 4);
                    Arc(o, new float2(hu - r, y + r), r, -math.PI * 0.5f, 0f, 4);
                    if (n > 3) o.Add((new float2(-hu * 0.5f, y + hv * 0.35f), new float2(hu * 0.5f, y + hv * 0.35f)));
                    break;
                }
            }
        }


        private static float2 Vine(float t, float hu, float hv, float phase) =>
            new float2(t * hu * 0.9f, math.sin(phase + t * math.PI * 2f) * hv * 0.5f);


        private static void Diamond(List<(float2, float2)> o, float2 c, float rx, float ry = -1f)
        {
            if (ry < 0f) ry = rx * 0.6f;
            var n = new float2(0f, ry);
            var e = new float2(rx, 0f);
            o.Add((c - e, c + n));
            o.Add((c + n, c + e));
            o.Add((c + e, c - n));
            o.Add((c - n, c - e));
        }


        private static void Arc(List<(float2, float2)> o, float2 c, float r, float from, float to, int segs)
        {
            float2 prev = c + new float2(math.cos(from), math.sin(from)) * r;
            for (int i = 1; i <= segs; i++)
            {
                float a = math.lerp(from, to, (float)i / segs);
                float2 next = c + new float2(math.cos(a), math.sin(a)) * r;
                o.Add((prev, next));
                prev = next;
            }
        }


        // ---------------------------------------------------------------- era craft


        // REQ: gear-looks.md#地區與時代的器物語彙 (時代表) — each era's tell-tale construction detail at a joint.
        private static void EraFlourish(Kit g, float3 at, float r, float span)
        {
            Color ridge = SculptRidge(g, g.Pal.Metal, g.Pal.Edge, 0.58f);
            Color ao = SteelIndigoAo(g.Pal.Metal, 0.72f);
            switch (g.Era)
            {
                case ArchEra.Primal:
                    Lashing(g, at.y, r);
                    g.Tube(at + new float3(r * 1.1f, 0f, 0f), at + new float3(r * 1.6f, -span * 1.5f - 0.02f, 0f), r * 0.20f, r * 0.14f, 4, g.Pal.Wrap);
                    g.Ball(at + new float3(r * 1.6f, -span * 1.5f - 0.03f, 0f), r * 0.38f, g.Pal.Accent);
                    break;
                case ArchEra.Agrarian: // preserves PA-13 0.78f forged-iron collar depth with 1-step BevelSlab chamfer
                    g.BevelSlab(at - new float3(0f, 0.009f, 0f), at + new float3(0f, 0.009f, 0f),
                        r * 1.22f, r * 1.22f, new float3(0f, 0f, 1f), SteelIndigoAo(g.Pal.Metal, 0.78f, 0.20f), 0.26f);
                    g.BevelSlab(at + new float3(0f, 0.006f, 0f), at + new float3(0f, 0.011f, 0f),
                        r * 1.16f, r * 1.16f, new float3(0f, 0f, 1f), SculptRidge(g, g.Pal.Metal, g.Pal.Edge, 0.35f), 0.24f);
                    break;
                case ArchEra.Mercantile:
                    g.BevelSlab(at - new float3(0f, 0.010f, 0f), at + new float3(0f, 0.010f, 0f),
                        r * 1.30f, r * 1.30f, new float3(0f, 0f, 1f), g.Pal.Accent, 0.28f);
                    for (int k = 0; k < 2; k++)
                        g.Ball(at + new float3(0f, (k * 2 - 1) * 0.012f, r * 1.34f), r * 0.25f, ridge);
                    break;
                case ArchEra.Steampunk: // PA-22: recessed AO gear hub + beveled drum rim + 8 1-step chamfered heroic gear teeth (preserves PA-13 bright Edge teeth)
                {
                    Color toothHi = SculptRidge(g, g.Pal.Metal, g.Pal.Edge, 0.68f);
                    g.Tube(at - new float3(0f, 0.011f, 0f), at + new float3(0f, 0.011f, 0f), r * 1.48f, r * 1.48f, 10, SteelIndigoAo(g.Pal.Metal, 0.68f, 0.24f));
                    g.Tube(at - new float3(0f, 0.0095f, 0f), at + new float3(0f, 0.0095f, 0f), r * 2.24f, r * 2.24f, 12, g.Pal.Metal);
                    g.Ring(at + new float3(0f, 0.0085f, 0f), new float3(0f, 1f, 0f), r * 1.92f, 0.0045f, 10, ridge);
                    for (int k = 0; k < 8; k++)
                    {
                        float3 d = Dir(k * math.PI / 4f);
                        g.BevelSlab(at + d * (r * 2.02f), at + d * (r * 2.74f), r * 0.34f, 0.0095f, new float3(0f, 1f, 0f), toothHi, 0.28f);
                    }
                    // Pressure line running up the piece to a gauge with AO bezel.
                    g.Tube(at + new float3(r * 1.3f, 0f, r * 0.6f), at + new float3(r * 1.3f, span + 0.03f, r * 0.6f), r * 0.23f, r * 0.23f, 5, ridge);
                    g.Tube(at + new float3(r * 1.3f, span + 0.03f, r * 0.16f), at + new float3(r * 1.3f, span + 0.03f, r * 0.92f), r * 0.62f, r * 0.62f, 8, ao);
                    g.Tube(at + new float3(r * 1.3f, span + 0.03f, r * 0.28f), at + new float3(r * 1.3f, span + 0.03f, r * 1.12f), r * 0.54f, r * 0.54f, 8, g.Pal.Accent);
                    break;
                }
                case ArchEra.Future:
                    g.Tube(at - new float3(0f, 0.005f, 0f), at + new float3(0f, 0.005f, 0f), r * 1.28f, r * 1.28f, 12, g.Pal.Accent);
                    g.Tube(at + new float3(0f, span * 0.6f - 0.003f, 0f), at + new float3(0f, span * 0.6f + 0.003f, 0f), r * 1.18f, r * 1.18f, 12, g.Pal.Accent);
                    g.BevelSlab(at + new float3(0f, -span * 0.1f - 0.008f, -r * 1.2f), at + new float3(0f, span * 0.7f + 0.008f, -r * 1.2f),
                        0.0035f, r * 0.60f, new float3(0f, 0f, -1f), ridge, 0.26f);
                    break;
                case ArchEra.Wasteland:
                    g.BevelSlab(at + new float3(r * 0.6f, -span * 0.1f - 0.01f, 0f), at + new float3(r * 0.6f, span * 0.7f + 0.01f, 0f),
                        r * 0.52f, r * 1.25f, new float3(0f, 0f, 1f), g.Pal.Metal, 0.24f);
                    g.Ball(at + new float3(r * 1.1f, span * 0.6f, r * 0.6f), r * 0.24f, ridge);
                    // Rag strips tied on and left hanging.
                    g.Box(at + new float3(-r * 1.2f, -span - 0.02f, 0f), new float3(r * 0.35f, span + 0.02f, 0.0018f), g.Pal.Wrap, 0.3f, 0.15f);
                    break;
                case ArchEra.Ancient:
                    g.Tube(at - new float3(0f, 0.011f, 0f), at + new float3(0f, 0.011f, 0f), r * 1.54f, r * 1.44f, 6, g.Pal.Accent);
                    g.Tube(at - new float3(0f, 0.015f, 0f), at - new float3(0f, 0.010f, 0f), r * 1.38f, r * 1.48f, 6, ao);
                    for (int k = 0; k < 3; k++) // rune glyph ticks around the band
                    {
                        float3 d = Dir(k * 2f * math.PI / 3f + 0.3f) * r * 1.54f;
                        g.Bar(at + d + new float3(0f, 0.014f, 0f), at + d + new float3(0f, 0.032f, 0f), r * 0.14f, r * 0.09f, d, g.Pal.Accent);
                    }
                    break;
                default: // Industrial: hex bolts at the quarters with AO washer
                    g.BevelSlab(at + new float3(0f, span * 0.5f - 0.007f, 0f), at + new float3(0f, span * 0.5f + 0.007f, 0f),
                        r * 1.14f, r * 1.14f, new float3(0f, 0f, 1f), ao, 0.24f);
                    for (int k = 0; k < 4; k++)
                        g.Tube(at + Dir(k * math.PI / 2f) * r * 0.9f + new float3(0f, span * 0.5f, 0f),
                            at + Dir(k * math.PI / 2f) * r * 1.28f + new float3(0f, span * 0.5f, 0f), r * 0.30f, r * 0.30f, 6, ridge);
                    break;
            }
        }


        // ---------------------------------------------------------------- wear


        // REQ: gear-looks.md#五軸 (毀損: 裂紋) — dark forked crack lines across a plate, more with damage.
        private static void Cracks(Kit g, in Plate p)
        {
            if (g.Spec.Damage < 0.3f) return;
            int count = (int)math.floor(g.Spec.Damage * 3.5f);
            float lw = math.clamp(math.min(p.HalfU, p.HalfV) * 0.06f, 0.001f, 0.006f);
            for (int c = 0; c < count; c++)
            {
                var prev = new float2((g.Rng.NextFloat() - 0.5f) * p.HalfU * 1.4f, (g.Rng.NextFloat() > 0.5f ? 1f : -1f) * p.HalfV * 0.95f);
                for (int s = 0; s < 3; s++)
                {
                    var next = prev + new float2((g.Rng.NextFloat() - 0.5f) * p.HalfU * 0.5f, -math.sign(prev.y + 1e-5f) * p.HalfV * 0.35f);
                    g.Bar(p.At(prev) + p.N * lw * 0.3f, p.At(next) + p.N * lw * 0.3f, lw * 0.5f, lw * 0.4f, p.N, Soot);
                    prev = next;
                }
            }
        }


        // Damaged cloth: patches in the secondary colour and moth holes.
        private static void Patches(Kit g, float y0, float y1, float rx, float rz)
        {
            int patches = (int)math.floor(g.Spec.Damage * 4f);
            for (int k = 0; k < patches; k++)
            {
                float a = g.Rng.NextFloat() * math.PI * 2f;
                float y = math.lerp(y0, y1, 0.15f + 0.7f * g.Rng.NextFloat());
                var at = new float3(math.sin(a) * rx * 1.03f, y, math.cos(a) * rz * 1.03f);
                if (k % 2 == 0)
                {
                    g.Box(at, new float3(0.032f, 0.032f, 0.004f), g.Pal.Second, a);
                    g.Bar(at + new float3(-0.02f * math.cos(a), 0.03f, 0.02f * math.sin(a)), at + new float3(0.02f * math.cos(a), 0.03f, -0.02f * math.sin(a)),
                        0.002f, 0.003f, new float3(math.sin(a), 0f, math.cos(a)), g.Pal.Wrap);
                }
                else
                {
                    g.Tube(at - new float3(math.sin(a), 0f, math.cos(a)) * 0.004f, at + new float3(math.sin(a), 0f, math.cos(a)) * 0.004f,
                        0.012f + 0.01f * g.Spec.Damage, 0.012f, 6, Soot);
                }
            }
        }


        // Badly damaged hafted gear loses its head: the haft ends short.
        private static float Broken(Kit g, float len) => g.Spec.Damage > 0.85f ? len * 0.62f : len;
    }
}