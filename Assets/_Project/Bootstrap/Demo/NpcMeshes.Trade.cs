using System.Collections.Generic;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;


namespace Cosmimera.Bootstrap.Demo
{
    public static partial class NpcMeshes
    {
        // ---- trades --------------------------------------------------------------------------------------------


        // PA-21: Clash Royale miniature sculpture vertex-color helpers (zero extra shader pass / VRAM).
        private static Color TradeWarmTop(Color c, float amount = 0.14f)
        {
            float k = math.saturate(amount);
            return new Color(
                math.saturate(c.r * (1f + k * 0.90f) + k * 0.10f),
                math.saturate(c.g * (1f + k * 0.65f) + k * 0.06f),
                math.saturate(c.b * (1f + k * 0.25f)),
                1f);
        }


        private static Color TradeCoolFold(Color c, float amount = 0.22f)
        {
            float k = math.saturate(amount);
            Color cool = Color.Lerp(Shade(c, 1f - k * 0.85f), Hex(0x2A2044), k * 0.42f);
            cool.a = 1f;
            return cool;
        }


        private static void Trade(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, int maxCarried)
        {
            float h = r.H, hr = r.HeadR;
            float3 hand = r.HandR, crown = r.Head + new float3(0f, 0.55f * hr, -0.05f * hr);
            float3 backAt = r.Chest + new float3(0f, -0.08f * h, -r.TrunkZ * 1.5f);
            Color wood = Hex(0x7A5A3A);
            bool late = look.UpperEra == ArchEra.Future || look.UpperEra == ArchEra.Steampunk;
            // REQ: everyday-objects.md#範圍 — kit objects take over the trade's hand tool; hats, aprons and armour stay.
            bool held = Carry(b, glow, spec, r, ObjectKitTable.Shared, maxCarried, out bool shouldered, out bool backed);
            switch (spec.Role)
            {
                case NpcRole.Farmer:
                    b.Zone = ZoneHead;
                    AppendGear(b, GearKind.Headwear, GearContext.Labor, spec, crown + new float3(0f, 0.12f * hr, 0f),
                        Quaternion.identity, hr * 4.5f);
                    b.Zone = ZoneDefault;
                    if (!held)
                    {
                        // PA-21: Chamfered wooden shaft + chunky beveled socket & hoe blade for 6-12 m silhouette clarity.
                        b.Zone = ZoneHandR;
                        Pole(b, hand, h * 1.02f, wood);
                        float3 headAt = new float3(hand.x, h * 1.02f, hand.z);
                        b.BevelSlab(headAt - new float3(0f, 0.032f * h, 0f), headAt + new float3(0f, 0.022f * h, 0f),
                            0.044f * h, 0.044f * h, TradeWarmTop(look.Metal, 0.10f), 0.26f);
                        b.BevelSlab(headAt, headAt + new float3(0f, -0.015f * h, 0.16f * h),
                            0.095f * h, 0.024f * h, TradeWarmTop(look.Metal, 0.16f), 0.26f);
                        b.Zone = ZoneDefault;
                    }


                    break;
                case NpcRole.Forager:
                {
                    // Bow slung across the back, chunky miniature quiver with mouth collar, strap & fletched arrows.
                    b.Zone = ZoneSpine;
                    AppendGear(b, GearKind.Longbow, GearContext.Travel, spec, backAt + new float3(0f, -0.25f * h, -0.03f * h),
                        Quaternion.Euler(0f, 180f, 25f), h * 0.45f);
                    float3 qTop = backAt + new float3(0.10f * h, 0.20f * h, 0.02f * h);
                    float3 qBot = backAt + new float3(-0.04f * h, -0.12f * h, 0.02f * h);
                    float3 qAxis = math.normalizesafe(qTop - qBot, new float3(0f, 1f, 0f));
                    b.Tube(qTop, qBot, 0.044f * h, 0.034f * h, TradeWarmTop(look.Leather, 0.10f), TradeCoolFold(look.Leather, 0.28f), 8);
                    b.Tube(qTop + qAxis * (0.012f * h), qTop - qAxis * (0.030f * h), 0.052f * h, 0.050f * h,
                        TradeWarmTop(look.Accent, 0.12f), TradeCoolFold(look.Accent, 0.18f), 8);
                    b.BevelSlab(qBot + new float3(0f, 0.04f * h, 0.02f * h), qTop - new float3(0f, 0.04f * h, -0.02f * h),
                        0.024f * h, 0.014f * h, TradeCoolFold(look.Leather, 0.22f), 0.24f);
                    // Three protruding chunky arrow shafts + solid 3D PrismFin fletchings.
                    for (int k = -1; k <= 1; k++)
                    {
                        float3 off = new float3(k * 0.018f * h, 0f, (k == 0 ? 0.012f : -0.008f) * h);
                        float3 aBase = qTop + off - qAxis * (0.01f * h);
                        float3 aTip = qTop + off + qAxis * ((0.095f + (k == 0 ? 0.022f : 0f)) * h);
                        b.Tube(aBase, aTip, 0.007f * h, 0.006f * h, TradeWarmTop(wood, 0.08f), TradeWarmTop(wood, 0.14f), 6);
                        Color fletch = k == 0 ? TradeWarmTop(look.Accent, 0.16f) : TradeWarmTop(look.Bone, 0.12f);
                        b.PrismFin(aTip - qAxis * (0.046f * h), aTip - qAxis * (0.006f * h),
                            aTip + new float3(k * 0.022f * h, 0.010f * h, -0.020f * h), 0.008f * h, fletch);
                    }


                    b.Zone = ZoneDefault;
                    break;
                }
                case NpcRole.Fisher:
                {
                    // PA-21: Chunky beveled rod grip, brass reel drum, visible line & red-cream bobber; bulging woven creel + beveled lid.
                    b.Zone = ZoneHandR;
                    float3 butt = hand - new float3(0f, 0.10f * h, 0.08f * h);
                    float3 gripEnd = math.lerp(butt, hand + new float3(0.1f * h, 0.85f * h, 0.75f * h), 0.18f);
                    float3 tip = hand + new float3(0.10f * h, 0.85f * h, 0.75f * h);
                    b.BevelSlab(butt, gripEnd, 0.030f * h, 0.030f * h, TradeCoolFold(wood, 0.12f), 0.28f);
                    b.Tube(gripEnd, tip, 0.016f * h, 0.007f * h, TradeWarmTop(wood, 0.06f), TradeWarmTop(wood, 0.22f), 6);
                    float3 reelAt = gripEnd + new float3(0.018f * h, -0.012f * h, 0.012f * h);
                    b.Tube(reelAt - new float3(0.014f * h, 0f, 0f), reelAt + new float3(0.014f * h, 0f, 0f),
                        0.022f * h, 0.022f * h, TradeWarmTop(look.Metal, 0.14f), TradeCoolFold(look.Metal, 0.18f), 8);
                    float3 bobberAt = tip - new float3(0f, 0.50f * h, 0f);
                    b.Tube(tip, bobberAt, 0.0045f * h, 0.0045f * h, TradeWarmTop(look.Bone, 0.10f), look.Bone, 4);
                    b.Ball(bobberAt, new float3(0.020f, 0.026f, 0.020f) * h, Hex(0xE04434), 7, 5);
                    b.Ball(bobberAt - new float3(0f, 0.012f * h, 0f), new float3(0.017f, 0.015f, 0.017f) * h, Hex(0xF8F0DC), 7, 4);
                    b.Zone = ZoneDefault;


                    float3 creel = r.HipL + new float3(-r.TrunkX * 0.52f, 0f, 0f);
                    b.Loft(new[]
                    {
                        new Ring(creel + new float3(0f, -0.11f * h, 0f), 0.056f * h, 0.050f * h, TradeCoolFold(Hex(0x9C7E44), 0.26f)),
                        new Ring(creel + new float3(0f, -0.055f * h, 0f), 0.082f * h, 0.072f * h, Hex(0xB89854)),
                        new Ring(creel + new float3(0f, 0.005f * h, 0f), 0.074f * h, 0.064f * h, TradeWarmTop(Hex(0xDCBE78), 0.08f)),
                        new Ring(creel + new float3(0f, 0.032f * h, 0f), 0.064f * h, 0.056f * h, TradeWarmTop(Hex(0xE8CA82), 0.14f)),
                    }, 10, true, true);
                    b.Hoop(creel + new float3(0f, 0.028f * h, 0f), 0.068f * h, 0.010f * h, TradeWarmTop(look.Leather, 0.08f), 0.060f * h);
                    b.BevelSlab(creel + new float3(0f, 0.028f * h, 0f), creel + new float3(0f, 0.054f * h, 0f),
                        0.120f * h, 0.105f * h, TradeWarmTop(look.Leather, 0.12f), 0.26f);
                    break;
                }
                case NpcRole.Miner:
                    b.Zone = ZoneHead;
                    glow.Zone = ZoneHead;
                    b.Ball(crown, new float3(1.12f, 0.68f, 1.14f) * hr, TradeWarmTop(look.Metal, 0.10f), 8, 4, -0.15f);
                    b.BevelSlab(crown + new float3(0f, -0.06f * hr, 0.72f * hr), crown + new float3(0f, -0.08f * hr, 1.32f * hr),
                        1.45f * hr, 0.16f * hr, TradeCoolFold(look.Metal, 0.16f), 0.25f);
                    b.Tube(crown + new float3(0f, 0.16f * hr, 0.90f * hr), crown + new float3(0f, 0.16f * hr, 1.10f * hr),
                        0.26f * hr, 0.24f * hr, TradeCoolFold(look.Metal, 0.20f), TradeWarmTop(look.Metal, 0.14f), 8);
                    glow.Ball(crown + new float3(0f, 0.16f * hr, 1.10f * hr), new float3(0.21f, 0.21f, 0.11f) * hr, look.Glow, 6, 3);
                    b.Zone = ZoneDefault;
                    glow.Zone = ZoneDefault;
                    if (!held)
                    {
                        b.Zone = ZoneHandR;
                        AppendGear(b, GearKind.Axe, GearContext.Labor, spec, hand - new float3(0f, 0.15f * h, 0f),
                            Quaternion.Euler(35f, 0f, -12f), h * 0.65f);
                        b.Zone = ZoneDefault;
                    }


                    break;
                case NpcRole.Artisan:
                    // PA-21: Chunky beveled leather apron + front tool pocket, and a hammer held where the work would be.
                    b.Zone = ZoneSpine;
                    b.BevelSlab(r.Hip + new float3(0f, -0.22f * h, r.TrunkZ * 1.5f), r.Chest + new float3(0f, -0.06f * h, r.TrunkZ * 1.35f),
                        r.TrunkX * 1.40f, 0.020f * h, TradeWarmTop(look.Leather, 0.06f), 0.22f);
                    b.BevelSlab(r.Hip + new float3(0f, -0.06f * h, r.TrunkZ * 1.54f), r.Hip + new float3(0f, 0.05f * h, r.TrunkZ * 1.50f),
                        r.TrunkX * 0.85f, 0.024f * h, TradeCoolFold(look.Leather, 0.20f), 0.24f);
                    b.Zone = ZoneDefault;
                    if (!held)
                    {
                        b.Zone = ZoneHandR;
                        AppendGear(b, GearKind.Mace, GearContext.Labor, spec, hand - new float3(0f, 0.05f * h, 0f),
                            Quaternion.Euler(45f, 0f, -10f), h * 0.5f);
                        b.Zone = ZoneDefault;
                    }


                    break;
                case NpcRole.Merchant:
                    // A pack taller than the shoulders with a sculpted beveled satchel flap, brass clasp & strapped bedroll.
                    if (backed)
                    {
                        b.Ball(r.HipR + new float3(r.TrunkX * 0.4f, -0.03f * h, r.TrunkZ * 0.6f), new float3(0.038f, 0.046f, 0.038f) * h,
                            TradeWarmTop(look.Cloth2, 0.08f), 6, 4);
                        break;
                    }


                    b.Zone = ZoneSpine;
                    b.BevelSlab(backAt + new float3(0f, -0.20f * h, -0.06f * h), backAt + new float3(0f, 0.16f * h, -0.06f * h),
                        0.23f * h, 0.15f * h, TradeCoolFold(look.Leather, 0.14f), 0.24f);
                    // PA-21: Chunky beveled satchel flap overhanging the upper pack + gilded brass clasp buckle.
                    b.BevelSlab(backAt + new float3(0f, 0.02f * h, -0.14f * h), backAt + new float3(0f, 0.17f * h, -0.12f * h),
                        0.245f * h, 0.042f * h, TradeWarmTop(look.Leather, 0.14f), 0.26f);
                    b.BevelSlab(backAt + new float3(0f, 0.00f * h, -0.162f * h), backAt + new float3(0f, 0.052f * h, -0.156f * h),
                        0.052f * h, 0.020f * h, TradeWarmTop(look.Metal, 0.16f), 0.26f);
                    b.Tube(backAt + new float3(-0.14f * h, 0.21f * h, -0.06f * h), backAt + new float3(0.14f * h, 0.21f * h, -0.06f * h),
                        0.062f * h, 0.062f * h, TradeWarmTop(look.Accent, 0.12f), TradeCoolFold(look.Accent, 0.22f), 8);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.BevelSlab(backAt + new float3(s * 0.075f * h, 0.15f * h, -0.06f * h),
                            backAt + new float3(s * 0.075f * h, 0.275f * h, -0.06f * h),
                            0.024f * h, 0.135f * h, TradeCoolFold(look.Leather, 0.26f), 0.24f);
                    }


                    b.Zone = ZoneDefault;
                    b.Ball(r.HipR + new float3(r.TrunkX * 0.4f, -0.03f * h, r.TrunkZ * 0.6f), new float3(0.038f, 0.046f, 0.038f) * h,
                        TradeWarmTop(look.Cloth2, 0.08f), 6, 4);
                    break;
                case NpcRole.Guard:
                {
                    b.Zone = ZoneHead;
                    b.Ball(crown + new float3(0f, -0.05f * hr, 0f), new float3(1.14f, 0.90f, 1.16f) * hr, TradeWarmTop(look.Metal, 0.10f), 8, 5, -0.1f);
                    // PA-21: Chunky beveled helmet brow rim + solid crest mount + 3D sculpted 3-fan PrismFin guard plume.
                    b.BevelSlab(crown + new float3(-0.85f * hr, -0.08f * hr, 0.95f * hr), crown + new float3(0.85f * hr, -0.08f * hr, 0.95f * hr),
                        0.26f * hr, 0.22f * hr, TradeWarmTop(look.Metal, 0.14f), 0.25f);
                    b.BevelSlab(crown + new float3(0f, 0.72f * hr, 0.08f * hr), crown + new float3(0f, 0.92f * hr, -0.04f * hr),
                        0.24f * hr, 0.42f * hr, TradeWarmTop(look.Metal, 0.12f), 0.26f);
                    b.PrismFin(crown + new float3(0f, 0.88f * hr, 0.22f * hr), crown + new float3(0f, 0.86f * hr, -0.18f * hr),
                        crown + new float3(0f, 1.56f * hr, -0.12f * hr), 0.12f * hr, TradeWarmTop(look.Accent, 0.16f));
                    b.PrismFin(crown + new float3(0f, 0.86f * hr, 0.06f * hr), crown + new float3(0f, 0.78f * hr, -0.34f * hr),
                        crown + new float3(0f, 1.44f * hr, -0.62f * hr), 0.11f * hr, look.Accent);
                    b.PrismFin(crown + new float3(0f, 0.78f * hr, -0.12f * hr), crown + new float3(0f, 0.62f * hr, -0.46f * hr),
                        crown + new float3(0f, 1.18f * hr, -0.92f * hr), 0.10f * hr, TradeCoolFold(look.Accent, 0.22f));
                    b.Zone = ZoneHandR;
                    glow.Zone = ZoneHandR;
                    float reach = math.min(h * 1.25f, h + 0.9f);
                    AppendGear(b, GearKind.Spear, GearContext.Combat, spec, new float3(hand.x, 0.02f, hand.z),
                        Quaternion.identity, reach * 0.6f);
                    if (late)
                    {
                        float3 head = new float3(hand.x, reach, hand.z);
                        glow.Tube(head, head + new float3(0f, 0.14f * h, 0f), 0.026f * h, 0.004f, look.Glow, look.Glow, 6);
                    }
                    glow.Zone = ZoneDefault;
                    // Shield on the forearm, face outward.
                    b.Zone = ZoneHandL;
                    float3 boss = (r.ElbowL + r.HandL) * 0.5f + new float3(-0.035f * h, 0f, 0.03f * h);
                    AppendGear(b, GearKind.Shield, GearContext.Combat, spec, boss, Quaternion.Euler(0f, -75f, 0f), h * 0.26f);
                    b.Zone = ZoneDefault;
                    break;
                }
                case NpcRole.Scholar:
                    // PA-21: Chunky beveled tome cover, thick parchment block & gilded book clasp.
                    b.Zone = ZoneHandR;
                    b.BevelSlab(hand + new float3(-0.056f * h, 0.03f * h, 0.03f * h), hand + new float3(0.056f * h, 0.03f * h, 0.03f * h),
                        0.145f * h, 0.044f * h, TradeWarmTop(look.Accent, 0.10f), 0.24f);
                    b.BevelSlab(hand + new float3(-0.048f * h, 0.03f * h, 0.036f * h), hand + new float3(0.048f * h, 0.03f * h, 0.036f * h),
                        0.130f * h, 0.032f * h, Hex(0xF6F0DC), 0.20f);
                    b.BevelSlab(hand + new float3(0.044f * h, 0.03f * h, 0.044f * h), hand + new float3(0.060f * h, 0.03f * h, 0.044f * h),
                        0.032f * h, 0.022f * h, TradeWarmTop(Hex(0xF0C648), 0.14f), 0.26f);
                    b.Zone = ZoneDefault;
                    break;
                case NpcRole.Cleric:
                {
                    b.Zone = ZoneHandR;
                    glow.Zone = ZoneHandR;
                    float reach = math.min(h * 1.1f, h + 0.5f);
                    AppendGear(b, GearKind.MagicStaff, GearContext.Ceremony, spec, new float3(hand.x, 0.02f, hand.z),
                        Quaternion.identity, reach * 0.6f);
                    glow.Ball(new float3(hand.x, reach + 0.05f * h, hand.z), new float3(0.050f * h), look.Glow, 7, 5);
                    glow.Zone = ZoneDefault;
                    b.Zone = ZoneSpine;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.BevelSlab(r.Hip + new float3(s * r.TrunkX * 0.5f, -0.2f * h, r.TrunkZ * 1.45f),
                            r.Chest + new float3(s * r.TrunkX * 0.45f, 0f, r.TrunkZ * 1.3f),
                            0.044f * h, 0.016f * h, TradeWarmTop(look.Accent, 0.10f), 0.24f);
                    }
                    b.Zone = ZoneDefault;


                    break;
                }
                case NpcRole.Healer:
                {
                    b.Zone = ZoneHead;
                    b.Ball(r.Head + new float3(0f, 0.13f * hr, -0.1f * hr), new float3(1.10f, 1.08f, 1.12f) * hr, TradeWarmTop(Hex(0xF8F5EC), 0.06f), 8, 5, 0.12f);
                    b.Zone = ZoneArmL;
                    b.Hoop(math.lerp(r.ShoulderL, r.ElbowL, 0.5f), r.ArmR * 1.65f, 0.018f * h, TradeWarmTop(look.Accent, 0.10f));
                    b.Zone = ZoneDefault;
                    // PA-21: Chunky beveled healer satchel + overhanging beveled flap & pale crest clasp.
                    float3 bag = r.HipL + new float3(-r.TrunkX * 0.55f, 0f, 0f);
                    b.BevelSlab(bag + new float3(0f, -0.105f * h, 0f), bag + new float3(0f, 0.022f * h, 0f),
                        0.115f * h, 0.065f * h, TradeCoolFold(look.Leather, 0.14f), 0.24f);
                    b.BevelSlab(bag + new float3(-0.010f * h, -0.025f * h, 0f), bag + new float3(-0.008f * h, 0.032f * h, 0f),
                        0.122f * h, 0.074f * h, TradeWarmTop(look.Leather, 0.14f), 0.26f);
                    b.BevelSlab(bag + new float3(-0.048f * h, -0.032f * h, 0f), bag + new float3(-0.048f * h, 0.002f * h, 0f),
                        0.022f * h, 0.022f * h, Hex(0xF8F5EC), 0.24f);
                    break;
                }
                case NpcRole.Laborer:
                {
                    if (shouldered)
                    {
                        break;
                    }


                    b.Zone = ZoneSpine;
                    float3 load = r.ShoulderR + new float3(0.02f * h, 0.09f * h, 0f);
                    b.BevelSlab(load + new float3(0f, -0.06f * h, 0f), load + new float3(0f, 0.085f * h, 0f),
                        0.19f * h, 0.18f * h, TradeWarmTop(Hex(0x9A7A4A), 0.08f), 0.22f);
                    b.BevelSlab(load + new float3(0f, -0.008f * h, 0f), load + new float3(0f, 0.028f * h, 0f),
                        0.20f * h, 0.19f * h, TradeCoolFold(Hex(0x6A5030), 0.16f), 0.22f);
                    b.Zone = ZoneDefault;
                    break;
                }
                case NpcRole.Performer:
                {
                    b.Zone = ZoneHead;
                    AppendGear(b, GearKind.Headwear, GearContext.Travel, spec, crown + new float3(0f, 0.15f * hr, 0f),
                        Quaternion.identity, hr * 4.2f);
                    // PA-21: Solid 3D PrismFin hat plume replacing zero-thickness Panel.
                    b.PrismFin(crown + new float3(0.70f * hr, 0.50f * hr, 0.04f * hr), crown + new float3(0.82f * hr, 0.50f * hr, -0.26f * hr),
                        crown + new float3(1.32f * hr, 1.92f * hr, -0.92f * hr), 0.09f * hr, TradeWarmTop(Hex(0xF6F0E4), 0.10f));
                    // PA-21: Exaggerated Clash Royale miniature lute: plump warm-amber soundboard, recessed bridge/soundhole,
                    // beveled wooden neck, angled headstock & gilded tuning pegs.
                    b.Zone = ZoneHandR;
                    float3 bowl = hand + new float3(-0.10f * h, -0.02f * h, 0.03f * h);
                    float3 neckEnd = bowl + new float3(-0.25f * h, 0.17f * h, 0.01f * h);
                    b.Ball(bowl, new float3(0.105f, 0.125f, 0.062f) * h, TradeWarmTop(Hex(0xD48C46), 0.10f), 8, 5);
                    b.BevelSlab(bowl + new float3(0f, -0.026f * h, 0.056f * h), bowl + new float3(0f, 0.026f * h, 0.056f * h),
                        0.052f * h, 0.016f * h, Hex(0x3E2414), 0.24f);
                    b.BevelSlab(bowl + new float3(-0.04f * h, 0.025f * h, 0f), neckEnd,
                        0.034f * h, 0.024f * h, TradeWarmTop(Hex(0x5E3A20), 0.08f), 0.26f);
                    float3 headTip = neckEnd + new float3(-0.062f * h, 0.030f * h, -0.015f * h);
                    b.BevelSlab(neckEnd, headTip, 0.044f * h, 0.022f * h, TradeCoolFold(Hex(0x4E301B), 0.16f), 0.26f);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Ball(math.lerp(neckEnd, headTip, 0.55f) + new float3(0f, s * 0.026f * h, 0f),
                            new float3(0.011f * h), TradeWarmTop(Hex(0xF0C648), 0.16f), 6, 4);
                    }


