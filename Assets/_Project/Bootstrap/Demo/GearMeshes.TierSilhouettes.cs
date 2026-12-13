using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public static partial class GearMeshes
    {
        /// <summary>Canonical Clash Royale saturated palette for each of the 10 elements.</summary>
        internal static (Color primary, Color highlight, Color shadow) ElementPalette(GearElement element) => element switch
        {
            GearElement.Metal   => (new Color(0.76f, 0.81f, 0.88f), new Color(0.96f, 0.98f, 1.00f), new Color(0.32f, 0.37f, 0.48f)),
            GearElement.Wood    => (new Color(0.28f, 0.72f, 0.34f), new Color(0.68f, 0.94f, 0.45f), new Color(0.14f, 0.34f, 0.22f)),
            GearElement.Water   => (new Color(0.18f, 0.62f, 0.95f), new Color(0.64f, 0.92f, 1.00f), new Color(0.10f, 0.26f, 0.52f)),
            GearElement.Fire    => (new Color(0.96f, 0.34f, 0.14f), new Color(1.00f, 0.82f, 0.26f), new Color(0.48f, 0.12f, 0.10f)),
            GearElement.Earth   => (new Color(0.76f, 0.54f, 0.26f), new Color(0.96f, 0.80f, 0.48f), new Color(0.36f, 0.24f, 0.14f)),
            GearElement.Ice     => (new Color(0.46f, 0.86f, 0.98f), new Color(0.88f, 0.98f, 1.00f), new Color(0.18f, 0.44f, 0.64f)),
            GearElement.Wind    => (new Color(0.38f, 0.88f, 0.72f), new Color(0.80f, 1.00f, 0.92f), new Color(0.16f, 0.42f, 0.40f)),
            GearElement.Thunder => (new Color(0.98f, 0.80f, 0.16f), new Color(1.00f, 0.98f, 0.68f), new Color(0.46f, 0.30f, 0.08f)),
            GearElement.Light   => (new Color(1.00f, 0.92f, 0.56f), new Color(1.00f, 1.00f, 0.90f), new Color(0.58f, 0.44f, 0.20f)),
            _                   => (new Color(0.52f, 0.24f, 0.78f), new Color(0.86f, 0.54f, 1.00f), new Color(0.18f, 0.08f, 0.30f)),
        };

        /// <summary>
        /// PA-26: Applies star-tier (1★: 2, 2★: 4, 3★: 12) Clash Royale miniature-sculpt silhouette geometry
        /// and 8-route crafting signatures across all 35 gear builders (zero extra shader pass / VRAM).
        /// </summary>
        private static void ApplyTierSculpt(Kit g)
        {
            if (g.Spec.Kind == GearKind.Accessory) return; // Accessories handle full 18-tier sculpting in BuildAccessory.

            GearLookSpec s = g.Spec;
            int v = g.V(0); // 0..1 = 1★ (2), 2..5 = 2★ (4), 6..17 = 3★ (12)
            int tier = s.Tier;

            // Compute builder-specific heroic anchor point and silhouette scale in local metres.
            (float3 anchor, float scale, bool mirrorX) = SculptAnchorFor(g);
            (Color elemCol, Color elemHi, Color elemAo) = ElementPalette(s.Element);
            Color goldHi = WarmRidgeHighlight(Color.Lerp(g.Pal.Edge, new Color(0.98f, 0.80f, 0.30f), tier == 3 ? 0.48f : 0.20f), 0.22f);
            Color steelAo = CoolSteelAo(g.Pal.Metal, 0.30f);
            Color accentHi = WarmRidgeHighlight(tier == 3 ? Color.Lerp(g.Pal.Accent, elemCol, 0.55f) : g.Pal.Accent, 0.20f);

            // 18 distinct tier-partitioned silhouettes:
            //   Tier 1 (0..1): 2 clean functional beveled silhouettes
            //   Tier 2 (2..5): 4 reinforced riveted/fluted silhouettes
            //   Tier 3 (6..17): 12 legendary Clash Royale sculptural archetypes
            switch (v)
            {
                // ---- 1★ (2 silhouettes) ----
                case 0: // 1★-A: Forged Field Collar
                    g.Ring(anchor, Up, scale * 0.62f, scale * 0.10f, 8, steelAo);
                    BevelPlate(g, anchor + Front * (scale * 0.55f), new float3(scale * 0.24f, scale * 0.16f, scale * 0.10f), g.Pal.Edge, bevel: 0.24f);
                    break;
                case 1: // 1★-B: Garrison Twin Band
                    g.Ring(anchor + Up * (scale * 0.18f), Up, scale * 0.60f, scale * 0.09f, 8, g.Pal.Metal);
                    g.Ring(anchor - Up * (scale * 0.18f), Up, scale * 0.60f, scale * 0.09f, 8, steelAo);
                    break;

                // ---- 2★ (4 silhouettes) ----
                case 2: // 2★-A: Beveled Vanguard Wings
                    for (int side = -1; side <= 1; side += 2)
                        BevelPlate(g, anchor + new float3(side * scale * 0.62f, scale * 0.10f, 0f),
                            new float3(scale * 0.38f, scale * 0.18f, scale * 0.14f), goldHi, side * 0.28f, bevel: 0.26f);
                    g.Gem(anchor + Front * (scale * 0.50f), Front, scale * 0.24f, scale * 0.14f, accentHi);
                    break;
                case 3: // 2★-B: Riveted Guildmaster Frame
                    g.Ring(anchor, Up, scale * 0.72f, scale * 0.13f, 8, goldHi);
                    for (int k = 0; k < 4; k++)
                    {
                        float a = k * math.PI * 0.5f + math.PI * 0.25f;
                        g.Ball(anchor + new float3(math.cos(a) * scale * 0.74f, 0f, math.sin(a) * scale * 0.74f), scale * 0.12f, WarmRidgeHighlight(g.Pal.Edge, 0.24f));
                    }
                    break;
                case 4: // 2★-C: Fluted Artisan Plate
                    BevelPlate(g, anchor + Front * (scale * 0.42f), new float3(scale * 0.52f, scale * 0.36f, scale * 0.14f), steelAo, bevel: 0.26f);
                    BevelPlate(g, anchor + Front * (scale * 0.54f), new float3(scale * 0.30f, scale * 0.24f, scale * 0.10f), goldHi, bevel: 0.28f);
                    break;
                case 5: // 2★-D: Crest-Bound Veteran Horns
                    g.Ring(anchor, Up, scale * 0.66f, scale * 0.11f, 8, steelAo);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float3 b = anchor + new float3(side * scale * 0.52f, 0f, 0f);
                        g.Spike(b, b + new float3(side * scale * 0.45f, scale * 0.52f, 0f), scale * 0.14f, 5, goldHi);
                    }
                    break;

                // ---- 3★ (12 legendary Clash Royale sculptural silhouettes) ----
                case 6: // 3★-01: Royal Crowned (五尖鎏金王冠＋中心切工寶石)
                    g.Ring(anchor, Up, scale * 0.82f, scale * 0.15f, 8, goldHi);
                    for (int k = 0; k < 5; k++)
                    {
                        float a = k * 2f * math.PI / 5f;
                        float3 p0 = anchor + new float3(math.sin(a) * scale * 0.80f, scale * 0.08f, math.cos(a) * scale * 0.80f);
                        g.Spike(p0, p0 + Up * (scale * (k == 0 ? 0.78f : 0.56f)), scale * 0.15f, 4, goldHi);
                    }
                    g.Gem(anchor + new float3(0f, scale * 0.22f, scale * 0.82f), Front, scale * 0.32f, scale * 0.20f, elemHi);
                    break;

                case 7: // 3★-02: Twin-Winged Seraph (三層羽翼斜切護翼＋聖光環)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        for (int f = 0; f < 3; f++)
                        {
                            float3 wp = anchor + new float3(side * scale * (0.68f + f * 0.26f), scale * (0.28f - f * 0.18f), -scale * 0.06f * f);
                            BevelPlate(g, wp, new float3(scale * (0.48f - f * 0.06f), scale * 0.14f, scale * 0.11f),
                                f == 0 ? goldHi : elemHi, side * (0.35f + f * 0.18f), bevel: 0.28f);
                        }
                    }
                    g.Ring(anchor + Up * (scale * 0.55f), Front, scale * 0.58f, scale * 0.09f, 10, elemHi);
                    break;

                case 8: // 3★-03: Serrated Fang (鋸齒龍牙背脊＋冷鋼護領)
                    g.Ring(anchor, Up, scale * 0.76f, scale * 0.14f, 8, steelAo);
                    for (int k = -2; k <= 2; k++)
                    {
                        float hMul = 1f - math.abs(k) * 0.16f;
                        float3 fb = anchor + new float3(k * scale * 0.28f, scale * 0.10f, scale * 0.42f);
                        g.Spike(fb, fb + new float3(k * scale * 0.10f, scale * 0.65f * hMul, scale * 0.20f), scale * 0.15f, 4, k == 0 ? elemHi : goldHi);
                    }
                    break;

                case 9: // 3★-04: Crystal Core (六角浮空晶簇＋四爪金座)
                    g.Ring(anchor, Up, scale * 0.72f, scale * 0.13f, 6, goldHi);
                    for (int k = 0; k < 4; k++)
                    {
                        float a = k * math.PI * 0.5f + math.PI * 0.25f;
                        float3 claw = anchor + new float3(math.cos(a) * scale * 0.66f, 0f, math.sin(a) * scale * 0.66f);
                        g.Spike(claw, anchor + new float3(math.cos(a) * scale * 0.42f, scale * 0.62f, math.sin(a) * scale * 0.42f), scale * 0.12f, 4, goldHi);
                    }
                    g.Spike(anchor, anchor + Up * (scale * 1.05f), scale * 0.36f, 6, elemHi);
                    g.Spike(anchor, anchor - Up * (scale * 0.55f), scale * 0.30f, 6, elemAo);
                    break;

                case 10: // 3★-05: Runic Halo (雙層斜交符文環＋四向符文釘)
                    g.Ring(anchor + Up * (scale * 0.20f), math.normalize(new float3(0f, 0.35f, 1f)), scale * 0.92f, scale * 0.10f, 10, elemHi);
                    g.Ring(anchor + Up * (scale * 0.20f), math.normalize(new float3(0.35f, 0.20f, 1f)), scale * 0.68f, scale * 0.08f, 8, goldHi);
                    for (int k = 0; k < 4; k++)
                    {
                        float a = k * math.PI * 0.5f;
                        g.Gem(anchor + new float3(math.cos(a) * scale * 0.90f, scale * 0.20f + math.sin(a) * scale * 0.22f, 0f), Front, scale * 0.20f, scale * 0.14f, elemCol);
                    }
                    break;

                case 11: // 3★-06: Dragon Crest (雙角龍冠＋赤瞳寶石)
                    BevelPlate(g, anchor + Front * (scale * 0.46f), new float3(scale * 0.56f, scale * 0.38f, scale * 0.24f), steelAo, bevel: 0.26f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float3 hb = anchor + new float3(side * scale * 0.48f, scale * 0.22f, scale * 0.22f);
                        float3 hm = hb + new float3(side * scale * 0.52f, scale * 0.42f, -scale * 0.14f);
                        g.Tube(hb, hm, scale * 0.16f, scale * 0.11f, 6, goldHi);
                        g.Spike(hm, hm + new float3(side * scale * 0.24f, scale * 0.58f, -scale * 0.18f), scale * 0.11f, 5, elemHi);
                        g.Gem(anchor + new float3(side * scale * 0.24f, scale * 0.10f, scale * 0.66f), Front, scale * 0.13f, scale * 0.09f, elemHi);
                    }
                    break;

                case 12: // 3★-07: Clockwork Cog (八齒蒸氣黃銅齒輪＋雙壓閥)
                    g.Tube(anchor - Front * (scale * 0.12f), anchor + Front * (scale * 0.12f), scale * 0.72f, scale * 0.72f, 8, goldHi);
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k * math.PI * 0.25f;
                        BevelPlate(g, anchor + new float3(math.cos(a) * scale * 0.82f, math.sin(a) * scale * 0.82f, 0f),
                            new float3(scale * 0.18f, scale * 0.22f, scale * 0.14f), steelAo, a, bevel: 0.24f);
                    }
                    g.Gem(anchor + Front * (scale * 0.16f), Front, scale * 0.28f, scale * 0.16f, elemHi);
                    break;

                case 13: // 3★-08: Crescent Moon (弧月雕刃＋懸浮星鑽)
                    for (int k = 0; k < 6; k++)
                    {
                        float a0 = math.lerp(-2.1f, 2.1f, k / 6f);
                        float a1 = math.lerp(-2.1f, 2.1f, (k + 1) / 6f);
                        float r0 = scale * (0.16f * math.cos(a0 * 0.45f) + 0.05f);
                        float r1 = scale * (0.16f * math.cos(a1 * 0.45f) + 0.05f);
                        g.Tube(anchor + new float3(math.sin(a0) * scale * 0.85f, -math.cos(a0) * scale * 0.85f + scale * 0.40f, 0f),
                               anchor + new float3(math.sin(a1) * scale * 0.85f, -math.cos(a1) * scale * 0.85f + scale * 0.40f, 0f),
                               r0, r1, 6, goldHi);
                    }
                    g.Gem(anchor + Up * (scale * 0.52f), Front, scale * 0.28f, scale * 0.22f, elemHi);
                    break;

                case 14: // 3★-09: Sunburst Paladin (八芒烈陽徽章＋穹頂核心)
                    g.Ellipsoid(anchor + Front * (scale * 0.24f), new float3(scale * 0.42f, scale * 0.42f, scale * 0.26f), elemHi);
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k * math.PI * 0.25f;
                        float ray = (k % 2 == 0) ? 1.02f : 0.74f;
                        g.Spike(anchor + Front * (scale * 0.14f),
                            anchor + new float3(math.cos(a) * scale * ray, math.sin(a) * scale * ray, scale * 0.14f),
                            scale * 0.15f, 4, k % 2 == 0 ? goldHi : elemCol);
                    }
                    break;

                case 15: // 3★-10: Abyssal Spike (深淵三連棘刺＋暗鋼鎖環)
                    g.Ring(anchor, Up, scale * 0.78f, scale * 0.14f, 8, elemAo);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float3 sb = anchor + new float3(side * scale * 0.62f, 0f, 0f);
                        g.Spike(sb, sb + new float3(side * scale * 0.62f, scale * 0.72f, -scale * 0.12f), scale * 0.18f, 4, steelAo);
                        g.Spike(sb, sb + new float3(side * scale * 0.54f, -scale * 0.45f, scale * 0.10f), scale * 0.13f, 4, elemCol);
                    }
                    g.Gem(anchor + Front * (scale * 0.56f), Front, scale * 0.26f, scale * 0.18f, elemHi);
                    break;

                case 16: // 3★-11: Lotus Blossom (六瓣立體蓮華冠＋輝光花蕊)
                    for (int k = 0; k < 6; k++)
                    {
                        float a = k * math.PI / 3f;
                        float3 pc = anchor + new float3(math.cos(a) * scale * 0.58f, scale * 0.20f, math.sin(a) * scale * 0.58f);
                        BevelPlate(g, pc, new float3(scale * 0.28f, scale * 0.42f, scale * 0.12f), k % 2 == 0 ? elemHi : goldHi, a, bevel: 0.28f);
                    }
                    g.Ball(anchor + Up * (scale * 0.34f), scale * 0.26f, WarmRidgeHighlight(elemHi, 0.22f));
                    break;

                default: // 3★-12 (case 17): Astral Astrolabe (雙軌星盤天儀＋極軸星針)
                    g.Ring(anchor + Up * (scale * 0.25f), Up, scale * 0.88f, scale * 0.09f, 10, goldHi);
                    g.Ring(anchor + Up * (scale * 0.25f), Front, scale * 0.74f, scale * 0.08f, 10, elemHi);
                    g.Tube(anchor - Up * (scale * 0.45f), anchor + Up * (scale * 0.98f), scale * 0.07f, scale * 0.05f, 6, goldHi);
                    g.Gem(anchor + Up * (scale * 0.25f), Front, scale * 0.26f, scale * 0.26f, elemCol);
                    break;
            }

            // Apply subtle crafting-route surface signature (evenly distributed across all 8 routes).
            ApplyCraftRouteSignature(g, anchor, scale, mirrorX);
        }

        private static (float3 anchor, float scale, bool mirrorX) SculptAnchorFor(Kit g)
        {
            float L = g.Len;
            return g.Spec.Kind switch
            {
                GearKind.Dagger or GearKind.FistKatar or GearKind.ThrowingBlade => (new float3(0f, L * 0.24f, 0f), 0.042f, false),
                GearKind.Sword or GearKind.Axe or GearKind.Mace or GearKind.Sickle or GearKind.Flail => (new float3(0f, L * 0.22f, 0f), 0.055f, false),
                GearKind.Greatsword or GearKind.GreataxeHammer or GearKind.Spear or GearKind.Twinblade or GearKind.Scythe or GearKind.WarBanner => (new float3(0f, L * 0.30f, 0f), 0.072f, false),
                GearKind.Wand or GearKind.MagicStaff => (new float3(0f, L * 0.76f, 0f), 0.068f, false),
                GearKind.Longbow or GearKind.RepeaterBow or GearKind.HandCrossbow or GearKind.HeavyCrossbow or GearKind.HarpoonGun or GearKind.Blowgun => (new float3(0f, L * 0.14f, 0.04f), 0.052f, false),
                GearKind.Javelin or GearKind.Boomerang or GearKind.Sling => (new float3(0f, L * 0.35f, 0f), 0.048f, false),
                GearKind.Shield or GearKind.SpikedShield or GearKind.MirrorShield or GearKind.Pavise => (new float3(0f, 0.04f, 0.06f), 0.088f, false),
                GearKind.Grimoire => (new float3(0f, 0.02f, 0.045f), 0.052f, false),
                GearKind.Headwear => (new float3(0f, 0.15f, 0.02f), 0.058f, false),
                GearKind.Gloves => (new float3(0f, 0.02f, 0.042f), 0.036f, false),
                GearKind.Upper => (new float3(0f, 0.10f, 0.13f), 0.076f, true),
                GearKind.Lower => (new float3(0f, 0.06f, 0.11f), 0.064f, true),
                _ => (new float3(0f, 0.05f, 0f), 0.045f, false),
            };
        }

        private static void ApplyCraftRouteSignature(Kit g, float3 anchor, float scale, bool mirrorX)
        {
            (Color elemCol, Color elemHi, _) = ElementPalette(g.Spec.Element);
            Color brass = WarmRidgeHighlight(new Color(0.86f, 0.66f, 0.24f), 0.18f);
            float3 sigPos = anchor - Up * (scale * 0.52f);

            switch (g.Spec.CraftRoute)
            {
                case GearCraftRoute.Smelt: // Molten-cast beveled ingot collar
                    BevelPlate(g, sigPos, new float3(scale * 0.44f, scale * 0.16f, scale * 0.18f), WarmRidgeHighlight(g.Pal.Metal, 0.20f), bevel: 0.26f);
                    break;
                case GearCraftRoute.Smith: // Twin hammered forge rivets
                    for (int side = -1; side <= 1; side += 2)
                        g.Ball(sigPos + new float3(side * scale * 0.36f, 0f, scale * 0.22f), scale * 0.11f, g.Pal.Edge);
                    break;
                case GearCraftRoute.Carpentry: // Carved layered wood collar
                    g.Tube(sigPos - Up * (scale * 0.10f), sigPos + Up * (scale * 0.10f), scale * 0.42f, scale * 0.36f, 6, g.Pal.Second);
                    break;
                case GearCraftRoute.Weave: // Braided cord cross-ring
                    g.Ring(sigPos, Up, scale * 0.44f, scale * 0.08f, 8, g.Pal.Wrap);
                    break;
                case GearCraftRoute.Tailor: // Gold-piped fabric trim tab
                    BevelPlate(g, sigPos + Front * (scale * 0.16f), new float3(scale * 0.26f, scale * 0.30f, scale * 0.08f), g.Pal.Main, bevel: 0.22f);
                    break;
                case GearCraftRoute.Jewelcraft: // Prong-set faceted jewel
                    g.Gem(sigPos + Front * (scale * 0.24f), Front, scale * 0.20f, scale * 0.14f, elemHi);
                    break;
                case GearCraftRoute.Dye: // Two-tone lacquered enamel ring
                    g.Ring(sigPos, Up, scale * 0.46f, scale * 0.09f, 8, Color.Lerp(g.Pal.Accent, elemCol, 0.45f));
                    break;
                default: // Enchant: twin floating arcane diamond motes
                    for (int side = -1; side <= 1; side += 2)
                        g.Gem(anchor + new float3(side * scale * (mirrorX ? 1.15f : 0.95f), scale * 0.45f, 0f), Front, scale * 0.16f, scale * 0.16f, brass);
                    break;
            }
        }
    }
}
