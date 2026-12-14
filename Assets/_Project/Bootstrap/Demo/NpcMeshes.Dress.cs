using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;


namespace Cosmimera.Bootstrap.Demo
{
    public static partial class NpcMeshes
    {
        // ---- clothes -------------------------------------------------------------------------------------------


        // PA-21: Clash Royale miniature sculpture vertex-color helpers (zero extra shader pass / VRAM).
        // Warm golden top-plane lift & cool purple-indigo fold shadow keep chunky silhouettes legible at 6-12 m.
        private static Color DressWarmTop(Color c, float amount = 0.14f)
        {
            float k = math.saturate(amount);
            return new Color(
                math.saturate(c.r * (1f + k * 0.90f) + k * 0.10f),
                math.saturate(c.g * (1f + k * 0.65f) + k * 0.06f),
                math.saturate(c.b * (1f + k * 0.25f)),
                1f);
        }


        private static Color DressCoolFold(Color c, float amount = 0.22f)
        {
            float k = math.saturate(amount);
            Color cool = Color.Lerp(Shade(c, 1f - k * 0.85f), Hex(0x2A2044), k * 0.42f);
            cool.a = 1f;
            return cool;
        }


        /// <summary>The upper garment a resident wears: how far it falls below the hips (share of the leg), how much arm it
        /// covers (0 bare, 1 short, 2 long) and its ease over the trunk.</summary>
        /// <remarks>
        /// REQ: docs/design/characters.md#路人-npc. Pre: look drawn for spec. Post: hem in [0.02, 0.92]; sleeve in 0..2;
        /// fit in [1.07, 1.2]; a robe or coat has sleeve 2 unless a labourer; a wrap at most 1. Side effects: none.
        /// </remarks>
        internal static (float hem, int sleeve, float fit) UpperCutOf(in NpcSpec spec, in Look look)
        {
            (float hem, int sleeve, float fit) = look.UpperEra switch
            {
                ArchEra.Primal => (0.4f, 0, 1.12f),
                ArchEra.Agrarian => (0.42f, 1, 1.16f),
                ArchEra.Mercantile => (0.25f, 2, 1.15f),
                ArchEra.Industrial => (spec.Sex == NpcSex.Female ? 0.15f : 0.8f, 2, 1.14f),
                ArchEra.Steampunk => (0.6f, 2, 1.15f),
                ArchEra.Future => (0.06f, 2, 1.07f),
                _ => (0.5f, 1, 1.2f),
            };
            hem *= math.lerp(0.78f, 1.14f, spec.Textile01);
            switch (look.Cut)
            {
                case Cut.Robe:
                    hem = 0.9f;
                    sleeve = 2;
                    break;
                case Cut.Dress:
                    hem = math.min(hem, 0.2f);
                    break;
                case Cut.Coat:
                    hem = math.max(hem, 0.72f);
                    sleeve = 2;
                    fit = math.max(fit, 1.17f);
                    break;
                case Cut.Vest:
                    hem = math.min(hem, 0.12f);
                    break;
                case Cut.Wrap:
                    hem = 0.02f;
                    sleeve = math.min(sleeve, 1);
                    break;
            }


            if (spec.Role == NpcRole.Laborer)
            {
                sleeve = 0;
            }


            return (hem, sleeve, fit);
        }


        /// <summary>Boot height of a lower era as the share of ankle to knee / 1.6; 0 barefoot.</summary>
        /// <remarks>Pre: none. Post: in [0, 0.5]; 0 only for primal. Side effects: none.</remarks>
        internal static float BootOf(ArchEra low) => low switch
        {
            ArchEra.Primal => 0f,
            ArchEra.Agrarian => 0.12f,
            ArchEra.Mercantile => 0.5f,
            ArchEra.Steampunk => 0.5f,
            ArchEra.Future => 0.3f,
            ArchEra.Wasteland => 0.4f,
            _ => 0.15f,
        };


        /// <summary>Trouser ease over the leg in a lower era.</summary>
        /// <remarks>Pre: none. Post: 1.08 (mercantile, future) or 1.3. Side effects: none.</remarks>
        internal static float TrouserEaseOf(ArchEra low) => low == ArchEra.Mercantile || low == ArchEra.Future ? 1.08f : 1.3f;


        /// <summary>How far a skirt widens toward its hem.</summary>
        /// <remarks>Pre: look.Skirt. Post: 0.6 for a wrap; 1.2, 1.6 or 2 by the lower era otherwise. Side effects: none.</remarks>
        internal static float SkirtFlareOf(in Look look) =>
            look.Cut == Cut.Wrap ? 0.6f : look.LowerEra == ArchEra.Industrial ? 2f : look.LowerEra == ArchEra.Future ? 1.2f : 1.6f;


        /// <summary>Colour of the woven band at the top garment's hem: the cloth below the hip blended toward the accent,
        /// further the richer the textile.</summary>
        /// <remarks>
        /// REQ: characters.md#路人-npc (織邊).
        /// Pre: look drawn for spec. Post: opaque; Textile01 0 → 32 % of the way to the accent, 1 → 85 %. Side effects: none.
        /// </remarks>
        internal static Color HemBraidOf(in NpcSpec spec, in Look look)
        {
            Color lowTone = look.UpperEra == ArchEra.Wasteland ? Shade(look.Cloth2, 1.05f) : Shade(look.Cloth, 0.88f);
            Color braid = Color.Lerp(lowTone, look.Accent, math.lerp(0.32f, 0.85f, spec.Textile01));
            braid.a = 1f;
            return braid;
        }