                    b.Zone = ZoneDefault;
                    break;
                }
                case NpcRole.Leader:
                {
                    Cape(b, r, look.Accent, look.Cloth2, 0.8f, false);
                    b.Zone = ZoneHead;
                    glow.Zone = ZoneHead;
                    // PA-21: Heroic Clash Royale gilded crown: thick circlet, inner velvet dome, 5 beveled gilded tines + crown orbs.
                    float3 bandAt = r.Head + new float3(0f, 0.56f * hr, 0f);
                    Color goldWarm = TradeWarmTop(Hex(0xF4C844), 0.14f);
                    Color goldTip = TradeWarmTop(Hex(0xFFE070), 0.18f);
                    b.Hoop(bandAt, hr * 0.96f, 0.022f * h, goldWarm);
                    b.Ball(bandAt + new float3(0f, 0.12f * hr, 0f), new float3(0.84f, 0.34f, 0.84f) * hr,
                        TradeCoolFold(look.Accent, 0.20f), 8, 4, 0f);
                    const int Tines = 5;
                    for (int k = 0; k < Tines; k++)
                    {
                        // k = 0 sits at front (+Z) so the tallest spire frames the centerpiece gem cleanly.
                        float a = k * math.PI * 2f / Tines;
                        float3 dir = new float3(math.sin(a), 0f, math.cos(a));
                        float spireH = (k == 0 ? 0.44f : 0.32f) * hr;
                        float3 tBase = bandAt + dir * (hr * 0.94f);
                        float3 tTop = tBase + new float3(dir.x * 0.08f * hr, spireH, dir.z * 0.08f * hr);
                        b.BevelSlab(tBase, tTop, 0.24f * hr, 0.16f * hr, goldWarm, 0.28f);
                        b.Ball(tTop + new float3(0f, 0.04f * hr, 0f), new float3(0.075f * hr), goldTip, 6, 4);
                    }


                    glow.Ball(bandAt + new float3(0f, 0.12f * hr, 0.98f * hr), new float3(0.13f, 0.16f, 0.08f) * hr, look.Glow, 6, 4);
                    glow.Zone = ZoneDefault;
                    b.Zone = ZoneHandR;
                    AppendGear(b, GearKind.MagicStaff, GearContext.Status, spec, new float3(hand.x, 0.02f, hand.z),
                        Quaternion.identity, math.min(h * 0.95f, h + 0.3f) * 0.55f);
                    b.Zone = ZoneDefault;
                    break;
                }
            }
        }


        private static void AppendGear(Fig b, GearKind kind, GearContext ctx, in NpcSpec spec, float3 pos, Quaternion rot, float scale)
        {
            ArchMix mix = spec.BorrowShare > 0f
                ? new ArchMix(spec.BorrowRegion, spec.BorrowEra, spec.BorrowShare, 0f, 0f)
                : ArchMix.Pure(spec.Region, spec.Era);
            GearLookSpec look = GearLooks.Sample(kind, ctx, spec.Region, spec.Era, mix,
                spec.Seed ^ ((ulong)kind + 1UL) * 0x9E3779B97F4A7C15UL);
            SceneryMeshes.Part src = GearMeshes.BuildPart(look);
            var mat = float4x4.TRS(pos, rot, new float3(scale));
            int baseIdx = b.Part.P.Count;
            float2 tag = b.CurrentTag();
            for (int i = 0; i < src.P.Count; i++)
            {
                b.Part.Add(math.transform(mat, src.P[i]), src.C[i], tag);
            }
            for (int i = 0; i < src.T.Count; i += 3)
            {
                b.Part.T.Add(baseIdx + src.T[i]);
                b.Part.T.Add(baseIdx + src.T[i + 1]);
                b.Part.T.Add(baseIdx + src.T[i + 2]);
            }
        }


        // PA-21: Chunky beveled wooden shaft standing on the ground through the hand (replaces thin round pipe).
        private static void Pole(Fig b, float3 hand, float top, Color tone)
        {
            float shaftW = 0.030f + 0.008f * top;
            b.BevelSlab(new float3(hand.x, 0.01f, hand.z), new float3(hand.x, top, hand.z),
                shaftW, shaftW, TradeWarmTop(tone, 0.08f), 0.30f);
            b.BevelSlab(new float3(hand.x, math.max(0.04f, hand.y - 0.055f), hand.z),
                new float3(hand.x, math.min(top - 0.02f, hand.y + 0.055f), hand.z),
                shaftW * 1.28f, shaftW * 1.28f, TradeCoolFold(tone, 0.24f), 0.26f);
        }


        // ---- age and health ------------------------------------------------------------------------------------


        private static void Ailments(Fig b, in NpcSpec spec, in Rig r, in Look look, ref Pcg32 rng)
        {
            float h = r.H;
            Color linen = Hex(0xF5EFE0);
            if (look.Cane)
            {
                b.Zone = ZoneHandL;
                b.Tube(new float3(r.HandL.x, 0.01f, r.HandL.z), r.HandL + new float3(0f, 0.02f * h, 0f), 0.014f, 0.016f,
                    TradeCoolFold(Hex(0x4A3424), 0.16f), TradeWarmTop(Hex(0x6A4A30), 0.10f), 6);
                b.Tube(r.HandL + new float3(0f, 0.02f * h, -0.045f * h), r.HandL + new float3(0f, 0.02f * h, 0.055f * h), 0.018f, 0.018f,
                    TradeWarmTop(Hex(0x6A4A30), 0.12f), TradeWarmTop(Hex(0x6A4A30), 0.12f), 6);
                b.Zone = ZoneDefault;
            }


            if (look.Bandaged)
            {
                // Where the wrap goes is the person's own story; how many there are follows how ill they are.
                int wraps = spec.Health01 < 0.25f ? 3 : spec.Health01 < 0.35f ? 2 : 1;
                uint first = rng.NextUInt(3);
                for (int i = 0; i < wraps; i++)
                {
                    switch ((first + i) % 3)
                    {
                        case 0:
                            b.Zone = ZoneHead;
                            b.Hoop(r.Head + new float3(0f, 0.38f * r.HeadR, 0f), r.HeadR * 1f, 0.016f * h, linen);
                            b.Zone = ZoneDefault;
                            break;
                        case 1:
                            b.Zone = ZoneArmR;
                            b.Tube(math.lerp(r.ElbowR, r.HandR, 0.15f), math.lerp(r.ElbowR, r.HandR, 0.8f), r.ArmR * 1.35f, r.ArmR * 1.2f, linen,
                                Shade(linen, 0.82f), 6);
                            b.Zone = ZoneDefault;
                            break;
                        default:
                            b.Leg = -1;
                            b.Tube(math.lerp(r.KneeL, r.AnkleL, 0.1f), math.lerp(r.KneeL, r.AnkleL, 0.6f), r.LegR * 1.45f, r.LegR * 1.3f, linen,
                                Shade(linen, 0.82f), 7);
                            b.Leg = 0;
                            break;
                    }
                }
            }
        }
    }
}