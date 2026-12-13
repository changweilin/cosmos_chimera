using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public static partial class NpcMeshes
    {
        // ======================================================================================================
        // PA-25 rev 5 — Cross-Category & Race-Aware Appearance Combinatorics Expansion
        // Expands clothing silhouettes, race-gated accessories, sculpted hair accents, and facial markings
        // across ALL 3 NPC categories (14 Existing Roles, AmateurBattler 60, VillainGrunt 40).
        // 100% Pcg32 / seed-hash deterministic, zero UnityEngine.Random, zero extra Shader Pass / VRAM.
        // ======================================================================================================

        private static ulong MixVariantSeed(ulong seed, uint salt)
        {
            ulong x = seed ^ ((ulong)salt * 0x9E3779B97F4A7C15UL);
            x ^= x >> 33;
            x *= 0xFF51AFD7ED558CCDUL;
            x ^= x >> 33;
            x *= 0xC4CEB9FE1A85EC53UL;
            x ^= x >> 33;
            return x;
        }

        private static bool HasHorns(NpcRace race) =>
            race == NpcRace.Demon || race == NpcRace.Oxhead || race == NpcRace.Dragonkin;

        private static bool HasPointedEars(NpcRace race) =>
            race == NpcRace.Elf || race == NpcRace.Goblin || race == NpcRace.Vampire ||
            race == NpcRace.Starborn || race == NpcRace.Angel;

        private static bool IsCyberRace(NpcRace race) =>
            race == NpcRace.Android || race == NpcRace.Automaton;

        private static bool IsAquaticRace(NpcRace race) =>
            race == NpcRace.Merfolk || race == NpcRace.Crabfolk || race == NpcRace.Shrimpfolk;

        private static bool IsAvianRace(NpcRace race) =>
            race == NpcRace.Avian || race == NpcRace.Tengu;

        private static bool IsHeavyJawRace(NpcRace race) =>
            race == NpcRace.Dwarf || race == NpcRace.Orc || race == NpcRace.Oxhead || race == NpcRace.Werewolf;

        /// <summary>
        /// Entry point called from Dress() after primary role/archetype outfits are built.
        /// Adds category-specific clothing silhouette variants, race-gated accessories,
        /// sculpted hair accents (when scalp is uncovered), and subtle flush facial/jaw accents.
        /// </summary>
        private static void DrawExpandedAppearanceVariants(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, float fit)
        {
            ulong vCloth = MixVariantSeed(spec.Seed, 0x51A1u);
            ulong vAcc   = MixVariantSeed(spec.Seed, 0x62B3u);
            ulong vHair  = MixVariantSeed(spec.Seed, 0x73C5u);
            ulong vFace  = MixVariantSeed(spec.Seed, 0x84D7u);

            DrawCategoryClothingVariant(b, glow, spec, r, look, fit, (int)(vCloth % 5UL));
            DrawRaceGatedAccessories(b, glow, spec, r, look, fit, (int)(vAcc % 4UL));
            if (!HeadwearCoversScalp(spec, look))
            {
                DrawExpandedHairAccent(b, glow, spec, r, look, (int)(vHair % 6UL));
            }
            DrawRaceFacialAccent(b, glow, spec, r, look, (int)(vFace % 4UL));

            b.Zone = ZoneDefault;
            glow.Zone = ZoneDefault;
        }

        // ---- 1. Category-Aware Clothing Silhouette Variants (All 3 NPC Categories) ---------------------------
        private static void DrawCategoryClothingVariant(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, float fit, int style)
        {
            float h = r.H;
            Color c1Hi = DressWarmTop(look.Cloth, 0.14f);
            Color c2Lo = DressCoolFold(look.Cloth2, 0.18f);
            Color accHi = DressWarmTop(look.Accent, 0.14f);
            Color metHi = DressWarmTop(look.Metal, 0.16f);
            Color leaHi = DressWarmTop(look.Leather, 0.12f);

            b.Zone = ZoneSpine;
            glow.Zone = ZoneSpine;

            if (spec.Archetype.Kind == NpcArchetypeKind.AmateurBattler)
            {
                int v = style % 4;
                if (v == 1)
                {
                    // Dual-shoulder light winged guard tabs + martial collar trim.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                        b.PrismFin(sh + new float3(0f, 0.014f * h, 0.022f * h),
                            sh + new float3(0f, 0.014f * h, -0.022f * h),
                            sh + new float3(s * 0.072f * h, 0.044f * h, -0.012f * h),
                            0.014f * h, accHi);
                    }
                }
                else if (v == 2)
                {
                    // Flowing martial half-kama waist skirt panels (3D PrismFin).
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 hip = s < 0 ? r.HipL : r.HipR;
                        float3 kTop = hip + new float3(s * 0.022f * h, 0.016f * h, -0.010f * h);
                        b.PrismFin(kTop + new float3(0f, 0f, 0.045f * h), kTop + new float3(0f, 0f, -0.055f * h),
                            kTop + new float3(s * 0.052f * h, -0.185f * h, -0.032f * h), 0.016f * h, c1Hi);
                    }
                }
                else if (v == 3)
                {
                    // Elemental neck scarf + fluttering rear tail.
                    b.Hoop(r.Neck - new float3(0f, 0.008f * h, 0f), r.NeckR * 1.56f * fit, 0.020f * h, accHi);
                    float3 tailRoot = r.Neck + new float3(0.03f * h, -0.012f * h, -r.NeckR * 1.48f * fit);
                    b.PrismFin(tailRoot + new float3(-0.024f * h, 0.010f * h, 0f),
                        tailRoot + new float3(0.024f * h, -0.010f * h, 0f),
                        tailRoot + new float3(0.068f * h, -0.195f * h, -0.088f * h), 0.015f * h, accHi);
                }
                return;
            }

            if (spec.Archetype.Kind == NpcArchetypeKind.VillainGrunt)
            {
                Color charHi = DressWarmTop(Hex(BhCharcoalHex), 0.14f);
                Color goldHi = DressWarmTop(Hex(BhGoldHex), 0.18f);
                int v = style % 4;
                if (v == 1)
                {
                    // Heavy armored ribbed chest plastron plates flanking the double-ring emblem.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 pAt = r.Chest + new float3(s * r.TrunkX * 0.62f * fit, -0.010f * h, r.TrunkZ * 1.04f * fit);
                        b.BevelSlab(pAt - new float3(0f, 0.042f * h, 0f), pAt + new float3(0f, 0.042f * h, 0f),
                            0.046f * h, 0.022f * h, charHi, 0.28f);
                    }
                }
                else if (v == 2)
                {
                    // Double-breasted commissar gold lapel buttons + epaulette tassels.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        for (int row = 0; row < 2; row++)
                        {
                            float3 btn = r.Chest + new float3(s * r.TrunkX * 0.44f * fit, (-0.062f - row * 0.052f) * h, r.TrunkZ * 1.12f * fit);
                            b.Ball(btn, new float3(0.013f, 0.013f, 0.009f) * h, goldHi, 6, 3);
                        }
                    }
                }
                else if (v == 3)
                {
                    // High-tech telemetry collar strip + glowing chest rank bar.
                    float3 barAt = r.Chest + new float3(0f, 0.048f * h, r.TrunkZ * 1.14f * fit);
                    b.BevelSlab(barAt - new float3(0.052f * h, 0f, 0f), barAt + new float3(0.052f * h, 0f, 0f),
                        0.018f * h, 0.014f * h, goldHi, 0.26f);
                    glow.Ball(barAt + new float3(0f, 0f, 0.011f * h), new float3(0.028f, 0.008f, 0.007f) * h, look.Glow, 6, 3);
                }
                return;
            }

            // Existing 14 NPC roles — 5 curated Clash Royale layered clothing silhouette accents.
            switch (style)
            {
                case 0:
                    // Sculpted vest lapels + twin brass buttons.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 lTop = r.Neck + new float3(s * 0.042f * h, -0.018f * h, r.TrunkZ * 0.88f * fit);
                        float3 lBot = r.Chest + new float3(s * 0.024f * h, -0.065f * h, r.TrunkZ * 1.10f * fit);
                        b.Tube(lTop, lBot, 0.018f * h, 0.022f * h, accHi, c2Lo, 6);
                        b.Ball(r.Waist + new float3(s * 0.022f * h, 0.068f * h, r.TrunkZ * 1.12f * fit),
                            new float3(0.011f, 0.011f, 0.008f) * h, metHi, 6, 3);
                    }
                    break;
                case 1:
                    // Cozy draped town neck scarf + front 3D PrismFin tail.
                    b.Hoop(r.Neck - new float3(0f, 0.010f * h, 0f), r.NeckR * 1.54f * fit, 0.020f * h, accHi);
                    float3 scf = r.Chest + new float3(0.048f * h, 0.018f * h, r.TrunkZ * 1.12f * fit);
                    b.PrismFin(scf + new float3(-0.022f * h, 0.016f * h, 0f), scf + new float3(0.022f * h, 0.016f * h, 0f),
                        scf + new float3(0.014f * h, -0.145f * h, 0.022f * h), 0.014f * h, accHi);
                    break;
                case 2:
                    // Cross-body leather satchel strap + sculpted hip pouch.
                    b.Tube(r.ShoulderR + new float3(-0.010f * h, 0.016f * h, r.TrunkZ * 0.42f * fit),
                        r.HipL + new float3(-0.026f * h, 0.022f * h, r.TrunkZ * 0.62f * fit),
                        0.016f * h, 0.016f * h, leaHi, DressCoolFold(look.Leather, 0.20f), 6);
                    float3 bag = r.HipL + new float3(-0.046f * h, -0.018f * h, 0.015f * h);
                    b.BevelSlab(bag - new float3(0f, 0.042f * h, 0f), bag + new float3(0f, 0.042f * h, 0f),
                        0.064f * h, 0.042f * h, leaHi, 0.28f);
                    b.Ball(bag + new float3(-0.018f * h, 0.014f * h, 0.022f * h), new float3(0.011f, 0.011f, 0.008f) * h, metHi, 6, 3);
                    break;
                case 3:
                    // Layered pleated hip tassets with contrasting trim border.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 hip = s < 0 ? r.HipL : r.HipR;
                        b.BevelSlab(hip + new float3(s * 0.036f * h, 0.024f * h, 0f),
                            hip + new float3(s * 0.056f * h, -0.118f * h, 0f),
                            0.082f * h, 0.024f * h, c1Hi, 0.26f);
                        b.BevelSlab(hip + new float3(s * 0.052f * h, -0.105f * h, 0f),
                            hip + new float3(s * 0.058f * h, -0.125f * h, 0f),
                            0.086f * h, 0.028f * h, accHi, 0.26f);
                    }
                    break;
                default:
                    // Asymmetric shoulder mantle wrap + ornamental metallic clasp brooch.
                    b.BevelSlab(r.Neck + new float3(-0.032f * h, -0.010f * h, 0f),
                        r.ShoulderL + new float3(-0.024f * h, 0.012f * h, 0f),
                        0.082f * h, 0.028f * h, c2Lo, 0.28f);
                    b.BevelSlab(r.Chest + new float3(-0.048f * h, 0.022f * h, r.TrunkZ * 1.12f * fit) - new float3(0f, 0.020f * h, 0f),
                        r.Chest + new float3(-0.048f * h, 0.022f * h, r.TrunkZ * 1.12f * fit) + new float3(0f, 0.020f * h, 0f),
                        0.036f * h, 0.016f * h, metHi, 0.30f);
                    break;
            }
        }

        // ---- 2. Race-Gated & Role-Aware Accessories ----------------------------------------------------------
        private static void DrawRaceGatedAccessories(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, float fit, int style)
        {
            float h = r.H, hr = r.HeadR;
            NpcRace race = spec.Race;
            Color metHi = DressWarmTop(look.Metal, 0.18f);
            Color accHi = DressWarmTop(look.Accent, 0.16f);

            b.Zone = ZoneHead;
            glow.Zone = ZoneHead;

            if (HasPointedEars(race))
            {
                // Race-specific curved ear-cuffs & astral drop earrings for Elf/Starborn/Angel/Vampire/Goblin.
                for (int s = -1; s <= 1; s += 2)
                {
                    float3 earAt = r.Head + new float3(s * 1.12f * hr, -0.02f * hr, 0.02f * hr);
                    b.Hoop(earAt, 0.14f * hr, 0.032f * hr, metHi);
                    if (race == NpcRace.Starborn || race == NpcRace.Angel)
                    {
                        glow.Ball(earAt + new float3(s * 0.06f * hr, -0.15f * hr, 0f),
                            new float3(0.065f, 0.095f, 0.065f) * hr, look.Glow, 6, 3);
                    }
                }
                if ((race == NpcRace.Starborn || race == NpcRace.Angel) && !HeadwearCoversScalp(spec, look))
                {
                    // Floating crescent astral halo-pin behind crown.
                    glow.Hoop(r.Head + new float3(0f, 1.12f * hr, -0.32f * hr), 0.72f * hr, 0.036f * hr, look.Glow);
                }
            }
            else if (HasHorns(race))
            {
                // Race-specific metallic horn-rings encircling horns (Demon / Oxhead / Dragonkin).
                for (int s = -1; s <= 1; s += 2)
                {
                    float3 hRing = r.Head + new float3(s * 0.76f * hr, 0.96f * hr, 0.08f * hr);
                    b.Hoop(hRing, 0.18f * hr, 0.045f * hr, metHi);
                    b.Hoop(hRing + new float3(s * 0.14f * hr, 0.16f * hr, -0.04f * hr), 0.15f * hr, 0.038f * hr, accHi);
                }
            }
            else if (IsCyberRace(race))
            {
                // Race-specific temple HUD cyber-visor & dorsal power-fin (Android / Automaton).
                float3 hudAt = r.Head + new float3(0.96f * hr, 0.10f * hr, 0.24f * hr);
                b.BevelSlab(hudAt - new float3(0f, 0.08f * hr, 0f), hudAt + new float3(0f, 0.08f * hr, 0f),
                    0.18f * hr, 0.12f * hr, metHi, 0.28f);
                glow.Ball(hudAt + new float3(0.08f * hr, 0f, 0.06f * hr), new float3(0.06f, 0.06f, 0.05f) * hr, look.Glow, 6, 3);
                b.Zone = ZoneSpine;
                glow.Zone = ZoneSpine;
                b.BevelSlab(r.Chest + new float3(0f, 0.030f * h, -r.TrunkZ * 1.18f * fit),
                    r.Waist + new float3(0f, 0.048f * h, -r.TrunkZ * 1.16f * fit),
                    0.046f * h, 0.042f * h, metHi, 0.26f);
            }
            else if (race == NpcRace.Dwarf || race == NpcRace.Orc)
            {
                // Dwarf braided beard gold-rings / Orc tusk-and-shoulder bone charm.
                if (race == NpcRace.Dwarf)
                {
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Hoop(r.Head + new float3(s * 0.34f * hr, -0.94f * hr, 0.62f * hr), 0.12f * hr, 0.048f * hr, metHi);
                    }
                }
                else
                {
                    b.Zone = ZoneSpine;
                    b.BevelSlab(r.Chest + new float3(0f, 0.012f * h, r.TrunkZ * 1.14f * fit) - new float3(0.042f * h, 0f, 0f),
                        r.Chest + new float3(0f, 0.012f * h, r.TrunkZ * 1.14f * fit) + new float3(0.042f * h, 0f, 0f),
                        0.026f * h, 0.018f * h, Hex(0xEFE6D0), 0.28f);
                }
            }
            else if (IsAquaticRace(race))
            {
                // Merfolk / Crabfolk / Shrimpfolk pearlescent shell shoulder charm.
                b.Zone = ZoneSpine;
                glow.Zone = ZoneSpine;
                float3 pearlAt = r.Chest + new float3(0.056f * h, 0.018f * h, r.TrunkZ * 1.12f * fit);
                b.Ball(pearlAt, new float3(0.022f, 0.022f, 0.014f) * h, Hex(0xF6F2EA), 8, 5);
                glow.Ball(pearlAt + new float3(0f, 0f, 0.010f * h), new float3(0.011f, 0.011f, 0.008f) * h, look.Glow, 6, 3);
            }
            else if (IsAvianRace(race))
            {
                // Avian / Tengu ornamental feather plume crest.
                b.PrismFin(r.Head + new float3(0f, 0.90f * hr, -0.10f * hr),
                    r.Head + new float3(0f, 0.78f * hr, 0.16f * hr),
                    r.Head + new float3(0f, 1.38f * hr, -0.46f * hr), 0.055f * hr, accHi);
            }
            else if (spec.Archetype.Kind == NpcArchetypeKind.None && style == 1)
            {
                // Human/general civilian optional round spectacles (sits cleanly proud in front of flush eyes).
                for (int s = -1; s <= 1; s += 2)
                {
                    b.Hoop(r.Head + new float3(s * 0.36f * hr, 0.10f * hr, 0.98f * hr), 0.22f * hr, 0.028f * hr, metHi);
                }
                b.BevelSlab(r.Head + new float3(-0.14f * hr, 0.10f * hr, 0.99f * hr),
                    r.Head + new float3(0.14f * hr, 0.10f * hr, 0.99f * hr), 0.036f * hr, 0.028f * hr, metHi, 0.24f);
            }
            else if (spec.Archetype.Kind == NpcArchetypeKind.None && style == 2)
            {
                // Hip brass lantern / scroll tube charm for townsfolk.
                b.Zone = ZoneSpine;
                glow.Zone = ZoneSpine;
                float3 lant = r.HipR + new float3(0.052f * h, -0.028f * h, 0.025f * h);
                b.Tube(lant - new float3(0f, 0.034f * h, 0f), lant + new float3(0f, 0.034f * h, 0f), 0.020f * h, 0.020f * h, metHi, metHi, 8);
                glow.Ball(lant, new float3(0.015f, 0.020f, 0.015f) * h, look.Glow, 6, 3);
            }
        }

        // ---- 3. Expanded Clash Royale Sculpted Hair Accents (Race-Weighted, Uncovered Scalp Only) ------------
        private static void DrawExpandedHairAccent(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, int style)
        {
            if (spec.Race == NpcRace.Skeleton || spec.Race == NpcRace.Automaton ||
                spec.Race == NpcRace.Mantid || spec.Race == NpcRace.Crabfolk ||
                spec.Race == NpcRace.Shrimpfolk || spec.Race == NpcRace.Lizardfolk)
            {
                return;
            }

            float hr = r.HeadR;
            Color hairHi = DressWarmTop(look.Hair, 0.12f);
            Color hairLo = DressCoolFold(look.Hair, 0.16f);
            Color metHi = DressWarmTop(look.Metal, 0.16f);

            b.Zone = ZoneHead;
            glow.Zone = ZoneHead;

            // Race-preferred hair silhouettes
            int pick = style;
            if (spec.Race == NpcRace.Dwarf || spec.Race == NpcRace.Orc) pick = style % 2 == 0 ? 4 : 0;
            else if (spec.Race == NpcRace.Elf || spec.Race == NpcRace.Angel) pick = style % 2 == 0 ? 2 : 3;
            else if (spec.Race == NpcRace.Starborn || spec.Race == NpcRace.Android) pick = style % 2 == 0 ? 5 : 1;

            switch (pick)
            {
                case 0:
                    // Swept heroic spiky fringe tufts.
                    b.PrismFin(r.Head + new float3(-0.32f * hr, 0.72f * hr, 0.68f * hr),
                        r.Head + new float3(0.08f * hr, 0.88f * hr, 0.62f * hr),
                        r.Head + new float3(-0.48f * hr, 0.36f * hr, 0.96f * hr), 0.12f * hr, hairHi);
                    b.PrismFin(r.Head + new float3(0.02f * hr, 0.86f * hr, 0.66f * hr),
                        r.Head + new float3(0.42f * hr, 0.70f * hr, 0.60f * hr),
                        r.Head + new float3(0.46f * hr, 0.42f * hr, 0.94f * hr), 0.11f * hr, hairHi);
                    break;
                case 1:
                    // High dynamic flared ponytail with metallic hair-cuff.
                    float3 pRoot = r.Head + new float3(0f, 0.56f * hr, -0.96f * hr);
                    b.Hoop(pRoot, 0.24f * hr, 0.065f * hr, metHi);
                    b.Tube(pRoot, pRoot + new float3(0f, -0.52f * hr, -0.46f * hr), 0.24f * hr, 0.32f * hr, hairHi, hairLo, 8);
                    b.Tube(pRoot + new float3(0f, -0.52f * hr, -0.46f * hr), pRoot + new float3(0f, -1.16f * hr, -0.32f * hr),
                        0.30f * hr, 0.08f * hr, hairLo, hairLo, 8);
                    break;
                case 2:
                    // Twin braided side plaits with metallic/accent hair-beads.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 bTop = r.Head + new float3(s * 0.82f * hr, 0.12f * hr, -0.38f * hr);
                        float3 bMid = bTop + new float3(s * 0.14f * hr, -0.58f * hr, 0.18f * hr);
                        float3 bBot = bMid + new float3(s * 0.06f * hr, -0.48f * hr, 0.14f * hr);
                        b.Tube(bTop, bMid, 0.18f * hr, 0.15f * hr, hairHi, hairLo, 7);
                        b.Hoop(bMid, 0.17f * hr, 0.048f * hr, metHi);
                        b.Tube(bMid, bBot, 0.15f * hr, 0.07f * hr, hairLo, hairLo, 7);
                    }
                    break;
                case 3:
                    // Regal side-swept noble wave + ornamental crown hairpin.
                    b.Tube(r.Head + new float3(-0.20f * hr, 0.86f * hr, 0.42f * hr),
                        r.Head + new float3(0.76f * hr, 0.48f * hr, 0.56f * hr), 0.24f * hr, 0.18f * hr, hairHi, hairLo, 8);
                    b.BevelSlab(r.Head + new float3(0.56f * hr, 0.62f * hr, 0.62f * hr),
                        r.Head + new float3(0.82f * hr, 0.50f * hr, 0.54f * hr), 0.10f * hr, 0.06f * hr, metHi, 0.26f);
                    break;
                case 4:
                    // Rugged warrior topknot / bun secured with a metallic hair-pin.
                    float3 bun = r.Head + new float3(0f, 1.04f * hr, -0.22f * hr);
                    b.Ball(bun, new float3(0.34f, 0.28f, 0.32f) * hr, hairHi, 9, 6);
                    b.Tube(bun + new float3(-0.48f * hr, 0f, 0f), bun + new float3(0.48f * hr, 0f, 0f), 0.042f * hr, 0.042f * hr, metHi, metHi, 6);
                    break;
                default:
                    // Asymmetric cyber/astral hair streak with subtle glowing highlight lock.
                    float3 streakA = r.Head + new float3(0.28f * hr, 0.84f * hr, 0.54f * hr);
                    float3 streakB = r.Head + new float3(0.76f * hr, 0.24f * hr, 0.66f * hr);
                    glow.Tube(streakA, streakB, 0.095f * hr, 0.045f * hr, look.Glow, look.Glow, 6);
                    break;
            }
        }

        // ---- 4. Race-Aware Flush Facial & Brow/Jaw Sculpting Accents (Zero Eye Protrusion) -------------------
        private static void DrawRaceFacialAccent(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, int style)
        {
            float hr = r.HeadR;
            b.Zone = ZoneHead;
            glow.Zone = ZoneHead;

            if (IsHeavyJawRace(spec.Race))
            {
                // Pronounced Clash Royale sculpted brow ridge for Dwarf / Orc / Oxhead / Werewolf.
                b.BevelSlab(r.Head + new float3(-0.56f * hr, 0.34f * hr, 0.88f * hr),
                    r.Head + new float3(0.56f * hr, 0.34f * hr, 0.88f * hr),
                    0.12f * hr, 0.08f * hr, DressCoolFold(look.Skin, 0.14f), 0.28f);
            }
            else if (spec.Race == NpcRace.Dragonkin || spec.Race == NpcRace.Lizardfolk)
            {
                // Subtle flush cheekbone scale plates.
                for (int s = -1; s <= 1; s += 2)
                {
                    b.BevelSlab(r.Head + new float3(s * 0.62f * hr, -0.14f * hr, 0.72f * hr),
                        r.Head + new float3(s * 0.78f * hr, -0.22f * hr, 0.58f * hr),
                        0.12f * hr, 0.04f * hr, DressWarmTop(look.Accent, 0.10f), 0.24f);
                }
            }
            else if (spec.Archetype.Kind == NpcArchetypeKind.AmateurBattler && style == 0)
            {
                // Flush heroic cheek war-paint stripes (strictly thin, zero protrusion).
                for (int s = -1; s <= 1; s += 2)
                {
                    b.BevelSlab(r.Head + new float3(s * 0.44f * hr, -0.16f * hr, 0.84f * hr),
                        r.Head + new float3(s * 0.66f * hr, -0.18f * hr, 0.74f * hr),
                        0.055f * hr, 0.018f * hr, look.Accent, 0.20f);
                }
            }
        }
    }
}