        private static void Dress(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, ref Pcg32 rng)
        {
            float h = r.H;
            Color cloth = look.Cloth, cloth2 = look.Cloth2;
            bool robed = look.Cut == Cut.Robe;
            float legLen = r.Hip.y;


            (float hem, int sleeve, float fit) = UpperCutOf(spec, look);
            // Under a vest the arms show the shirt, not the vest's cloth.
            Color sleeveCloth = look.Cut == Cut.Vest ? cloth2 : cloth;


            // Lower garment first, so the upper one overlaps its waistband.
            ArchEra low = look.LowerEra;
            bool bareLegs = low == ArchEra.Primal && !look.Skirt;
            Color legCloth = low == ArchEra.Future ? cloth : cloth2;
            float boot = spec.Archetype.Kind == NpcArchetypeKind.VillainGrunt ? 0.64f
                : spec.Archetype.Kind == NpcArchetypeKind.AmateurBattler ? math.max(0.45f, BootOf(low))
                : BootOf(low);
            Color bootTone = spec.Archetype.Kind == NpcArchetypeKind.VillainGrunt ? Hex(BhObsidianHex)
                : low == ArchEra.Future ? Shade(cloth2, 0.9f) : look.Leather;
            for (int s = -1; s <= 1; s += 2)
            {
                float3 hip = s < 0 ? r.HipL : r.HipR, knee = s < 0 ? r.KneeL : r.KneeR, ankle = s < 0 ? r.AnkleL : r.AnkleR;
                b.Leg = s;
                if (!bareLegs && !look.Skirt)
                {
                    float loose = TrouserEaseOf(low);
                    // Same nodes as the leg beneath (Flesh), each scaled by the cut's ease, so cloth clears flesh everywhere.
                    float3 thigh = math.lerp(hip, knee, 0.32f), calf = math.lerp(knee, ankle, 0.3f), cuffAt = math.lerp(knee, ankle, 0.9f);
                    float kneeCloth = math.max(r.KneeRad, r.CalfR) * loose;
                    float cuffR = math.lerp(r.CalfR, r.AnkleRad, 0.6f / 0.7f) * loose * 1.1f;
                    b.Tube(hip, thigh, r.ThighR * loose, r.ThighMidR * loose, DressWarmTop(legCloth, 0.08f), legCloth, 7);
                    b.Tube(thigh, knee, r.ThighMidR * loose, kneeCloth, legCloth, DressCoolFold(legCloth, 0.12f), 7);
                    // The two trouser segments diverge at bent knees, exposing the joint beneath.
                    b.Ball(knee, new float3(kneeCloth), DressCoolFold(legCloth, 0.12f), 8, 5);
                    b.Tube(knee, calf, kneeCloth, r.CalfR * loose, DressCoolFold(legCloth, 0.12f), DressCoolFold(legCloth, 0.20f), 7);
                    b.Tube(calf, cuffAt, r.CalfR * loose, cuffR, DressCoolFold(legCloth, 0.20f), DressCoolFold(legCloth, 0.28f), 7);
                }


                if (boot > 0f)
                {
                    float3 top = math.lerp(ankle, knee, boot * 1.6f);
                    b.Tube(top, ankle - new float3(0f, 0.02f * h, 0f), r.LegR * 1.22f, r.LegR * 0.89f,
                        DressWarmTop(bootTone, 0.08f), DressCoolFold(bootTone, 0.22f), 7);
                    float3 fold = math.lerp(top, ankle, 0.22f);
                    b.Tube(top, fold, r.LegR * 1.38f, r.LegR * 1.30f,
                        DressWarmTop(bootTone, 0.22f), DressCoolFold(bootTone, 0.32f), 8);
                    float foot = r.LegR * 1.38f;
                    b.Leg = 2 * s;
                    float3 sole = new float3(ankle.x, 0f, ankle.z + foot * 0.45f);
                    b.Loft(new[]
                    {
                        new Ring(sole, foot * 0.94f, foot * 1.32f, Shade(bootTone, 0.46f)),
                        new Ring(sole + new float3(0f, foot * 0.22f, 0f), foot, foot * 1.38f, Shade(bootTone, 0.62f)),
                        new Ring(sole + new float3(0f, foot * 0.34f, 0f), foot, foot * 1.38f, bootTone),
                        new Ring(sole + new float3(0f, foot * 0.78f, 0f), foot * 0.92f, foot * 1.27f, DressWarmTop(bootTone)),
                        new Ring(sole + new float3(0f, foot, -foot * 0.24f), foot * 0.72f, foot * 0.84f, bootTone),
                    }, 10, true, true);
                }
            }


            b.Leg = 0;
            b.ClothHipWidth = r.HipR.x;
            // A full length robe carries its own flare and braid. A second skirt cuts through its folds.
            if (look.Skirt && !robed)
            {
                float fall = look.Fall;
                float flare = SkirtFlareOf(look);
                Color skirt = look.Cut == Cut.Wrap ? look.Accent : cloth2;
                float skirtX = math.abs(r.HipR.x) + math.max(r.LegR * 1.5f, r.ThighR * 1.2f), skirtZ = math.max(r.TrunkZ * 1.1f, math.max(r.LegR * 1.6f, r.ThighR * 1.3f));
                // PA-21: Warm sunlit waist rim transitioning to cool purple/indigo fold shadow at the flared hem.
                b.Loft(new[]
                {
                    new Ring(r.Hip + new float3(0f, 0.03f * h, 0f), skirtX * 0.95f, skirtZ * 0.95f, DressWarmTop(skirt, 0.10f)),
                    new Ring(r.Hip - new float3(0f, legLen * fall * 0.45f, 0f), skirtX * (1f + 0.3f * flare * 0.45f),
                        skirtZ * (1.1f + 0.5f * flare * 0.45f), DressCoolFold(skirt, 0.12f)),
                    new Ring(new float3(0f, legLen * (1f - fall), 0f), skirtX * (1f + 0.3f * flare), skirtZ * (1.1f + 0.5f * flare),
                        DressCoolFold(skirt, 0.28f)),
                }, 24, false, true, 0f, look.Cut == Cut.Wrap ? 0.04f : 0.09f);
            }


            // The trunk of the upper garment.
            float3 hemAt = r.Hip - new float3(0f, legLen * hem, 0f);
            float hemFlare = 1f + hem * 0.5f;
            // Cloth hangs outside the legs it covers: never narrower than the thighs (plus their trousers) at the hip.
            float thighX = math.abs(r.HipR.x) + math.max(r.LegR * 1.75f, r.ThighR * 1.38f), thighZ = math.max(r.LegR * 1.9f, r.ThighR * 1.5f);
            Color lowTone = look.UpperEra == ArchEra.Wasteland ? Shade(cloth2, 1.05f) : Shade(cloth, 0.88f);
            float hemX = math.max(r.TrunkX * 0.9f * fit * hemFlare, thighX * (1f + 0.12f * hem));
            float hemZ = math.max(r.TrunkZ * 1.05f * fit * hemFlare, thighZ);
            if (robed)
            {
                float flare = SkirtFlareOf(look);
                hemX = math.max(hemX, thighX * (1f + 0.3f * flare));
                hemZ = math.max(hemZ, thighZ * (1.1f + 0.5f * flare));
            }
            float border = math.lerp(0.07f, 0.32f, spec.Textile01);
            Color braid = HemBraidOf(spec, look);
            b.Loft(new[]
            {
                new Ring(hemAt, hemX, hemZ, DressCoolFold(braid, 0.30f)),
                new Ring(math.lerp(hemAt, r.Hip, border * 0.74f), hemX, hemZ, DressWarmTop(braid, 0.06f)),
                new Ring(math.lerp(hemAt, r.Hip, border), hemX, hemZ, DressCoolFold(lowTone, 0.32f)),
                new Ring(r.Hip, math.max(r.HipX * fit, thighX), math.max(r.HipZ * 1.04f * fit, thighZ),
                    look.UpperEra == ArchEra.Wasteland ? DressCoolFold(lowTone, 0.12f) : DressCoolFold(cloth, 0.12f)),
                new Ring(r.Waist, r.WaistX * 1.04f * fit, r.WaistZ * 1.06f * fit, DressCoolFold(cloth, 0.24f)),
                new Ring(r.Chest - r.Fwd * (0.045f * h), r.ChestX * fit, r.ChestZ * 1.08f * fit, DressWarmTop(cloth, 0.07f)),
                new Ring(r.Chest + new float3(0f, 0.006f * h, 0f), r.ChestX * 0.86f * fit, r.ChestZ * 0.90f * fit, DressWarmTop(cloth, 0.15f)),
            }, 16, true, false, math.lerp(0.025f, 0.085f, spec.Textile01), 0.045f);
            b.ClothHipWidth = 0f;
            // PA-21: Chunky Supercell belt + beveled front buckle for strong 6-12 m waist break.
            float3 beltAt = math.lerp(r.Hip, r.Waist, 0.6f);
            float beltZ = math.lerp(r.HipZ, r.WaistZ, 0.55f) * 1.12f * fit;
            float beltX = math.lerp(r.HipX, r.WaistX, 0.55f) * 1.08f * fit;
            b.Hoop(beltAt, beltX, 0.020f * h, DressWarmTop(look.Leather, 0.08f), beltZ);
            float3 buckleAt = beltAt + new float3(0f, 0f, beltZ + 0.014f * h);
            b.BevelSlab(buckleAt - new float3(0f, 0.022f * h, 0f), buckleAt + new float3(0f, 0.022f * h, 0f),
                0.056f * h, 0.022f * h, DressWarmTop(look.Metal, 0.14f), 0.26f);
            float3 inset = buckleAt + new float3(0f, 0f, 0.011f * h);
            b.BevelSlab(inset - new float3(0f, 0.010f * h, 0f), inset + new float3(0f, 0.010f * h, 0f),
                0.032f * h, 0.006f * h, Shade(look.Leather, 0.60f));


            for (int s = -1; s <= 1; s += 2)
            {
                b.Zone = s < 0 ? ZoneArmL : ZoneArmR;
                float3 shoulder = s < 0 ? r.ShoulderL : r.ShoulderR, elbow = s < 0 ? r.ElbowL : r.ElbowR, hand = s < 0 ? r.HandL : r.HandR;
                int cover = look.UpperEra == ArchEra.Wasteland && s > 0 ? 2 : sleeve;
                if (cover >= 1)
                {
                    b.Tube(shoulder, cover == 1 ? math.lerp(shoulder, elbow, 0.75f) : elbow, r.ArmR * 1.68f, r.ArmR * 1.24f,
                        DressWarmTop(sleeveCloth, 0.08f), DressCoolFold(sleeveCloth, 0.14f), 6);
                    b.Ball(shoulder, new float3(r.ArmR * (look.UpperEra == ArchEra.Mercantile ? 2.25f : 1.65f)),
                        DressWarmTop(sleeveCloth, 0.16f), 10, 6);
                }


                if (cover >= 2)
                {
                    float cuff = look.Piece && look.PieceRegion == ArchRegion.Twilight ? 2.65f : robed ? 1.95f : 1.18f;
                    b.Tube(elbow, math.lerp(elbow, hand, 0.88f), r.ArmR * 1.28f, r.ArmR * cuff,
                        DressCoolFold(sleeveCloth, 0.14f), DressCoolFold(sleeveCloth, 0.32f), 8);
                    b.Tube(math.lerp(elbow, hand, 0.77f), math.lerp(elbow, hand, 0.90f),
                        r.ArmR * (cuff + 0.12f), r.ArmR * (cuff + 0.08f),
                        DressWarmTop(braid, 0.12f), DressCoolFold(braid, 0.22f), 8);
                }
            }
            b.Zone = ZoneDefault;


            Overgarment(b, spec, r, look, fit, hem);
            float3 front = r.Chest + new float3(0f, -0.07f * h, r.TrunkZ * 1.1f * fit);
            switch (look.UpperEra)
            {
                case ArchEra.Primal:
                    for (int i = -2; i <= 2; i++)
                    {
                        b.Ball(r.Chest + new float3(i * 0.028f * h, -0.02f * h - 0.006f * h * (4 - i * i), r.TrunkZ * fit), new float3(0.013f * h),
                            DressWarmTop(look.Bone, 0.08f), 5, 3);
                    }


                    break;
                case ArchEra.Industrial:
                case ArchEra.Steampunk:
                    for (int i = 0; i < 3; i++)
                    {
                        b.Ball(front - new float3(0f, i * 0.045f * h, -0.004f * h * i), new float3(0.012f * h), DressWarmTop(look.Metal, 0.12f), 5, 3);
                    }


                    if (look.UpperEra == ArchEra.Steampunk)
                    {
                        b.Ball(r.ShoulderL + new float3(0f, 0.018f * h, 0f), new float3(r.ArmR * 2.4f, r.ArmR * 1.7f, r.ArmR * 2.4f),
                            DressWarmTop(look.Metal, 0.12f), 7, 4, -0.1f);
                    }


                    break;
                case ArchEra.Future:
                    // Future clothes do not glow (user, 2026-11-27): the chest plate is the era's pale metal.
                    // PA-21: Upgraded zero-thickness Panel to chamfered BevelSlab chest emblem catching crisp top highlights.
                    b.BevelSlab(front + new float3(0f, -0.024f * h, 0.008f * h), front + new float3(0f, 0.036f * h, 0.008f * h),
                        0.074f * h, 0.018f * h, DressWarmTop(look.Metal, 0.14f), 0.26f);
                    break;
                case ArchEra.Wasteland:
                    // A scarf worth more than the coat: wound thick, one end left to hang.
                    b.Hoop(r.Neck + new float3(0f, -0.005f * h, 0f), r.HeadR * 0.78f, 0.028f * h, DressWarmTop(look.Accent, 0.10f));
                    b.Tube(r.Neck + new float3(r.HeadR * 0.5f, 0f, r.HeadR * 0.5f), r.Neck + new float3(r.HeadR * 0.7f, -0.2f * h, r.HeadR * 0.7f),
                        0.024f * h, 0.015f * h, DressWarmTop(look.Accent, 0.10f), DressCoolFold(look.Accent, 0.26f), 5);
                    b.Ball(r.ShoulderR + new float3(0f, 0.022f * h, 0f), new float3(r.ArmR * 2.5f, r.ArmR * 1.55f, r.ArmR * 2.5f),
                        DressWarmTop(Hex(0x3A3632), 0.08f), 7, 4, -0.1f);
                    break;
            }


            if (look.Piece)
            {
                Signature(b, glow, spec, r, look, fit);
            }


            if (spec.Race == NpcRace.Vampire)
            {
                // Cape with a standing collar: the silhouette is the race.
                Cape(b, r, Hex(0x231B29), Hex(0x942432), 0.9f, true);
            }


            if (spec.Archetype.Kind == NpcArchetypeKind.AmateurBattler)
            {
                DrawAmateurBattlerKit(b, glow, spec, r, look, fit);
            }
            else if (spec.Archetype.Kind == NpcArchetypeKind.VillainGrunt)
            {
                DrawVillainGruntKit(b, glow, spec, r, look, fit);
            }
            else if (look.Hat && !RoleHat(spec.Role))
            {
                b.Zone = ZoneHead;
                glow.Zone = ZoneHead;
                Headwear(b, glow, spec, r, look, ref rng);
                b.Zone = ZoneDefault;
                glow.Zone = ZoneDefault;
            }
            DrawExpandedAppearanceVariants(b, glow, spec, r, look, fit);
        }


