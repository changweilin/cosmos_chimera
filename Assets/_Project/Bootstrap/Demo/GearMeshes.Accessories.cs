using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public static partial class GearMeshes
    {
        /// <summary>
        /// PA-26 rev 2: Clash Royale miniature-sculpt procedural accessory builder.
        /// Supports 8 authentic jewelry silhouettes (Ring, Bracelet, Necklace, Earring, Hairpin, Pendant, Brooch, AnkletChime)
        /// × 10 elemental real gemstones (1-to-1 cut &amp; color mapping) × 18 star-tier settings (1★: 2, 2★: 4, 3★: 12) × 8 crafting routes.
        ///
        /// 10-Element → 10-Gemstone Mapping:
        ///   Metal   → Pyrite / Platinum (黃鐵礦／鉑金方鑽, Step Emerald-Cut Octagon)
        ///   Wood    → Emerald           (祖母綠, Rectangular Step Cut)
        ///   Water   → Sapphire          (藍寶石, Teardrop Pear Cut)
        ///   Fire    → Ruby              (紅寶石, Marquise Flame Cut)
        ///   Earth   → Citrine / Amber   (黃水晶／琥珀, Hexagonal Cushion Cut)
        ///   Ice     → Aquamarine        (海藍寶, Radiant Brilliant Cut)
        ///   Wind    → Peridot           (橄欖石, Kite / Rhombus Cut)
        ///   Thunder → Imperial Topaz    (帝王拓帕石, Trillion Triangle Cut)
        ///   Light   → White Diamond     (白鑽石, Round Brilliant Crown Cut)
        ///   Shadow  → Amethyst          (紫水晶, Elongated Coffin / Oval Facet Cut)
        /// </summary>
        private static void BuildAccessory(Kit g)
        {
            GearLookSpec s = g.Spec;
            float size = g.Len * 0.56f;
            (Color gemBody, Color gemTable, Color gemDeep) = ElementGemPalette(s.Element);
            Color metalHi = WarmRidgeHighlight(g.Pal.Metal, 0.22f);
            Color metalAo = CoolSteelAo(g.Pal.Metal, 0.26f);
            Color goldHi = WarmRidgeHighlight(Color.Lerp(g.Pal.Edge, new Color(0.98f, 0.80f, 0.30f), s.Tier == 3 ? 0.62f : 0.30f), 0.22f);

            float3 corePos;
            float coreScale;

            // 1. Authentic jewelry silhouette by AccessoryForm (8 distinct types).
            switch (s.AccessoryForm)
            {
                case AccessoryForm.Ring: // 戒指：圓潤戒圈＋收窄戒肩＋立體爪鑲戒台
                    g.Ring(float3.zero, Up, size * 0.44f, size * 0.085f, 14, metalHi);
                    // Sculpted tapered cathedral shoulders rising into the gallery basket
                    for (int side = -1; side <= 1; side += 2)
                        g.Tube(new float3(side * size * 0.36f, 0f, size * 0.26f),
                               new float3(side * size * 0.16f, size * 0.04f, size * 0.46f),
                               size * 0.075f, size * 0.055f, 6, goldHi);
                    g.Tube(new float3(0f, 0f, size * 0.42f), new float3(0f, 0f, size * 0.52f), size * 0.18f, size * 0.24f, 8, goldHi);
                    corePos = new float3(0f, 0f, size * 0.56f);
                    coreScale = size * 0.34f;
                    break;

                case AccessoryForm.Bracelet: // 手環：優雅開口圓弧鐲身＋雙滾珠邊緣＋中央寶石主托
                    g.Ring(float3.zero, Up, size * 0.56f, size * 0.085f, 14, metalHi, -2.55f, 2.55f);
                    g.Ring(new float3(0f, size * 0.095f, 0f), Up, size * 0.57f, size * 0.036f, 14, goldHi, -2.55f, 2.55f);
                    g.Ring(new float3(0f, -size * 0.095f, 0f), Up, size * 0.57f, size * 0.036f, 14, goldHi, -2.55f, 2.55f);
                    // Rounded finial knobs at the open cuff tips
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float a = side * 2.55f;
                        g.Ball(new float3(math.sin(a) * size * 0.56f, 0f, math.cos(a) * size * 0.56f), size * 0.095f, goldHi);
                    }
                    corePos = new float3(0f, 0f, size * 0.62f);
                    coreScale = size * 0.36f;
                    break;

                case AccessoryForm.Necklace: // 項鍊：細緻鏈環頸弧＋V形墜扣＋主寶石墜飾
                    g.Ring(new float3(0f, size * 0.26f, 0f), Front, size * 0.62f, size * 0.042f, 16, goldHi);
                    // Bail connector loop joining chain to pendant
                    g.Tube(new float3(0f, -size * 0.34f, 0f), new float3(0f, -size * 0.46f, size * 0.03f), size * 0.045f, size * 0.065f, 6, goldHi);
                    for (int k = -2; k <= 2; k++)
                    {
                        if (k == 0) continue;
                        float a = k * 0.34f;
                        g.Ball(new float3(math.sin(a) * size * 0.62f, size * 0.26f - math.cos(a) * size * 0.62f, 0f),
                               size * 0.055f, k % 2 == 0 ? metalHi : gemTable);
                    }
                    corePos = new float3(0f, -size * 0.52f, size * 0.05f);
                    coreScale = size * 0.42f;
                    break;

                case AccessoryForm.Earring: // 耳環：經典魚鉤耳針＋小金珠＋垂墜寶石吊墜
                    g.Ring(new float3(0f, size * 0.50f, 0f), new float3(1f, 0f, 0f), size * 0.16f, size * 0.032f, 10, goldHi, 0.3f, math.PI * 1.45f);
                    g.Ball(new float3(0f, size * 0.30f, 0f), size * 0.062f, goldHi);
                    g.Tube(new float3(0f, size * 0.26f, 0f), new float3(0f, size * 0.08f, 0f), size * 0.028f, size * 0.035f, 6, metalHi);
                    g.Ball(new float3(0f, -size * 0.48f, 0f), size * 0.072f, gemTable);
                    corePos = new float3(0f, -size * 0.14f, size * 0.03f);
                    coreScale = size * 0.36f;
                    break;

                case AccessoryForm.Hairpin: // 髮簪：流線尖簪身＋花瓣托座＋主寶石簪頭
                    g.Tube(new float3(-size * 0.72f, -size * 0.22f, 0f), new float3(size * 0.28f, size * 0.14f, 0f), size * 0.022f, size * 0.052f, 8, metalHi);
                    g.Ring(new float3(size * 0.32f, size * 0.16f, 0f), Front, size * 0.24f, size * 0.045f, 10, goldHi);
                    for (int k = -1; k <= 1; k++)
                    {
                        float ang = k * 0.52f;
                        g.Spike(new float3(size * 0.32f, size * 0.16f, -size * 0.02f),
                                new float3(size * 0.32f + math.cos(ang) * size * 0.46f, size * 0.16f + math.sin(ang) * size * 0.46f, -size * 0.02f),
                                size * 0.085f, 5, goldHi);
                    }
                    corePos = new float3(size * 0.34f, size * 0.16f, size * 0.06f);
                    coreScale = size * 0.36f;
                    break;

                case AccessoryForm.Brooch: // 胸針：優雅橢圓雕花底框＋背面別針＋立體鑲嵌寶石
                    g.Ring(float3.zero, Front, size * 0.50f, size * 0.075f, 12, goldHi);
                    g.Tube(new float3(0f, 0f, -size * 0.06f), new float3(0f, 0f, size * 0.04f), size * 0.46f, size * 0.44f, 12, metalAo);
                    g.Tube(new float3(-size * 0.52f, 0f, -size * 0.10f), new float3(size * 0.52f, 0f, -size * 0.10f), size * 0.026f, size * 0.026f, 6, metalHi);
                    corePos = new float3(0f, 0f, size * 0.10f);
                    coreScale = size * 0.42f;
                    break;

                case AccessoryForm.AnkletChime: // 腳環／腰佩鈴飾：圓潤細環＋三枚圓弧金鈴＋主寶石扣
                    g.Ring(new float3(0f, size * 0.16f, 0f), Up, size * 0.50f, size * 0.055f, 14, goldHi);
                    for (int k = -1; k <= 1; k++)
                    {
                        float3 bp = new float3(k * size * 0.30f, -size * 0.04f, size * 0.40f * (1f - math.abs(k) * 0.22f));
                        g.Tube(bp + Up * (size * 0.14f), bp - Up * (size * 0.10f), size * 0.045f, size * 0.12f, 8, goldHi);
                        g.Ball(bp - Up * (size * 0.13f), size * 0.055f, gemTable);
                    }
                    corePos = new float3(0f, size * 0.16f, size * 0.54f);
                    coreScale = size * 0.32f;
                    break;

                default: // AccessoryForm.Pendant (吊墜／護身符)：精緻掛環＋淚滴金框＋主寶石＋絲質流蘇
                    g.Ring(new float3(0f, size * 0.44f, 0f), Front, size * 0.16f, size * 0.042f, 10, goldHi);
                    g.Ring(new float3(0f, -size * 0.04f, 0f), Front, size * 0.42f, size * 0.065f, 12, goldHi);
                    g.Tube(new float3(0f, -size * 0.48f, 0f), new float3(0f, -size * 0.84f, 0f), size * 0.055f, size * 0.14f, 8, g.Pal.Main);
                    corePos = new float3(0f, -size * 0.04f, size * 0.06f);
                    coreScale = size * 0.40f;
                    break;
            }

            // 2. Ten-element → Ten-gemstone faceted centerpiece + claw/prong setting.
            BuildElementGemstone(g, corePos, coreScale, s.Element, goldHi);

            // 3. Star-tier setting & framing (1★: 2, 2★: 4, 3★: 12 = 18 distinct silhouettes).
            int v = g.V(0);
            BuildAccessoryTierSetting(g, corePos, coreScale, v, goldHi, metalAo, gemBody, gemTable);

            // 4. Crafting route surface signature (8 routes evenly distributed).
            ApplyCraftRouteSignature(g, corePos, coreScale * 0.82f, mirrorX: false);
        }

        /// <summary>
        /// Authentic 10-element gemstone color palettes (Body, Bright Table Specular, Deep Pavilion).
        /// </summary>
        private static (Color body, Color table, Color deep) ElementGemPalette(GearElement e)
        {
            switch (e)
            {
                case GearElement.Metal:   return (new Color(0.84f, 0.86f, 0.90f), new Color(0.98f, 0.98f, 1.00f), new Color(0.46f, 0.50f, 0.58f)); // Pyrite / Platinum
                case GearElement.Wood:    return (new Color(0.08f, 0.66f, 0.34f), new Color(0.46f, 0.95f, 0.64f), new Color(0.03f, 0.34f, 0.16f)); // Emerald
                case GearElement.Water:   return (new Color(0.10f, 0.36f, 0.86f), new Color(0.50f, 0.78f, 1.00f), new Color(0.04f, 0.16f, 0.48f)); // Sapphire
                case GearElement.Fire:    return (new Color(0.86f, 0.10f, 0.22f), new Color(1.00f, 0.52f, 0.58f), new Color(0.46f, 0.03f, 0.10f)); // Ruby
                case GearElement.Earth:   return (new Color(0.92f, 0.62f, 0.12f), new Color(1.00f, 0.88f, 0.48f), new Color(0.54f, 0.30f, 0.04f)); // Citrine / Amber
                case GearElement.Ice:     return (new Color(0.32f, 0.84f, 0.94f), new Color(0.80f, 0.98f, 1.00f), new Color(0.12f, 0.48f, 0.62f)); // Aquamarine
                case GearElement.Wind:    return (new Color(0.54f, 0.86f, 0.18f), new Color(0.84f, 1.00f, 0.56f), new Color(0.24f, 0.48f, 0.06f)); // Peridot
                case GearElement.Thunder: return (new Color(0.98f, 0.74f, 0.10f), new Color(1.00f, 0.96f, 0.62f), new Color(0.62f, 0.38f, 0.02f)); // Imperial Topaz
                case GearElement.Light:   return (new Color(0.92f, 0.96f, 1.00f), new Color(1.00f, 1.00f, 1.00f), new Color(0.68f, 0.76f, 0.88f)); // White Diamond
                default:                  return (new Color(0.56f, 0.22f, 0.84f), new Color(0.84f, 0.62f, 1.00f), new Color(0.26f, 0.08f, 0.44f)); // Amethyst
            }
        }

        /// <summary>
        /// Builds a real-world faceted gemstone + metal prongs matched 1-to-1 to each of the 10 elements.
        /// </summary>
        private static void BuildElementGemstone(Kit g, float3 c, float r, GearElement element, Color prongCol)
        {
            (Color body, Color table, Color deep) = ElementGemPalette(element);
            switch (element)
            {
                case GearElement.Metal: // 黃鐵礦／鉑金方鑽：八角階梯祖母綠切工 (Step Emerald-Cut Octagon)
                    g.Tube(c - Front * (r * 0.22f), c + Front * (r * 0.16f), r * 0.62f, r * 0.72f, 8, deep);
                    g.Tube(c + Front * (r * 0.16f), c + Front * (r * 0.36f), r * 0.72f, r * 0.48f, 8, body);
                    g.Tube(c + Front * (r * 0.36f), c + Front * (r * 0.42f), r * 0.48f, r * 0.46f, 8, table);
                    AddProngs(g, c, r * 0.74f, 4, math.PI * 0.25f, r * 0.11f, prongCol);
                    break;

                case GearElement.Wood: // 祖母綠：長方形階梯切工 (Rectangular Step-Cut Emerald)
                    BevelPlate(g, c + Front * (r * 0.06f), new float3(r * 0.56f, r * 0.78f, r * 0.24f), deep, bevel: 0.24f);
                    BevelPlate(g, c + Front * (r * 0.22f), new float3(r * 0.46f, r * 0.64f, r * 0.18f), body, bevel: 0.26f);
                    BevelPlate(g, c + Front * (r * 0.34f), new float3(r * 0.30f, r * 0.44f, r * 0.10f), table, bevel: 0.22f);
                    for (int sx = -1; sx <= 1; sx += 2)
                        for (int sy = -1; sy <= 1; sy += 2)
                            g.Ball(c + new float3(sx * r * 0.54f, sy * r * 0.74f, r * 0.26f), r * 0.10f, prongCol);
                    break;

                case GearElement.Water: // 藍寶石：淚滴水滴切工 (Teardrop Pear-Cut Sapphire)
                    g.Gem(c - Up * (r * 0.18f) + Front * (r * 0.08f), Front, r * 0.56f, r * 0.38f, body);
                    g.Spike(c - Up * (r * 0.08f) + Front * (r * 0.10f), c + Up * (r * 0.82f) + Front * (r * 0.06f), r * 0.48f, 6, body);
                    g.Spike(c - Up * (r * 0.04f) + Front * (r * 0.26f), c + Up * (r * 0.66f) + Front * (r * 0.22f), r * 0.28f, 6, table);
                    g.Ball(c + Up * (r * 0.84f) + Front * (r * 0.12f), r * 0.10f, prongCol);
                    for (int sx = -1; sx <= 1; sx += 2)
                        g.Ball(c + new float3(sx * r * 0.50f, -r * 0.44f, r * 0.22f), r * 0.10f, prongCol);
                    break;

                case GearElement.Fire: // 紅寶石：馬眼形尖舟切工 (Marquise Flame-Cut Ruby)
                    g.Spike(c + Front * (r * 0.08f), c + Up * (r * 0.88f) + Front * (r * 0.06f), r * 0.48f, 6, body);
                    g.Spike(c + Front * (r * 0.08f), c - Up * (r * 0.88f) + Front * (r * 0.06f), r * 0.48f, 6, deep);
                    g.Gem(c + Front * (r * 0.20f), Front, r * 0.38f, r * 0.26f, table);
                    g.Ball(c + Up * (r * 0.88f) + Front * (r * 0.12f), r * 0.10f, prongCol);
                    g.Ball(c - Up * (r * 0.88f) + Front * (r * 0.12f), r * 0.10f, prongCol);
                    break;

                case GearElement.Earth: // 黃水晶／琥珀：六角枕形切工 (Hexagonal Cushion-Cut Citrine)
                    g.Tube(c - Front * (r * 0.20f), c + Front * (r * 0.14f), r * 0.64f, r * 0.76f, 6, deep);
                    g.Tube(c + Front * (r * 0.14f), c + Front * (r * 0.36f), r * 0.76f, r * 0.50f, 6, body);
                    g.Tube(c + Front * (r * 0.36f), c + Front * (r * 0.42f), r * 0.50f, r * 0.46f, 6, table);
                    AddProngs(g, c, r * 0.78f, 6, 0f, r * 0.095f, prongCol);
                    break;

                case GearElement.Ice: // 海藍寶：八角雷迪恩明亮切工 (Radiant Brilliant-Cut Aquamarine)
                    g.Gem(c + Front * (r * 0.10f), Front, r * 0.74f, r * 0.44f, body);
                    g.Tube(c + Front * (r * 0.22f), c + Front * (r * 0.42f), r * 0.58f, r * 0.38f, 8, table);
                    AddProngs(g, c, r * 0.76f, 4, math.PI * 0.25f, r * 0.105f, prongCol);
                    break;

                case GearElement.Wind: // 橄欖石：風箏菱形切工 (Kite / Rhombus-Cut Peridot)
                    g.Spike(c + Up * (r * 0.12f) + Front * (r * 0.08f), c + Up * (r * 0.86f) + Front * (r * 0.06f), r * 0.54f, 4, table);
                    g.Spike(c + Up * (r * 0.12f) + Front * (r * 0.08f), c - Up * (r * 0.86f) + Front * (r * 0.06f), r * 0.54f, 4, body);
                    g.Gem(c + Up * (r * 0.12f) + Front * (r * 0.22f), Front, r * 0.34f, r * 0.22f, table);
                    AddProngs(g, c + Up * (r * 0.06f), r * 0.78f, 4, 0f, r * 0.095f, prongCol);
                    break;

                case GearElement.Thunder: // 帝王拓帕石：三角億萬切工 (Trillion Triangle-Cut Imperial Topaz)
                    g.Tube(c - Front * (r * 0.18f), c + Front * (r * 0.16f), r * 0.62f, r * 0.80f, 3, deep);
                    g.Tube(c + Front * (r * 0.16f), c + Front * (r * 0.38f), r * 0.80f, r * 0.46f, 3, body);
                    g.Tube(c + Front * (r * 0.38f), c + Front * (r * 0.44f), r * 0.46f, r * 0.42f, 3, table);
                    AddProngs(g, c, r * 0.82f, 3, math.PI * 0.5f, r * 0.11f, prongCol);
                    break;

                case GearElement.Light: // 白鑽石：經典圓形明亮式冠切 (Round Brilliant-Cut White Diamond)
                    g.Tube(c - Front * (r * 0.28f), c + Front * (r * 0.12f), r * 0.12f, r * 0.76f, 12, deep);
                    g.Tube(c + Front * (r * 0.12f), c + Front * (r * 0.38f), r * 0.76f, r * 0.46f, 12, body);
                    g.Tube(c + Front * (r * 0.38f), c + Front * (r * 0.45f), r * 0.46f, r * 0.44f, 12, table);
                    AddProngs(g, c, r * 0.78f, 6, 0f, r * 0.095f, prongCol);
                    break;

                default: // Shadow: 紫水晶：修長棺形／橢圓切面 (Elongated Coffin / Oval-Cut Amethyst)
                    BevelPlate(g, c + Front * (r * 0.06f), new float3(r * 0.46f, r * 0.82f, r * 0.24f), deep, bevel: 0.30f);
                    BevelPlate(g, c + Front * (r * 0.22f), new float3(r * 0.38f, r * 0.68f, r * 0.18f), body, bevel: 0.30f);
                    BevelPlate(g, c + Front * (r * 0.34f), new float3(r * 0.24f, r * 0.44f, r * 0.10f), table, bevel: 0.26f);
                    AddProngs(g, c, r * 0.76f, 6, math.PI / 6f, r * 0.09f, prongCol);
                    break;
            }
        }

        private static void AddProngs(Kit g, float3 c, float radius, int count, float phase, float tipR, Color col)
        {
            for (int k = 0; k < count; k++)
            {
                float a = phase + k * (math.PI * 2f / count);
                float3 baseP = c + new float3(math.cos(a) * radius * 0.92f, math.sin(a) * radius * 0.92f, -tipR * 0.8f);
                float3 tipP = c + new float3(math.cos(a) * radius * 0.86f, math.sin(a) * radius * 0.86f, tipR * 2.4f);
                g.Tube(baseP, tipP, tipR * 0.78f, tipR * 0.68f, 5, col);
                g.Ball(tipP, tipR * 0.85f, col);
            }
        }

        private static void BuildAccessoryTierSetting(Kit g, float3 c, float r, int v, Color goldHi, Color metalAo, Color elemCol, Color elemHi)
        {
            switch (v)
            {
                // 1★ (2 settings)
                case 0: g.Ring(c, Front, r * 0.84f, r * 0.09f, 10, metalAo); break;
                case 1: BevelPlate(g, c - Front * (r * 0.16f), new float3(r * 0.72f, r * 0.72f, r * 0.12f), metalAo, bevel: 0.26f); break;

                // 2★ (4 settings)
                case 2: g.Ring(c, Front, r * 0.92f, r * 0.11f, 10, goldHi); break;
                case 3:
                    for (int k = 0; k < 4; k++)
                    {
                        float a = k * math.PI * 0.5f + math.PI * 0.25f;
                        g.Ball(c + new float3(math.cos(a) * r * 0.90f, math.sin(a) * r * 0.90f, 0f), r * 0.14f, goldHi);
                    }
                    break;
                case 4:
                    for (int side = -1; side <= 1; side += 2)
                        BevelPlate(g, c + new float3(side * r * 0.90f, 0f, 0f), new float3(r * 0.26f, r * 0.50f, r * 0.11f), goldHi, side * 0.22f, bevel: 0.26f);
                    break;
                case 5:
                    g.Ring(c, Front, r * 0.94f, r * 0.10f, 8, goldHi);
                    g.Ball(c + Up * (r * 0.96f), r * 0.16f, elemHi);
                    break;

                // 3★ (12 legendary settings)
                case 6: // Royal Crown
                    g.Ring(c, Front, r * 0.98f, r * 0.12f, 10, goldHi);
                    for (int k = -1; k <= 1; k++)
                        g.Spike(c + new float3(k * r * 0.34f, r * 0.84f, 0f), c + new float3(k * r * 0.42f, r * (k == 0 ? 1.44f : 1.20f), 0f), r * 0.14f, 4, goldHi);
                    break;
                case 7: // Twin Wings
                    for (int side = -1; side <= 1; side += 2)
                        for (int f = 0; f < 2; f++)
                            BevelPlate(g, c + new float3(side * r * (0.98f + f * 0.28f), r * (0.16f - f * 0.20f), 0f),
                                new float3(r * 0.44f, r * 0.16f, r * 0.10f), f == 0 ? goldHi : elemHi, side * (0.35f + f * 0.22f), bevel: 0.28f);
                    break;
                case 8: // Hex Halo
                    g.Ring(c, Front, r * 1.06f, r * 0.10f, 6, goldHi);
                    g.Ring(c, Front, r * 1.24f, r * 0.07f, 6, elemHi);
                    break;
                case 9: // Four-Prong Cathedral
                    for (int k = 0; k < 4; k++)
                    {
                        float a = k * math.PI * 0.5f;
                        g.Spike(c + new float3(math.cos(a) * r * 0.86f, math.sin(a) * r * 0.86f, 0f),
                                c + new float3(math.cos(a) * r * 1.34f, math.sin(a) * r * 1.34f, 0f), r * 0.15f, 4, goldHi);
                    }
                    break;
                case 10: // Orbiting Twins
                    g.Ring(c, math.normalize(new float3(0.4f, 0.2f, 1f)), r * 1.14f, r * 0.08f, 12, elemHi);
                    g.Ring(c, math.normalize(new float3(-0.4f, 0.2f, 1f)), r * 1.14f, r * 0.08f, 12, goldHi);
                    break;
                case 11: // Dragon Horns
                    for (int side = -1; side <= 1; side += 2)
                        g.Spike(c + new float3(side * r * 0.72f, r * 0.42f, 0f), c + new float3(side * r * 1.22f, r * 1.24f, 0f), r * 0.16f, 5, goldHi);
                    g.Ring(c, Front, r * 0.94f, r * 0.10f, 10, metalAo);
                    break;
                case 12: // Clockwork Bezel
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k * math.PI * 0.25f;
                        BevelPlate(g, c + new float3(math.cos(a) * r * 1.02f, math.sin(a) * r * 1.02f, 0f),
                            new float3(r * 0.18f, r * 0.22f, r * 0.11f), k % 2 == 0 ? goldHi : metalAo, a, bevel: 0.24f);
                    }
                    break;
                case 13: // Crescent Cradle
                    for (int k = 0; k < 6; k++)
                    {
                        float a0 = math.lerp(-1.9f, 1.9f, k / 6f), a1 = math.lerp(-1.9f, 1.9f, (k + 1) / 6f);
                        g.Tube(c + new float3(math.sin(a0) * r * 1.04f, -math.cos(a0) * r * 1.04f, 0f),
                               c + new float3(math.sin(a1) * r * 1.04f, -math.cos(a1) * r * 1.04f, 0f), r * 0.12f, r * 0.12f, 6, goldHi);
                    }
                    break;
                case 14: // Sunburst Wreath
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k * math.PI * 0.25f;
                        g.Spike(c + new float3(math.cos(a) * r * 0.82f, math.sin(a) * r * 0.82f, 0f),
                                c + new float3(math.cos(a) * r * 1.28f, math.sin(a) * r * 1.28f, 0f), r * 0.12f, 4, k % 2 == 0 ? goldHi : elemCol);
                    }
                    break;
                case 15: // Triple Crystal Drops
                    for (int k = -1; k <= 1; k++)
                        g.Gem(c + new float3(k * r * 0.50f, -r * (1.10f - math.abs(k) * 0.18f), 0f), Front, r * 0.20f, r * 0.14f, elemHi);
                    g.Ring(c, Front, r * 0.94f, r * 0.10f, 10, goldHi);
                    break;
                case 16: // Lotus Petal Frame
                    for (int k = 0; k < 6; k++)
                    {
                        float a = k * math.PI / 3f;
                        BevelPlate(g, c + new float3(math.cos(a) * r * 1.00f, math.sin(a) * r * 1.00f, 0f),
                            new float3(r * 0.26f, r * 0.38f, r * 0.10f), k % 2 == 0 ? elemHi : goldHi, a, bevel: 0.28f);
                    }
                    break;
                default: // case 17: Astral Ring & Polar Pins
                    g.Ring(c, Front, r * 1.10f, r * 0.09f, 12, goldHi);
                    g.Spike(c + Up * (r * 0.85f), c + Up * (r * 1.46f), r * 0.13f, 4, elemHi);
                    g.Spike(c - Up * (r * 0.85f), c - Up * (r * 1.46f), r * 0.13f, 4, elemHi);
                    break;
            }
        }
    }
}