        // The pieces that make a cut read from across a square: lapels, a poncho's wide shoulders, a vest's open front,
        // a wrap's sash.
        private static void Overgarment(Fig b, in NpcSpec spec, in Rig r, in Look look, float fit, float hem)
        {
            float h = r.H;
            float front = r.TrunkZ * 1.12f * fit;
            switch (look.Cut)
            {
                case Cut.Coat:
                {
                    // PA-21: Chunky beveled coat lapels replacing zero-thickness Panel triangles for Supercell readability.
                    Color lining = DressWarmTop(Shade(look.Cloth2, 0.95f), 0.10f);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 low = r.Chest + new float3(s * 0.024f * h, -0.14f * h, front + 0.010f * h);
                        float3 top = r.Neck + new float3(s * r.HeadR * 0.56f, -0.015f * h, r.TrunkZ * 0.82f + 0.008f * h);
                        b.BevelSlab(low, top, r.TrunkX * 0.30f, 0.018f * h, lining, 0.24f);
                    }


                    // An open coat parts below the belt: a dark beveled recess where the trousers show through.
                    float3 hemAt = r.Hip - new float3(0f, r.Hip.y * hem, 0f);
                    b.BevelSlab(hemAt + new float3(0f, 0.005f * h, front * 1.24f),
                        math.lerp(r.Hip, r.Waist, 0.6f) + new float3(0f, -0.01f * h, front * 1.03f),
                        0.095f * h, 0.012f * h, DressCoolFold(look.Cloth2, 0.44f), 0.18f);
                    break;
                }
                case Cut.Mantle:
                {
                    // A poncho slopes from the collar over the shoulders and falls straight past the hips: the slope
                    // and the long fall are what read as cloth, a wide drum at the waist reads as a barrel.
                    // PA-21: Broadened heroic shoulder mantle silhouette + warm top highlights & cool indigo hem folds.
                    Color tone = spec.Textile01 > 0.5f ? look.Accent : look.Cloth2;
                    float wide = r.TrunkX * fit + r.ArmR * 2.15f;
                    float deep = r.TrunkZ * 1.42f * fit;
                    float3 hemAt = r.Hip - new float3(0f, 0.08f * h, 0f);
                    b.Loft(new[]
                    {
                        // Cloth falling from the shoulders over the arms: widest and lowest at the sides, closer to the
                        // body front and back, so from the front it is a triangle rather than a drum.
                        new Ring(hemAt, wide * 1.18f, deep * 1.06f, DressCoolFold(tone, 0.30f), 0.1f * h),
                        new Ring(math.lerp(hemAt, r.Chest, 0.12f), wide * 1.16f, deep * 1.06f, DressWarmTop(look.Accent, 0.08f), 0.09f * h),
                        new Ring(math.lerp(hemAt, r.Chest, 0.2f), wide * 1.13f, deep * 1.05f, DressCoolFold(tone, 0.16f), 0.08f * h),
                        new Ring(math.lerp(hemAt, r.Chest, 0.7f), wide * 1.05f, deep * 1.03f, tone, 0.025f * h),
                        new Ring(r.Chest - new float3(0f, 0.035f * h, 0f), wide, deep, DressWarmTop(tone, 0.08f)),
                        // The shoulder slope: without it the top is a flat lid and the whole poncho reads as a drum.
                        new Ring(r.Chest + new float3(0f, 0.012f * h, 0f), wide * 0.74f, deep * 0.87f, DressWarmTop(tone, 0.14f)),
                        new Ring(math.lerp(r.Chest, r.Neck, 0.55f), r.HeadR * 0.98f, r.HeadR * 0.92f, DressWarmTop(tone, 0.18f)),
                    }, 24, false, false, 0f, 0.07f);
                    b.Hoop(math.lerp(r.Chest, r.Neck, 0.55f), r.HeadR * 0.96f, 0.018f * h, DressWarmTop(look.Accent, 0.12f), r.HeadR * 0.90f);
                    break;
                }
                case Cut.Vest:
                    // PA-21: Chunky beveled vest fronts replacing thin Slabs.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.BevelSlab(math.lerp(r.Hip, r.Waist, 0.3f) + new float3(s * r.TrunkX * 0.5f, 0f, front * r.Belly),
                            r.Chest + new float3(s * r.TrunkX * 0.42f, 0.0f, front),
                            r.TrunkX * 0.54f, 0.024f * h, DressCoolFold(look.Cloth, 0.16f), 0.24f);
                    }


                    break;
                case Cut.Wrap:
                    // Bare shoulder on one side, the cloth over the other: the oldest way to wear a length of cloth.
                    b.Tube(r.ShoulderR + new float3(-0.01f * h, 0.015f * h, 0f), r.HipL + new float3(0f, 0.04f * h, r.TrunkZ * 0.5f),
                        0.052f * h, 0.046f * h, DressWarmTop(look.Accent, 0.10f), DressCoolFold(look.Accent, 0.24f), 6);
                    break;
            }
        }


        // What a region is known for wearing, whatever the era.
        private static void Signature(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, float fit)
        {
            float h = r.H, hr = r.HeadR;
            switch (look.PieceRegion)
            {
                case ArchRegion.Verdant:
                    // PA-21: Thickened Supercell shoulder cape with warm crown highlight, cool indigo hem fold & beveled clasp.
                    b.Loft(new[]
                    {
                        new Ring(r.Chest - new float3(0f, 0.135f * h, 0f), r.TrunkX * 1.15f * fit + r.ArmR * 2.4f, r.TrunkZ * 1.58f * fit, DressCoolFold(look.Accent, 0.30f)),
                        new Ring(r.Chest - new float3(0f, 0.035f * h, 0f), r.TrunkX * 1.10f * fit + r.ArmR * 2.1f, r.TrunkZ * 1.44f * fit, DressCoolFold(look.Accent, 0.12f)),
                        new Ring(r.Chest + new float3(0f, 0.012f * h, 0f), (r.TrunkX * 1.10f * fit + r.ArmR * 2.1f) * 0.76f, r.TrunkZ * 1.18f * fit, DressWarmTop(look.Accent, 0.08f)),
                        new Ring(math.lerp(r.Chest, r.Neck, 0.5f), r.TrunkX * 0.58f * fit, r.TrunkZ * 0.88f * fit, DressWarmTop(look.Accent, 0.16f)),
                    }, 20, false, false, 0f, 0.08f);
                    b.Hoop(math.lerp(r.Chest, r.Neck, 0.48f), r.TrunkX * 0.60f * fit, 0.018f * h, DressWarmTop(look.Accent, 0.14f), r.TrunkZ * 0.90f * fit);
                    b.BevelSlab(r.Chest + new float3(0f, -0.015f * h, r.TrunkZ * 1.15f * fit),
                        r.Chest + new float3(0f, 0.020f * h, r.TrunkZ * 1.10f * fit),
                        0.044f * h, 0.020f * h, DressWarmTop(look.Metal, 0.14f), 0.26f);
                    b.Ball(r.Neck + new float3(0f, 0f, -hr * 0.9f), new float3(0.75f, 0.6f, 0.65f) * hr, DressCoolFold(look.Accent, 0.14f), 12, 6);
                    break;
                case ArchRegion.Lava:
                    // A sash from shoulder to hip and a brow band, both the colour of the forge.
                    b.Tube(r.ShoulderL + new float3(0.02f * h, 0.01f * h, 0f), r.HipR + new float3(0.01f * h, 0.02f * h, r.TrunkZ * 0.6f),
                        0.036f * h, 0.034f * h, DressWarmTop(look.Accent, 0.12f), DressCoolFold(look.Accent, 0.24f), 5);
                    b.Zone = ZoneHead;
                    b.Hoop(r.Head + new float3(0f, 0.35f * hr, 0f), hr * 0.99f, 0.016f * h, DressWarmTop(look.Accent, 0.10f));
                    b.Zone = ZoneDefault;
                    break;
                case ArchRegion.Ice:
                    b.Hoop(r.Neck + new float3(0f, -0.008f * h, 0f), r.TrunkX * 0.75f * fit, 0.038f * h, DressWarmTop(Hex(0xEFEBE2), 0.08f), r.TrunkZ * 1.08f * fit);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Zone = s < 0 ? ZoneHandL : ZoneHandR;
                        b.Ball(s < 0 ? r.HandL : r.HandR, new float3(r.ArmR * 1.65f), Shade(look.Leather, 1.25f), 6, 4);
                    }
                    b.Zone = ZoneDefault;


                    break;
                case ArchRegion.Storm:
                    Cape(b, r, Shade(look.Accent, 0.9f), Shade(look.Accent, 0.7f), 0.75f, false);
                    break;
                case ArchRegion.Crystal:
                    b.Hoop(math.lerp(r.Hip, r.Waist, 0.6f), r.TrunkX * 0.94f * fit, 0.030f * h, DressWarmTop(look.Accent, 0.10f), r.TrunkZ * 1.13f * fit);
                    b.Tube(r.HipL + new float3(0f, 0.03f * h, r.TrunkZ * fit), r.HipL + new float3(-0.01f * h, -0.2f * h, r.TrunkZ * fit),
                        0.026f * h, 0.034f * h, DressWarmTop(look.Accent, 0.08f), DressCoolFold(look.Accent, 0.24f), 5);
                    glow.Zone = ZoneHead;
                    glow.Ball(r.Head + new float3(0f, 0.42f * hr, 0.9f * hr), new float3(0.12f, 0.14f, 0.07f) * hr, look.Glow, 5, 3);
                    glow.Zone = ZoneDefault;
                    break;
                // REQ: characters.md#外觀 (Q-A30) — the newer planets' signature pieces; a head wrap or turban only on a
                // bare head, so it never fights the era's hat.
                case ArchRegion.Ocean:
                {
                    // A sarong tied at the waist, its knot and two short tails at the front left; a head cloth.
                    float3 waist = math.lerp(r.Hip, r.Waist, 0.4f);
                    b.Hoop(waist, r.TrunkX * 0.96f * fit, 0.034f * h, DressWarmTop(look.Accent, 0.08f), r.TrunkZ * 1.13f * fit);
                    float3 knot = waist + new float3(-r.TrunkX * 0.35f * fit, 0f, r.TrunkZ * 1.13f * fit);
                    b.Ball(knot, new float3(0.026f, 0.024f, 0.020f) * h, DressCoolFold(look.Accent, 0.22f), 8, 5);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Tube(knot, knot + new float3(s * 0.012f * h, -0.11f * h, 0.006f * h), 0.014f * h, 0.010f * h,
                            look.Accent, DressCoolFold(look.Accent, 0.22f), 5);
                    }


                    if (!look.Hat)
                    {
                        b.Zone = ZoneHead;
                        b.Hoop(r.Head + new float3(0f, 0.42f * hr, 0f), hr * 1.02f, 0.06f * hr * 2.2f, DressWarmTop(Shade(look.Cloth2, 0.95f), 0.08f));
                        b.Ball(r.Head + new float3(0f, 0.5f * hr, -0.85f * hr), new float3(0.22f, 0.18f, 0.16f) * hr, DressCoolFold(look.Cloth2, 0.18f), 8, 5);
                        b.Zone = ZoneDefault;
                    }


                    switch (look.UpperEra)
                    {
                        case ArchEra.Primal:
                            Necklace(b, r, fit, 7, Hex(0xF2EAD8));
                            break;
                        case ArchEra.Steampunk:
                            Buttons(b, r, fit, look.Metal);
                            break;
                        case ArchEra.Wasteland:
                            // A fishing net thrown over the shoulders.
                            Cape(b, r, Hex(0x6A7A70), Hex(0x4A5A50), 0.45f, false);
                            break;
                    }


                    break;
                }
                case ArchRegion.Gale:
                {
                    // A wide beaded collar lying flat on the shoulders: three rings, alternating accent and the second cloth.
                    // Worn until the shirt-and-trousers age; after it the wind decides what goes on the shoulders.
                    if (look.UpperEra <= ArchEra.Mercantile || look.UpperEra == ArchEra.Future || look.UpperEra == ArchEra.Ancient)
                    {
                        for (int k = 0; k < 3; k++)
                        {
                            float3 at = r.Neck + new float3(0f, -(0.012f + 0.015f * k) * h, 0f);
                            Color bead = k == 1 ? DressWarmTop(look.Cloth2, 0.08f) : k == 2 ? DressCoolFold(look.Accent, 0.24f) : DressWarmTop(look.Accent, 0.12f);
                            b.Hoop(at, r.TrunkX * (0.64f + 0.12f * k) * fit, 0.015f * h, bead, r.TrunkZ * (0.97f + 0.1f * k) * fit);
                        }
                    }


                    switch (look.UpperEra)
                    {
                        case ArchEra.Primal:
                            Cape(b, r, Shade(look.Leather, 1.3f), Shade(look.Leather, 1.1f), 0.4f, false);
                            break;
                        case ArchEra.Steampunk:
                            Cape(b, r, look.Leather, Shade(look.Leather, 0.8f), 0.8f, true);
                            break;
                        case ArchEra.Wasteland:
                            Cape(b, r, Hex(0xC8A878), Hex(0x9A7A58), 0.85f, true);
                            break;
                    }


                    break;
                }
                case ArchRegion.Radiant:
                {
                    // A long shawl over the left shoulder to the right hip, its end hanging down the back; a turban.
                    b.Tube(r.ShoulderL + new float3(0f, 0.015f * h, 0f), r.HipR + new float3(0f, 0.03f * h, r.TrunkZ * 0.65f),
                        0.052f * h, 0.042f * h, DressWarmTop(look.Accent, 0.10f), DressCoolFold(look.Accent, 0.22f), 6);
                    float3 back = r.ShoulderL + new float3(0f, 0.01f * h, -r.TrunkZ * 0.8f);
                    b.Tube(back, back + new float3(0.01f * h, -0.24f * h, -0.02f * h), 0.046f * h, 0.036f * h,
                        DressCoolFold(look.Accent, 0.14f), DressCoolFold(look.Accent, 0.30f), 6);
                    if (!look.Hat)
                    {
                        b.Zone = ZoneHead;
                        b.Ball(r.Head + new float3(0f, 0.56f * hr, -0.05f * hr), new float3(1.12f, 0.68f, 1.14f) * hr, DressWarmTop(Shade(look.Cloth2, 0.97f), 0.08f), 12, 6);
                        b.Ball(r.Head + new float3(0f, 0.64f * hr, 0.98f * hr), new float3(0.12f, 0.14f, 0.08f) * hr, DressWarmTop(look.Accent, 0.14f), 6, 4);
                        b.Zone = ZoneDefault;
                    }


                    if (look.UpperEra == ArchEra.Future)
                    {
                        // Fibre-optic thread along the shawl's edge.
                        glow.Tube(r.ShoulderL + new float3(0f, 0.03f * h, 0.01f * h), r.HipR + new float3(0f, 0.05f * h, r.TrunkZ * 0.75f),
                            0.008f * h, 0.008f * h, look.Glow, look.Glow, 4);
                    }
                    else if (look.UpperEra == ArchEra.Steampunk)
                    {
                        Buttons(b, r, fit, look.Metal);
                    }


                    break;
                }
                case ArchRegion.Metropolis:
                {
                    if (MetropolisPiece(b, r, look, fit))
                    {
                        break;
                    }


                    // PA-21: Thickened stand collar + beveled shoulder straps for crisp urban silhouette.
                    b.Tube(r.Neck - new float3(0f, 0.022f * h, 0f), r.Neck + new float3(0f, 0.018f * h, 0f), r.NeckR * 1.42f * fit,
                        r.NeckR * 1.38f * fit, DressCoolFold(look.Cloth, 0.22f), DressWarmTop(look.Cloth, 0.08f), 10);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                        float3 inner = math.lerp(r.Neck, sh, 0.35f) + new float3(0f, 0.006f * h, 0f);
                        b.BevelSlab(inner, sh + new float3(0f, 0.012f * h, 0f), 0.042f * h, 0.016f * h, DressWarmTop(look.Accent, 0.12f), 0.24f);
                    }


                    b.Zone = ZoneHead;
                    float3 ear = r.Head + new float3(r.HipR.x > r.Hip.x ? hr * 0.98f : -hr * 0.98f, 0f, 0f);
                    b.Ball(ear, new float3(0.15f, 0.22f, 0.19f) * hr, Hex(0x2A2E36), 8, 5);
                    b.Tube(ear + new float3(0f, -0.08f * hr, 0.08f * hr), ear + new float3(0f, -0.45f * hr, 0.55f * hr), 0.028f * hr,
                        0.022f * hr, Hex(0x2A2E36), Hex(0x2A2E36), 4);
                    b.Zone = ZoneDefault;
                    break;
                }
                default:
                    // Twilight: wide sleeves are cut in Dress; here the sash knot and a hip lantern for the long dusk.
                    b.Hoop(math.lerp(r.Hip, r.Waist, 0.7f), r.TrunkX * 0.93f * fit, 0.028f * h, DressWarmTop(look.Accent, 0.08f), r.TrunkZ * 1.11f * fit);
                    float3 hang = r.HipR + new float3(r.TrunkX * 0.35f, -0.03f * h, r.TrunkZ * 0.5f);
                    b.Tube(hang, hang - new float3(0f, 0.07f * h, 0f), 0.006f * h, 0.006f * h, look.Leather, look.Leather, 4);
                    glow.Ball(hang - new float3(0f, 0.1f * h, 0f), new float3(0.034f, 0.044f, 0.034f) * h, look.Glow, 6, 4);
                    break;
            }
        }


        // ---- the four newer planets' own era looks ------------------------------------------------------------
        // REQ: docs/design/planet-world.md#四星球時代造型 (Q-A34–Q-A37). None of these draw from the look's random stream,
        // so the first six planets' residents are unchanged to the vertex.


        private enum PlanetHat
        {
            None,
            Conical,       // a broad woven cone (non la / salakot)
            GlassCone,     // the same cone in clear polymer
            BoatBrim,      // a low wide-brimmed boatman's hat
            HeadWrap,      // cloth wound low around the head
            Turban,
            SmartWrap,     // a head wrap with a woven-in light thread
            SandMask,      // hood, goggles and a cloth over mouth and nose
            FlatCap,
            TopHat,
            TopHatGoggles,
        }


        private static PlanetHat PlanetHatOf(in Look look)
        {
            ArchEra era = look.HeadEra;
            switch (look.PieceRegion)
            {
                case ArchRegion.Ocean:
                    return era switch
                    {
                        ArchEra.Agrarian or ArchEra.Industrial => PlanetHat.Conical,
                        ArchEra.Mercantile => PlanetHat.BoatBrim,
                        ArchEra.Future => PlanetHat.GlassCone,
                        _ => PlanetHat.None,
                    };
                case ArchRegion.Gale:
                    return era switch
                    {
                        ArchEra.Agrarian => PlanetHat.HeadWrap,
                        ArchEra.Mercantile => PlanetHat.Turban,
                        ArchEra.Future => PlanetHat.SmartWrap,
                        ArchEra.Wasteland => PlanetHat.SandMask,
                        _ => PlanetHat.None,
                    };
                case ArchRegion.Radiant:
                    return era is ArchEra.Agrarian or ArchEra.Mercantile or ArchEra.Industrial ? PlanetHat.Turban : PlanetHat.None;
                case ArchRegion.Metropolis:
                    return era switch
                    {
                        ArchEra.Agrarian => PlanetHat.FlatCap,
                        ArchEra.Mercantile => PlanetHat.TopHat,
                        ArchEra.Steampunk => PlanetHat.TopHatGoggles,
                        _ => PlanetHat.None,
                    };
                default:
                    return PlanetHat.None;
            }
        }


        private static void DrawPlanetHat(Fig b, Fig glow, PlanetHat hat, in Rig r, in Look look)
        {
            float3 c = r.Head;
            float hr = r.HeadR, h = r.H;
            float3 crown = c + new float3(0f, 0.55f * hr, -0.05f * hr);
            switch (hat)
            {
                case PlanetHat.Conical:
                case PlanetHat.GlassCone:
                {
                    // PA-21: Beveled thick conical hat rim + warm sunlit peak and cool indigo underside shadow.
                    Color tone = hat == PlanetHat.GlassCone ? Hex(0xCFEFF5) : Hex(0xD8C08A);
                    float3 rim = c + new float3(0f, 0.45f * hr, 0f);
                    b.Loft(new[]
                    {
                        new Ring(rim - new float3(0f, 0.05f * hr, 0f), hr * 2.24f, hr * 2.24f, DressCoolFold(tone, 0.26f)),
                        new Ring(rim + new float3(0f, 0.06f * hr, 0f), hr * 2.38f, hr * 2.38f, tone),
                        new Ring(rim + new float3(0f, 0.18f * hr, 0f), hr * 1.94f, hr * 1.94f, DressWarmTop(tone, 0.08f)),
                        new Ring(rim + new float3(0f, 1.18f * hr, 0f), hr * 0.10f, hr * 0.10f, DressWarmTop(tone, 0.18f)),
                    }, 14, true, true);
                    break;
                }
                case PlanetHat.BoatBrim:
                    Brim(b, crown + new float3(0f, 0.1f * hr, 0f), hr * 1.82f, hr * 0.90f, hr * 0.62f, Hex(0xC8B080), look.Accent);
                    break;
                case PlanetHat.HeadWrap:
                case PlanetHat.SmartWrap:
                    b.Ball(c + new float3(0f, 0.40f * hr, -0.05f * hr), new float3(1.14f, 0.78f, 1.16f) * hr, DressWarmTop(look.Accent, 0.08f), 12, 6);
                    b.Ball(c + new float3(0.55f * hr, 0.88f * hr, 0.2f * hr), new float3(0.35f, 0.25f, 0.30f) * hr, DressCoolFold(look.Accent, 0.18f), 8, 5);
                    if (hat == PlanetHat.SmartWrap)
                    {
                        glow.Hoop(c + new float3(0f, 0.42f * hr, 0f), hr * 1.12f, 0.009f * h, look.Glow);
                    }


                    break;
                case PlanetHat.Turban:
                    b.Ball(c + new float3(0f, 0.56f * hr, -0.05f * hr), new float3(1.16f, 0.76f, 1.18f) * hr, DressWarmTop(Shade(look.Cloth2, 0.97f), 0.08f), 12, 6);
                    b.Ball(c + new float3(0f, 0.66f * hr, 1.00f * hr), new float3(0.12f, 0.15f, 0.08f) * hr, DressWarmTop(look.Accent, 0.14f), 6, 4);
                    break;
                case PlanetHat.SandMask:
                    b.Ball(c + new float3(0f, 0.1f * hr, -0.15f * hr), new float3(1.16f, 1.14f, 1.18f) * hr, DressWarmTop(Hex(0xC8A878), 0.06f), 8, 5, -0.05f);
                    b.Ball(c + new float3(0f, -0.3f * hr, 0.72f * hr), new float3(0.82f, 0.46f, 0.40f) * hr, DressCoolFold(Hex(0xB09068), 0.14f), 8, 5);
                    Goggles(b, glow, c + new float3(0f, 0.3f * hr, 0.75f * hr), hr, Hex(0x4A4038), Hex(0xF2C46D));
                    break;
                case PlanetHat.FlatCap:
                    // PA-21: Thicker domed crown + beveled visor bill replacing thin peak ellipsoid.
                    b.Ball(crown + new float3(0f, 0.24f * hr, 0.05f * hr), new float3(1.14f, 0.44f, 1.20f) * hr, DressWarmTop(look.Cloth2, 0.10f), 8, 4);
                    b.BevelSlab(crown + new float3(0f, 0.12f * hr, 0.68f * hr), crown + new float3(0f, 0.09f * hr, 1.38f * hr),
                        1.26f * hr, 0.16f * hr, DressCoolFold(look.Cloth2, 0.22f), 0.25f);
                    break;
                case PlanetHat.TopHat:
                case PlanetHat.TopHatGoggles:
                    Brim(b, crown + new float3(0f, 0.2f * hr, 0f), hr * 1.38f, hr * 0.86f, hr * 1.95f, Hex(0x24222A), look.Accent);
                    if (hat == PlanetHat.TopHatGoggles)
                    {
                        Goggles(b, glow, c + new float3(0f, 0.85f * hr, 0.76f * hr), hr, look.Metal, Hex(0xB4F2E4));
                    }


                    break;
            }
        }


        // Metal-planet pieces before the city ages: plate scraps, suspenders; returns false where the city collar is worn.
        private static bool MetropolisPiece(Fig b, in Rig r, in Look look, float fit)
        {
            float h = r.H;
            switch (look.UpperEra)
            {
                case ArchEra.Primal:
                case ArchEra.Wasteland:
                {
                    // Plates of meteor iron or scrap strapped over the shoulders and chest.
                    Color plate = look.UpperEra == ArchEra.Primal ? Hex(0x7A6A5E) : Hex(0x6E6A66);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                        b.Ball(sh + new float3(0f, 0.018f * h, 0f), new float3(r.ArmR * 2.4f, r.ArmR * 1.25f, r.ArmR * 2.4f),
                            DressWarmTop(plate, 0.10f), 7, 4, -0.1f);
                    }


                    // PA-21: Upgraded scrap chest plate to chunky BevelSlab.
                    b.BevelSlab(r.Chest + new float3(0f, -0.08f * h, r.TrunkZ * 1.06f * fit), r.Chest + new float3(0f, 0.024f * h, r.TrunkZ * 1.06f * fit),
                        r.TrunkX * 0.94f * fit, 0.024f * h, DressWarmTop(Shade(plate, 0.92f), 0.10f), 0.25f);
                    return true;
                }
                case ArchEra.Agrarian:
                case ArchEra.Industrial:
                    // PA-21: Chunky beveled braces from shoulders down to waistband.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                        float3 top = math.lerp(r.Neck, sh, 0.55f) + new float3(0f, 0f, r.TrunkZ * 0.91f * fit);
                        float3 foot = new float3(top.x * 0.85f, r.Waist.y, r.Waist.z + r.TrunkZ * 1.06f * fit);
                        Color brace = look.UpperEra == ArchEra.Agrarian ? look.Leather : look.Accent;
                        b.BevelSlab(foot, top, 0.028f * h, 0.014f * h, DressWarmTop(brace, 0.08f), 0.24f);
                    }


                    return true;
                case ArchEra.Mercantile:
                case ArchEra.Steampunk:
                    return true; // the coat and the hat are the look
                default:
                    return false;
            }
        }


        private static void Necklace(Fig b, in Rig r, float fit, int beads, Color tone)
        {
            float h = r.H;
            for (int k = 0; k < beads; k++)
            {
                float a = math.lerp(-1.1f, 1.1f, k / (beads - 1f));
                float3 at = r.Neck + new float3(math.sin(a) * r.TrunkX * 0.62f * fit, -0.03f * h - 0.012f * h * math.cos(a),
                    math.cos(a) * r.TrunkZ * 1.0f * fit);
                b.Ball(at, new float3(0.013f, 0.011f, 0.009f) * h, DressWarmTop(tone, 0.08f), 6, 4);
            }
        }


        private static void Buttons(Fig b, in Rig r, float fit, Color metal)
        {
            float h = r.H;
            for (int k = 0; k < 3; k++)
            {
                float3 at = math.lerp(r.Chest, r.Waist, 0.2f + 0.3f * k) + new float3(0f, 0f, r.TrunkZ * 1.08f * fit);
                b.Ball(at, new float3(0.011f) * h, DressWarmTop(metal, 0.12f), 6, 4);
            }
        }


        private static void PlanetCut(float[] odds, ArchRegion region, ArchEra era)
        {
            void M(Cut cut, float k) => odds[(int)cut] *= k;
            switch (region)
            {
                case ArchRegion.Ocean:
                    switch (era)
                    {
                        case ArchEra.Primal: M(Cut.Wrap, 2f); break;
                        case ArchEra.Mercantile: M(Cut.Robe, 1.5f); break;
                        case ArchEra.Industrial: M(Cut.Tunic, 2f); M(Cut.Vest, 1.5f); break;
                        case ArchEra.Steampunk: M(Cut.Vest, 2.5f); break;
                        case ArchEra.Future: M(Cut.Tunic, 2f); M(Cut.Wrap, 0.2f); break;
                        case ArchEra.Wasteland: M(Cut.Mantle, 1.5f); break;
                    }


                    break;
                case ArchRegion.Gale:
                    switch (era)
                    {
                        case ArchEra.Primal: M(Cut.Mantle, 2f); break;
                        case ArchEra.Agrarian: M(Cut.Wrap, 2f); break;
                        case ArchEra.Mercantile: M(Cut.Robe, 2f); break;
                        case ArchEra.Industrial: M(Cut.Tunic, 1.8f); M(Cut.Robe, 0.5f); break;
                        case ArchEra.Steampunk: M(Cut.Mantle, 2f); M(Cut.Coat, 1.5f); break;
                        case ArchEra.Future: M(Cut.Robe, 2f); break;
                        case ArchEra.Wasteland: M(Cut.Mantle, 2f); break;
                    }


                    break;
                case ArchRegion.Radiant:
                    switch (era)
                    {
                        case ArchEra.Agrarian: M(Cut.Dress, 1.5f); M(Cut.Wrap, 1.5f); break;
                        case ArchEra.Mercantile: M(Cut.Robe, 1.6f); break;
                        case ArchEra.Industrial: M(Cut.Vest, 2f); break;
                        case ArchEra.Steampunk: M(Cut.Coat, 2.5f); break;
                        case ArchEra.Future: M(Cut.Dress, 1.5f); break;
                        case ArchEra.Wasteland: M(Cut.Dress, 1.3f); M(Cut.Wrap, 1.3f); break;
                    }


                    break;
                case ArchRegion.Metropolis:
                    switch (era)
                    {
                        case ArchEra.Primal: M(Cut.Vest, 2f); break;
                        case ArchEra.Agrarian: M(Cut.Tunic, 1.5f); M(Cut.Vest, 1.5f); break;
                        case ArchEra.Mercantile: M(Cut.Coat, 2f); break;
                        case ArchEra.Industrial: M(Cut.Coat, 1.6f); M(Cut.Vest, 1.4f); break;
                        case ArchEra.Steampunk: M(Cut.Coat, 2f); break;
                        case ArchEra.Future: M(Cut.Tunic, 1.5f); break;
                        case ArchEra.Wasteland: M(Cut.Mantle, 1.5f); M(Cut.Vest, 1.5f); break;
                    }


                    break;
            }
        }


        private static void PlanetCloth(ArchRegion region, ArchEra era, ref Color cloth, ref Color cloth2, ref Color accent)
        {
            switch (region)
            {
                case ArchRegion.Ocean:
                    switch (era)
                    {
                        case ArchEra.Mercantile: accent = Color.Lerp(accent, Hex(0x2E3A7A), 0.4f); break; // batik indigo
                        case ArchEra.Industrial: cloth = Color.Lerp(cloth, Hex(0xB8A878), 0.5f); break;  // khaki
                        case ArchEra.Future: cloth = Color.Lerp(cloth, Hex(0xD8EEF0), 0.4f); break;
                        case ArchEra.Wasteland: cloth2 = Color.Lerp(cloth2, Hex(0x6A7A70), 0.4f); break;
                    }


                    break;
                case ArchRegion.Gale:
                    switch (era)
                    {
                        case ArchEra.Agrarian:
                            accent = Color.Lerp(accent, Hex(0xE0B030), 0.5f); // kente gold and green
                            cloth2 = Color.Lerp(cloth2, Hex(0x2E7A3A), 0.3f);
                            break;
                        case ArchEra.Industrial: cloth = Color.Lerp(cloth, Hex(0xD8702A), 0.4f); break; // wax print
                        case ArchEra.Future: cloth = Color.Lerp(cloth, Hex(0xE8D8B8), 0.4f); break;
                        case ArchEra.Wasteland: cloth = Color.Lerp(cloth, Hex(0xC8A878), 0.5f); break;
                    }


                    break;
                case ArchRegion.Radiant:
                    switch (era)
                    {
                        case ArchEra.Agrarian: cloth = Color.Lerp(cloth, Hex(0xE89A2A), 0.35f); break; // saffron
                        case ArchEra.Mercantile: accent = Color.Lerp(accent, Hex(0xD8A040), 0.5f); break;
                        case ArchEra.Steampunk: cloth = Color.Lerp(cloth, Hex(0xEDE6D6), 0.3f); break;
                        case ArchEra.Future:
                            cloth = Color.Lerp(cloth, Hex(0xF4F4F0), 0.5f);
                            accent = Color.Lerp(accent, Hex(0xD8A040), 0.4f);
                            break;
                        case ArchEra.Wasteland: cloth2 = Color.Lerp(cloth2, Hex(0xC04A6A), 0.4f); break;
                    }


                    break;
                case ArchRegion.Metropolis:
                    switch (era)
                    {
                        case ArchEra.Primal: cloth = Color.Lerp(cloth, Hex(0x6A625A), 0.5f); break;
                        case ArchEra.Agrarian: cloth = Color.Lerp(cloth, Hex(0xA89878), 0.5f); break; // canvas
                        case ArchEra.Mercantile: cloth = Color.Lerp(cloth, Hex(0x3A3A44), 0.4f); break;
                        case ArchEra.Industrial: cloth = Color.Lerp(cloth, Hex(0x4A4E58), 0.4f); break;
                        case ArchEra.Steampunk: cloth2 = Color.Lerp(cloth2, Hex(0x4A3A30), 0.4f); break;
                        case ArchEra.Future:
                            cloth = Color.Lerp(cloth, Hex(0xD0D8E0), 0.4f);
                            accent = Color.Lerp(accent, Hex(0xE07A30), 0.4f);
                            break;
                        case ArchEra.Wasteland: cloth = Color.Lerp(cloth, Hex(0x6E6A66), 0.4f); break;
                    }


                    break;
            }
        }


        private static void Cape(Fig b, in Rig r, Color outer, Color lining, float fall, bool collar)
        {
            float h = r.H;
            float3 l = r.ShoulderL + new float3(0f, 0.02f * h, -r.TrunkZ * 0.4f), rr = r.ShoulderR + new float3(0f, 0.02f * h, -r.TrunkZ * 0.4f);
            float y = math.max(0.05f * h, r.Chest.y - r.Chest.y * fall);
            // Cloth hung from the shoulders: it wraps the upper back, bellies over the shoulder blades, and falls in a
            // few deep folds that open toward the hem, whose edge rises and dips with them. The lining shows inside.
            // PA-21: Warm top-ridge highlights & cool purple/indigo fold valleys + beveled shoulder clasps & thick standing collar.
            const int Rows = 7, Cols = 15;
            const float Folds = 3.5f;
            var pts = new float3[Rows * Cols];
            var tones = new Color[Rows * Cols];
            var backs = new Color[Rows * Cols];
            float backZ = r.Chest.z - r.TrunkZ;
            Color outerWarm = DressWarmTop(outer, 0.16f);
            Color outerCool = DressCoolFold(outer, 0.34f);
            Color liningWarm = DressWarmTop(lining, 0.12f);
            Color liningCool = DressCoolFold(lining, 0.28f);
            for (int i = 0; i < Rows; i++)
            {
                float v = i / (float)(Rows - 1);
                for (int k = 0; k < Cols; k++)
                {
                    float u = k / (float)(Cols - 1);
                    float arc = math.sin(math.PI * u);
                    float3 top = new float3(math.lerp(l.x, rr.x, u), l.y + 0.018f * h * arc, math.lerp(l.z, backZ - 0.012f * h, arc));
                    float3 hem = new float3(math.lerp(l.x, rr.x, u) * 1.48f, y, top.z - 0.13f * h - 0.045f * h * arc);
                    float fold = math.sin(u * math.PI * 2f * Folds + 0.4f);
                    float3 p = math.lerp(top, hem, v);
                    p.z -= 0.038f * h * math.sin(math.PI * math.min(1f, v * 1.6f)) * arc;
                    p.z -= 0.025f * h * fold * v;
                    p.y += 0.020f * h * fold * v * v;
                    pts[i * Cols + k] = p;
                    float crest = math.saturate(0.55f + 0.45f * fold * (0.35f + 0.65f * v) - 0.32f * v);
                    tones[i * Cols + k] = Color.Lerp(outerCool, outerWarm, crest);
                    backs[i * Cols + k] = Color.Lerp(liningCool, liningWarm, math.saturate(0.50f + 0.40f * fold * v - 0.22f * v));
                }
            }


            b.Sheet(pts, tones, Rows, Cols, new float3(0f, 0f, -1f), backs);


            // PA-21: Chunky beveled shoulder cape clasps anchoring the mantle cleanly onto the shoulders.
            for (int s = -1; s <= 1; s += 2)
            {
                float3 sh = s < 0 ? l : rr;
                b.BevelSlab(sh + new float3(0f, -0.012f * h, 0.012f * h), sh + new float3(0f, 0.022f * h, 0.012f * h),
                    0.042f * h, 0.022f * h, liningWarm, 0.26f);
            }


            if (collar)
            {
                // PA-21: Thickened 3-piece beveled standing collar replacing zero-thickness Panel triangles.
                float hr = r.HeadR;
                for (int s = -1; s <= 1; s += 2)
                {
                    float3 root = r.Neck + new float3(s * hr * 0.82f, -0.01f * h, -hr * 0.12f);
                    float3 tip = root + new float3(s * hr * 0.36f, hr * 1.28f, -hr * 0.22f);
                    b.BevelSlab(root, tip, hr * 0.26f, hr * 0.88f, liningWarm, 0.26f);
                }


                float3 backRoot = r.Neck + new float3(0f, -0.01f * h, -hr * 0.78f);
                float3 backTip = backRoot + new float3(0f, hr * 1.32f, -hr * 0.24f);
                b.BevelSlab(backRoot, backTip, hr * 1.48f, hr * 0.24f, DressWarmTop(outer, 0.10f), 0.26f);
            }
        }


        // Horns, crests and upright ears leave no room for a hat; goggles and bands still fit.
        private static bool Crowned(NpcRace race) =>
            race == NpcRace.Demon || race == NpcRace.Dragonkin || race == NpcRace.Avian || race == NpcRace.Werewolf ||
            race == NpcRace.Merfolk || race == NpcRace.Angel || race == NpcRace.Lizardfolk || race == NpcRace.Oxhead ||
            race == NpcRace.Horseface || race == NpcRace.Shrimpfolk || race == NpcRace.Crabfolk || race == NpcRace.Mantid ||
            race == NpcRace.Tengu;


        private static bool RoleHat(NpcRole role) =>
            role == NpcRole.Farmer || role == NpcRole.Miner || role == NpcRole.Guard || role == NpcRole.Performer ||
            role == NpcRole.Leader || role == NpcRole.Healer;


        // Whether a steampunk or wasteland resident wears a brim or hood over the goggles. Its own stream: existing
        // residents keep their draws.
        private static bool BrimOverGoggles(in NpcSpec spec) => new Pcg32(Salt ^ spec.Seed, 0x48415450ul).NextUInt(3) != 0;


        // Whether the era headwear Headwear draws covers the scalp (a kerchief, cap, hood or brimmed hat); a primal band,
        // a future visor and bare goggles leave the hair free.
        private static bool HeadwearCoversScalp(in NpcSpec spec, in Look look)
        {
            if (spec.Archetype.Kind == NpcArchetypeKind.VillainGrunt)
            {
                return !Crowned(spec.Race);
            }
            if (spec.Archetype.Kind == NpcArchetypeKind.AmateurBattler)
            {
                return false;
            }
            if (!look.Hat || RoleHat(spec.Role) || Crowned(spec.Race))
            {
                return false;
            }


            if (PlanetHatOf(look) != PlanetHat.None)
            {
                return true;
            }


            switch (look.HeadEra)
            {
                case ArchEra.Agrarian:
                case ArchEra.Mercantile:
                case ArchEra.Industrial:
                    return true;
                case ArchEra.Primal:
                case ArchEra.Future:
                    return false;
                default:
                    return BrimOverGoggles(spec);
            }
        }


        private static void Headwear(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, ref Pcg32 rng)
        {
            float3 c = r.Head;
            float hr = r.HeadR, h = r.H;
            float3 crown = c + new float3(0f, 0.55f * hr, -0.05f * hr);
            bool crowned = Crowned(spec.Race);
            uint pick = rng.NextUInt(3);
            bool brim = !crowned && BrimOverGoggles(spec);
            PlanetHat planetHat = crowned ? PlanetHat.None : PlanetHatOf(look);
            if (planetHat != PlanetHat.None)
            {
                DrawPlanetHat(b, glow, planetHat, r, look);
                return;
            }


            switch (look.HeadEra)
            {
                case ArchEra.Primal:
                    // PA-21: Chunkier leather headband + solid 3D PrismFin feather replacing zero-thickness Panel.
                    b.Hoop(c + new float3(0f, 0.4f * hr, 0f), hr * 0.99f, 0.016f * h, DressWarmTop(look.Leather, 0.08f));
                    b.PrismFin(c + new float3(0.8f * hr, 0.4f * hr, -0.26f * hr), c + new float3(0.92f * hr, 0.4f * hr, -0.52f * hr),
                        c + new float3(1.14f * hr, 1.55f * hr, -0.82f * hr), 0.075f * hr, DressWarmTop(look.Accent, 0.14f));
                    break;
                case ArchEra.Agrarian:
                    if (crowned)
                    {
                        break;
                    }


                    // Kerchief tied under the chin, or a soft felt cap.
                    b.Ball(c + new float3(0f, 0.13f * hr, -0.1f * hr), new float3(1.10f, 1.08f, 1.12f) * hr,
                        DressWarmTop(pick == 0 ? look.Accent : Shade(look.Leather, 1.35f), 0.08f), 8, 5, 0.1f);
                    break;
                case ArchEra.Mercantile:
                    if (crowned)
                    {
                        break;
                    }


                    // PA-21: Plump beret crown + solid 3D PrismFin plume replacing zero-thickness Panel.
                    b.Ball(crown + new float3(0.25f * hr, 0.27f * hr, 0f), new float3(1.30f, 0.50f, 1.25f) * hr, DressWarmTop(look.Accent, 0.10f), 8, 4);
                    b.PrismFin(crown + new float3(0.9f * hr, 0.3f * hr, 0.04f * hr), crown + new float3(1.02f * hr, 0.3f * hr, -0.24f * hr),
                        crown + new float3(1.54f * hr, 1.26f * hr, -0.72f * hr), 0.08f * hr, DressWarmTop(look.Cloth2, 0.12f));
                    break;
                case ArchEra.Industrial:
                    if (crowned)
                    {
                        break;
                    }


                    if (pick == 0)
                    {
                        Brim(b, crown + new float3(0f, 0.2f * hr, 0f), hr * 1.52f, hr * 0.90f, hr * 1.55f, Hex(0x2A2A30), look.Accent);
                    }
                    else
                    {
                        // PA-21: Chunky flat cap crown + beveled visor bill replacing thin ellipsoid peak.
                        b.Ball(crown + new float3(0f, 0.24f * hr, 0.05f * hr), new float3(1.14f, 0.44f, 1.20f) * hr, DressWarmTop(look.Cloth2, 0.10f), 8, 4);
                        b.BevelSlab(crown + new float3(0f, 0.12f * hr, 0.68f * hr), crown + new float3(0f, 0.09f * hr, 1.38f * hr),
                            1.26f * hr, 0.16f * hr, DressCoolFold(look.Cloth2, 0.22f), 0.25f);
                    }


                    break;
                case ArchEra.Steampunk:
                    if (brim)
                    {
                        Brim(b, crown + new float3(0f, 0.2f * hr, 0f), hr * 1.48f, hr * 0.90f, hr * 1.22f, look.Leather, look.Metal);
                    }


                    Goggles(b, glow, c + new float3(0f, (brim ? 0.85f : 0.5f) * hr, 0.74f * hr), hr, look.Metal, Hex(0xB4F2E4));
                    break;
                case ArchEra.Future:
                    // PA-21: Thickened visor strap + beveled brow housing around the light strip.
                    b.Hoop(c + new float3(0f, 0.12f * hr, 0f), hr * 1.00f, 0.017f * h, DressWarmTop(look.Metal, 0.10f));
                    b.BevelSlab(c + new float3(-0.78f * hr, 0.08f * hr, 0.82f * hr), c + new float3(0.78f * hr, 0.08f * hr, 0.82f * hr),
                        0.26f * hr, 0.24f * hr, DressWarmTop(look.Metal, 0.12f), 0.26f);
                    glow.Ball(c + new float3(0f, 0.08f * hr, 0.90f * hr), new float3(0.74f, 0.16f, 0.20f) * hr, look.Glow, 7, 3);
                    break;
                default:
                    if (brim)
                    {
                        b.Ball(c + new float3(0f, 0.1f * hr, -0.15f * hr), new float3(1.16f, 1.14f, 1.18f) * hr, DressWarmTop(look.Cloth2, 0.06f), 8, 5, -0.05f);
                    }


                    Goggles(b, glow, c + new float3(0f, 0.5f * hr, 0.76f * hr), hr, Hex(0x4A4038), Hex(0xF2C46D));
                    break;
            }
        }


        private static void Goggles(Fig b, Fig glow, float3 at, float hr, Color rim, Color lens)
        {
            // PA-21: Chunky Supercell aviator goggles with thick beveled rim barrels, nose bridge & convex glowing lenses.
            Color rimTop = DressWarmTop(rim, 0.14f);
            Color rimBase = DressCoolFold(rim, 0.22f);
            for (int s = -1; s <= 1; s += 2)
            {
                float3 p = at + new float3(s * 0.37f * hr, 0f, 0f);
                b.Tube(p, p + new float3(0f, 0f, 0.24f * hr), 0.31f * hr, 0.28f * hr, rimBase, rimTop, 8);
                glow.Ball(p + new float3(0f, 0f, 0.24f * hr), new float3(0.21f, 0.21f, 0.09f) * hr, lens, 8, 4);
            }


            b.BevelSlab(at + new float3(-0.18f * hr, 0.02f * hr, 0.14f * hr), at + new float3(0.18f * hr, 0.02f * hr, 0.14f * hr),
                0.15f * hr, 0.14f * hr, rimTop, 0.25f);
        }


        private static void Brim(Fig b, float3 at, float brimR, float crownR, float crownH, Color tone, Color band)
        {
            // PA-21: Thickened beveled hat brim + bold hat band + warm top highlight & cool indigo underside shadow.
            b.Loft(new[]
            {
                new Ring(at - new float3(0f, 0.03f * crownR, 0f), brimR * 0.96f, brimR * 0.96f, DressCoolFold(tone, 0.30f)),
                new Ring(at + new float3(0f, 0.05f * crownR, 0f), brimR * 1.03f, brimR * 1.03f, tone),
                new Ring(at + new float3(0f, 0.15f * crownR, 0f), brimR * 0.98f, brimR * 0.98f, DressWarmTop(tone, 0.12f)),
                new Ring(at + new float3(0f, 0.17f * crownR, 0f), crownR * 1.05f, crownR * 1.05f, DressCoolFold(band, 0.12f)),
                new Ring(at + new float3(0f, 0.44f * crownR, 0f), crownR * 1.04f, crownR * 1.04f, DressWarmTop(band, 0.12f)),
                new Ring(at + new float3(0f, 0.46f * crownR, 0f), crownR, crownR, tone),
                new Ring(at + new float3(0f, crownH, 0f), crownR * 1.07f, crownR * 1.07f, DressWarmTop(tone, 0.18f)),
            }, 10, true, true);
        }
    }
}
