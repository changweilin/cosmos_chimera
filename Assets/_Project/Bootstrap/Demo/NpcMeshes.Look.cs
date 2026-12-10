using System;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public static partial class NpcMeshes
    {
        // ---- races ---------------------------------------------------------------------------------------------

        internal struct Traits
        {
            public float HeightM;   // adult male, crown of the skull
            public float Head;      // head size relative to a human's
            public float LegShare;  // legs as a share of everything below the neck
            public float Shoulder;  // half shoulder width / height
            public float Bulk;      // limb and trunk thickness
            public float Arm;       // arm length relative to a human's
            public float Hunch;     // forward lean of the spine, radians
            public bool Furred;     // no head hair, no bare-skin garments logic (fur, feathers, scales, bone)
            public float Fat;       // mean body-fat share of an adult male; women carry ~6 points more
        }

        private static Traits TraitsFor(NpcRace race) => race switch
        {
            NpcRace.Elf => new Traits { HeightM = 1.8f, Head = 0.96f, LegShare = 0.62f, Shoulder = 0.115f, Bulk = 0.86f, Arm = 1.02f, Fat = 0.14f },
            NpcRace.Dwarf => new Traits { HeightM = 1.28f, Head = 1.3f, LegShare = 0.5f, Shoulder = 0.175f, Bulk = 1.4f, Arm = 1f, Fat = 0.28f },
            NpcRace.Goblin => new Traits { HeightM = 1.12f, Head = 1.4f, LegShare = 0.52f, Shoulder = 0.13f, Bulk = 0.9f, Arm = 1.15f, Hunch = 0.12f, Fat = 0.16f },
            NpcRace.Orc => new Traits { HeightM = 1.98f, Head = 1.05f, LegShare = 0.56f, Shoulder = 0.165f, Bulk = 1.35f, Arm = 1.15f, Hunch = 0.14f, Fat = 0.2f },
            NpcRace.Avian => new Traits { HeightM = 1.66f, Head = 1f, LegShare = 0.6f, Shoulder = 0.115f, Bulk = 0.85f, Arm = 1f, Furred = true, Fat = 0.12f },
            NpcRace.Merfolk => new Traits { HeightM = 1.76f, Head = 1f, LegShare = 0.6f, Shoulder = 0.125f, Bulk = 0.95f, Arm = 1.03f, Furred = true, Fat = 0.24f },
            NpcRace.Lizardfolk => new Traits { HeightM = 1.82f, Head = 1f, LegShare = 0.57f, Shoulder = 0.125f, Bulk = 1f, Arm = 1.05f, Hunch = 0.2f, Furred = true, Fat = 0.12f },
            NpcRace.Dragonkin => new Traits { HeightM = 2.08f, Head = 1.02f, LegShare = 0.58f, Shoulder = 0.16f, Bulk = 1.3f, Arm = 1.05f, Hunch = 0.1f, Furred = true, Fat = 0.16f },
            NpcRace.Zombie => new Traits { HeightM = 1.68f, Head = 1f, LegShare = 0.6f, Shoulder = 0.12f, Bulk = 0.92f, Arm = 1f, Hunch = 0.3f, Fat = 0.1f },
            NpcRace.Skeleton => new Traits { HeightM = 1.7f, Head = 1f, LegShare = 0.6f, Shoulder = 0.12f, Bulk = 0.42f, Arm = 1f, Hunch = 0.05f, Furred = true, Fat = 0.18f },
            NpcRace.Werewolf => new Traits { HeightM = 1.96f, Head = 1.08f, LegShare = 0.56f, Shoulder = 0.16f, Bulk = 1.25f, Arm = 1.18f, Hunch = 0.24f, Furred = true, Fat = 0.15f },
            NpcRace.Vampire => new Traits { HeightM = 1.84f, Head = 0.97f, LegShare = 0.62f, Shoulder = 0.12f, Bulk = 0.88f, Arm = 1.02f, Fat = 0.1f },
            NpcRace.Angel => new Traits { HeightM = 1.86f, Head = 0.97f, LegShare = 0.62f, Shoulder = 0.125f, Bulk = 0.95f, Arm = 1f, Fat = 0.16f },
            NpcRace.Demon => new Traits { HeightM = 1.92f, Head = 1f, LegShare = 0.6f, Shoulder = 0.14f, Bulk = 1.1f, Arm = 1.05f, Fat = 0.17f },
            // REQ: npc-world-races.md (體格與外觀). Furred also covers shell, chitin, a hairless cranium and a machine.
            NpcRace.Simian => new Traits { HeightM = 1.58f, Head = 1.05f, LegShare = 0.54f, Shoulder = 0.13f, Bulk = 0.95f, Arm = 1.2f, Hunch = 0.12f, Furred = true, Fat = 0.14f },
            NpcRace.Tengu => new Traits { HeightM = 1.78f, Head = 1f, LegShare = 0.6f, Shoulder = 0.12f, Bulk = 0.88f, Arm = 1.02f, Furred = true, Fat = 0.12f },
            NpcRace.Oxhead => new Traits { HeightM = 2.02f, Head = 1.1f, LegShare = 0.56f, Shoulder = 0.17f, Bulk = 1.4f, Arm = 1.08f, Hunch = 0.08f, Furred = true, Fat = 0.22f },
            NpcRace.Horseface => new Traits { HeightM = 1.98f, Head = 1.12f, LegShare = 0.62f, Shoulder = 0.14f, Bulk = 1.15f, Arm = 1.05f, Hunch = 0.06f, Furred = true, Fat = 0.16f },
            NpcRace.Shrimpfolk => new Traits { HeightM = 1.6f, Head = 1f, LegShare = 0.58f, Shoulder = 0.115f, Bulk = 0.82f, Arm = 1.05f, Hunch = 0.18f, Furred = true, Fat = 0.1f },
            NpcRace.Crabfolk => new Traits { HeightM = 1.78f, Head = 0.95f, LegShare = 0.54f, Shoulder = 0.19f, Bulk = 1.35f, Arm = 1.1f, Hunch = 0.05f, Furred = true, Fat = 0.18f },
            NpcRace.Starborn => new Traits { HeightM = 1.7f, Head = 1.25f, LegShare = 0.6f, Shoulder = 0.11f, Bulk = 0.78f, Arm = 1.05f, Furred = true, Fat = 0.1f },
            NpcRace.Mantid => new Traits { HeightM = 1.9f, Head = 0.95f, LegShare = 0.62f, Shoulder = 0.115f, Bulk = 0.78f, Arm = 1.12f, Hunch = 0.22f, Furred = true, Fat = 0.08f },
            NpcRace.Android => new Traits { HeightM = 1.76f, Head = 1f, LegShare = 0.6f, Shoulder = 0.125f, Bulk = 1f, Arm = 1f, Fat = 0.18f },
            NpcRace.Automaton => new Traits { HeightM = 1.82f, Head = 1.05f, LegShare = 0.58f, Shoulder = 0.16f, Bulk = 1.25f, Arm = 1.05f, Furred = true, Fat = 0.15f },
            _ => new Traits { HeightM = 1.72f, Head = 1f, LegShare = 0.6f, Shoulder = 0.125f, Bulk = 1f, Arm = 1f, Fat = 0.22f },
        };

        // A mixed resident's frame is the share-weighted mean of every blood line's; scales and fur (Furred) stay the own
        // race's, since a half-elf dwarf still grows a beard where a half-dwarf avian has nowhere to grow one.
        // REQ: characters.md#路人-npc (混血與跨文化).
        private static Traits TraitsOf(in NpcSpec spec)
        {
            Traits t = TraitsFor(spec.Race);
            NpcHeritage h = spec.Heritage;
            if (h.BloodLines == 0)
            {
                return t;
            }

            float own = 1f - h.BloodShareTotal;
            var m = new Traits
            {
                HeightM = t.HeightM * own, Head = t.Head * own, LegShare = t.LegShare * own, Shoulder = t.Shoulder * own,
                Bulk = t.Bulk * own, Arm = t.Arm * own, Hunch = t.Hunch * own, Fat = t.Fat * own, Furred = t.Furred,
            };
            for (int i = 0; i < h.BloodLines; i++)
            {
                Traits o = TraitsFor(h.BloodRace(i));
                float k = h.BloodShare(i);
                m.HeightM += o.HeightM * k;
                m.Head += o.Head * k;
                m.LegShare += o.LegShare * k;
                m.Shoulder += o.Shoulder * k;
                m.Bulk += o.Bulk * k;
                m.Arm += o.Arm * k;
                m.Hunch += o.Hunch * k;
                m.Fat += o.Fat * k;
            }

            return m;
        }

        private static readonly int[][] SkinTones =
        {
            new[] { 0xF2D2B6, 0xE0B08A, 0xC68E63, 0x9A6541, 0x6E4630, 0xF6DEC8 },
            new[] { 0xF4E3CF, 0xE8CDB0, 0xC9A27A, 0xD8E2C8 },
            new[] { 0xE8BE9A, 0xD49B74, 0xB37A55 },
            new[] { 0x8FB04A, 0x6E9A3E, 0xA9B85A, 0x5F8F6A },
            new[] { 0x6F8F4F, 0x587A52, 0x7F8A6A, 0x8A6F5A },
            new[] { 0xF0E6D2, 0x8A5A3A, 0x3F4E6A, 0xC9483A, 0xE8C24A, 0x4E8A7A },
            new[] { 0x5FB4C9, 0x3F8FB8, 0x6FC9A8, 0x8A7AC9 },
            new[] { 0x6FA05A, 0xB8A05A, 0x4F8A7A, 0xA8683A },
            new[] { 0xB8402E, 0x2E5FA8, 0x3A3A44, 0xC9A23A, 0x4E9A5A },
            new[] { 0x8FA08A, 0x7A8F7F, 0xA0A58A },
            new[] { 0xE8E2D0, 0xD8D0B8 },
            new[] { 0x6A5A4A, 0x8A8A8E, 0x3E3A3A, 0xB89A6A, 0xE4E0D8 },
            new[] { 0xE6E0E4, 0xD8D4E0, 0xC9C0CC },
            new[] { 0xF8E8D8, 0xF0D8C0, 0xE0B890, 0xB88A60 },
            new[] { 0xB83A3A, 0x7A3A8A, 0x3A3A5A, 0xC96A3A },
            new[] { 0xB8863C, 0x8A4A26, 0x8A8478, 0xE8E0D0, 0x3A2A20 },   // Simian fur: gold, red-brown, grey, snow, black
            new[] { 0x2A2A30, 0x3A3438, 0xC8402E, 0xB8402E },              // Tengu: crow black, or the long-nosed red face
            new[] { 0x3A2A20, 0x6A4A30, 0xE8E0D0, 0x1A1A1E, 0x8A5A3A },   // Oxhead hide
            new[] { 0x8A5A3A, 0x3A2A20, 0xC8C0B8, 0x6A6A70, 0xB89A6A },   // Horseface coat: bay, black, grey, dun
            new[] { 0xF0B8A0, 0xE0704A, 0x9AB0C0, 0x8A9A5A },              // Shrimpfolk shell
            new[] { 0xC8402E, 0x4A6A8A, 0x6A5A3A, 0xE07A30 },              // Crabfolk shell
            new[] { 0xC0C8CC, 0xA8B8D0, 0xB8A8C8, 0x9AB8A8 },              // Starborn
            new[] { 0x6A9A40, 0x8A7A40, 0x3A8A7A, 0x6A4A7A },              // Mantid chitin
            new[] { 0xF2D2B6, 0xE0B08A, 0x9A6541, 0xF4F0EC, 0xD8E4F0 },   // Android synthetic skin, porcelain and pale blue
            new[] { 0x5A5E66, 0x7A7E86, 0x4A4038, 0x8A8E96 },              // Automaton frame metal
        };

        private static readonly int[] HairTones = { 0x2A2018, 0x4A2E1C, 0x7A4A26, 0xB8863C, 0xE0C070, 0xC8553A, 0x1A1A20 };
        private static readonly int[] SyntheticHair = { 0xE8E8F0, 0x6AD8E8, 0xF0A0C8 };

        // Per region: three wardrobes of (cloth, second cloth, accent), taken from the roofs, walls and trim of the
        // same region's buildings so a crowd belongs to its street.
        private static readonly int[][] Wardrobe =
        {
            new[] { 0x5E7F45, 0xD8C8A0, 0xA4553A, 0x8A5A3A, 0xE8DCC0, 0x6E8F45, 0x3F6A5A, 0xC9A95A, 0xE8DCC0 },
            new[] { 0x8E3B2E, 0x3A2E2E, 0xFF8A3C, 0x5A4E50, 0xC07A3A, 0x8E3B2E, 0x2E2E33, 0x7A5A48, 0xE0A040 },
            new[] { 0x2F5D6B, 0xE6EEF2, 0x8A6A52, 0x7C8A96, 0xF4F8FB, 0x34424E, 0x8A6A52, 0xE9F1F6, 0x2F5D6B },
            new[] { 0x3B4470, 0x8E97A3, 0x4FA08A, 0x6F7785, 0x2B3040, 0xD0A040, 0x4FA08A, 0xA89C86, 0x3B4470 },
            new[] { 0x6A4FA8, 0xD9B98A, 0x3E8E9A, 0xC9A070, 0x4A3A78, 0xE0A8C8, 0x3E8E9A, 0xD9B98A, 0x6A4FA8 },
            new[] { 0x232A52, 0x6E6488, 0xD8B45A, 0x544C6A, 0xD8B45A, 0x232A52, 0x6E6488, 0x1C2040, 0xFFC86A },
            // REQ: characters.md#外觀 (Q-A30) — the newer planets' own dyes.
            new[] { 0x2E3F7A, 0x8A5A32, 0xE0A82E, 0x6E3A26, 0xE6D6B0, 0x2E6A6A, 0x3A5A3A, 0xD8C090, 0xC8502E }, // Ocean: indigo, teak, turmeric; batik brown; palm
            new[] { 0xB0602E, 0x2A3260, 0xE8B830, 0x8A3A22, 0xE6D2A8, 0x2E7A4A, 0x2A2A30, 0xD8A050, 0xC03028 }, // Gale: ochre, indigo, gold; red earth; black
            new[] { 0xE8892A, 0xF0EADC, 0xD8A838, 0xB0285A, 0xE8C88A, 0x2E8A6A, 0x2A4A8A, 0xE89A3A, 0xD8A838 }, // Radiant: saffron, white, gold; magenta; blue
            new[] { 0x3A3E46, 0xE8EAEC, 0x2EC8D8, 0x1E2026, 0x8A9098, 0xE84A8A, 0x5A6470, 0xD8DCE0, 0xE8C82E }, // Metropolis: charcoal, white, neon cyan
        };

        // Natural fibres before dye: linen, oat, ash wool, walnut, charcoal felt.
        private static readonly int[] Undyed = { 0xE6DCC4, 0xC9BFA8, 0x8A8478, 0x6A5442, 0x3A3430 };

        // Hair dyes a town might take up: rust, plum, teal, ink blue, bleach, moss.
        private static readonly int[] DyeTones = { 0xB8462E, 0x6A2E5A, 0x2E8A8A, 0x2A3A7A, 0xE8E0C0, 0x5A7A3A };

        private static readonly int[] RegionGlow =
        {
            0xFFD27A, 0xFF8A3C, 0xFFE0A0, 0xBFE8FF, 0x9FF0E0, 0xFFC86A, 0xFFD08A, 0xFFB860, 0xFFE08A, 0x8AF0FF,
        };

        // ---- one resident's draw -------------------------------------------------------------------------------

        internal struct Look
        {
            public Color Skin, Hair, Cloth, Cloth2, Accent, Leather, Metal, Glow, Bone;
            public ArchEra UpperEra, LowerEra, HeadEra;
            public ArchRegion PieceRegion;
            public Cut Cut;
            public float Muscle;     // z, relative to the race
            public float Fat;        // body-fat share
            public bool Skirt;       // a skirt or robe instead of trousers
            public float Fall;       // skirt length as a share of the leg
            public bool Piece;       // wears the region's signature piece
            public bool Hat;         // wears the era's headwear
            public int HairStyle;    // 0 cropped, 1 long, 2 bun, 3 tail, 4 bald, 5 braids, 6 crest, 7 topknot, 8 volume
            public bool Beard;
            public int BeardStyle;   // 0 full, 1 close-trimmed, 2 goatee, 3 forked, 4 braided, 5 moustache
            public float BeardLength; // head radii below the chin
            public float Stoop;      // extra forward lean from age and ill health, radians
            public bool Cane;
            public bool Bandaged;
            public float Grown;      // 0.52 small child .. 1 adult
            public bool Child;

            public static Look Draw(in NpcSpec spec, in Traits traits, ref Pcg32 rng)
            {
                var l = default(Look);
                ArchEra era = Worn(spec.Era), borrowEra = Worn(spec.BorrowEra);
                // Each garment on its own coin, so two people of one mixed town still differ in what they borrowed.
                // A family culture (跨文化) claims a garment before the town's mix is consulted: grandmother's shawl is
                // worn whatever the street wears. Pure residents draw nothing extra here.
                l.UpperEra = GarmentEra(spec, era, borrowEra, ref rng);
                l.LowerEra = GarmentEra(spec, era, borrowEra, ref rng);
                l.HeadEra = GarmentEra(spec, era, borrowEra, ref rng);
                int pieceLine = FamilyLine(spec.Heritage, ref rng);
                l.PieceRegion = pieceLine >= 0 ? spec.Heritage.CultureRegion(pieceLine)
                    : rng.NextFloat() < spec.BorrowShare ? spec.BorrowRegion : spec.Region;
                int paletteLine = FamilyLine(spec.Heritage, ref rng);
                ArchRegion palette = paletteLine >= 0 ? spec.Heritage.CultureRegion(paletteLine)
                    : rng.NextFloat() < spec.BorrowShare * 0.7f ? spec.BorrowRegion : spec.Region;

                Culture culture = Culture.For(spec.CultureSeed, l.UpperEra);
                bool young = spec.Age01 < 0.16f;
                int[] tones = SkinTones[(int)spec.Race];
                // A blend of two neighbouring tones: a continuum, not six paint chips.
                int tone = (int)rng.NextUInt((uint)tones.Length);
                Color skin = Color.Lerp(Hex(tones[tone]), Hex(tones[math.min(tone + 1, tones.Length - 1)]), rng.NextFloat() * 0.6f);
                NpcHeritage blood = spec.Heritage;
                for (int i = 0; i < blood.BloodLines; i++)
                {
                    // Each blood line pulls the skin toward one of its own tones by its share; 0.85 keeps the own race's
                    // tone readable even at half blood, so a half-merfolk human is sea-tinted, not merfolk blue.
                    skin = Color.Lerp(skin, Pick(SkinTones[(int)blood.BloodRace(i)], ref rng), 0.85f * blood.BloodShare(i));
                }
                // Illness drains colour before it bends the back.
                float pallor = (1f - spec.Health01) * 0.4f;
                l.Skin = Color.Lerp(skin, Hex(0xB8B4A8), pallor);
                l.Bone = Hex(0xE8E2D0);

                int hairPick = (int)rng.NextUInt((uint)HairTones.Length);
                Color hair = RaceHairTone(spec.Race, hairPick, ref rng);
                for (int i = 0; i < blood.BloodLines; i++)
                {
                    // Hair is inherited whole, not mixed: a quarter-elf is dark-haired or silver-haired, never grey-ish.
                    if (rng.NextFloat() < blood.BloodShare(i))
                    {
                        hair = RaceHairTone(blood.BloodRace(i), hairPick, ref rng);
                    }
                }
                // Dyed hair is an adult choice, and the undead and the celestial keep the colour they were made with.
                bool dyeable = !young && spec.Race != NpcRace.Zombie && spec.Race != NpcRace.Angel;
                if (dyeable && rng.NextFloat() < culture.DyedHairOdds)
                {
                    hair = Retint(Hex(DyeTones[rng.NextUInt((uint)DyeTones.Length)]), culture.HueShift, culture.SatScale, 0f);
                }

                bool ageless = Ageless(spec.Race);
                float grey = ageless ? 0f : math.smoothstep(0.5f, 0.82f, spec.Age01);
                l.Hair = Color.Lerp(hair, Hex(0xD8D6D0), grey);

                int set = math.min(2, (int)(3f * math.saturate(spec.Textile01 + 0.10f * Gauss(ref rng)))) * 3;
                int[] wardrobe = Wardrobe[(int)palette];
                Color cloth = Hex(wardrobe[set]), cloth2 = Hex(wardrobe[set + 1]), accent = Hex(wardrobe[set + 2]);
                // The era decides what the cloth is made of; the region still shows through as its dye.
                switch (l.UpperEra)
                {
                    case ArchEra.Primal:
                        cloth = Color.Lerp(cloth, Hex(0x9A7350), 0.6f);
                        cloth2 = Color.Lerp(cloth2, Hex(0xC8B08A), 0.5f);
                        break;
                    case ArchEra.Industrial:
                        cloth = Color.Lerp(cloth, Hex(0x3A3A40), 0.35f);
                        break;
                    case ArchEra.Steampunk:
                        cloth2 = Color.Lerp(cloth2, Hex(0x6A4428), 0.45f);
                        accent = Color.Lerp(accent, Hex(0xC8963C), 0.6f);
                        break;
                    case ArchEra.Future:
                        cloth = Color.Lerp(cloth, Hex(0xE4EAEE), 0.55f);
                        cloth2 = Color.Lerp(cloth2, Hex(0x36405A), 0.5f);
                        break;
                    case ArchEra.Wasteland:
                        cloth = Color.Lerp(cloth, Hex(0x8A7A66), 0.5f);
                        cloth2 = Color.Lerp(cloth2, Hex(0x5A4E44), 0.5f);
                        break;
                }

                if ((int)palette >= ArchitectureMeshes.LookRegionCount)
                {
                    PlanetCloth(palette, l.UpperEra, ref cloth, ref cloth2, ref accent);
                }

                // Undyed cloth is what most of a crowd wears under the colour; without it everyone is in full livery.
                float roll = rng.NextFloat();
                if (roll < 0.22f)
                {
                    (cloth, cloth2) = (cloth2, cloth);
                }
                else if (roll < 0.42f)
                {
                    cloth2 = Hex(Undyed[rng.NextUInt((uint)Undyed.Length)]);
                }

                // The town shifts the whole wardrobe one way; dye lots never match, so each person drifts a little more.
                float hue = culture.HueShift + math.clamp(0.012f * Gauss(ref rng), -0.035f, 0.035f);
                float value = math.clamp(0.07f * Gauss(ref rng), -0.2f, 0.15f);
                l.Cloth = Retint(cloth, hue, culture.SatScale, value);
                l.Cloth2 = Retint(cloth2, hue * 0.5f, culture.SatScale, value);
                l.Accent = Retint(accent, culture.HueShift, culture.SatScale, 0f);
                // Same-value top and bottom merge into one sack at 40 m: keep a readable step between them.
                if (math.abs(Value(l.Cloth) - Value(l.Cloth2)) < 0.12f)
                {
                    l.Cloth2 = Value(l.Cloth) > 0.45f ? Shade(l.Cloth2, 0.68f) : Color.Lerp(l.Cloth2, Hex(0xE6DCC4), 0.45f);
                }

                l.Leather = Shade(Hex(0x5A3E2B), math.clamp(1f + 0.1f * Gauss(ref rng), 0.7f, 1.3f));
                l.Metal = l.UpperEra == ArchEra.Steampunk ? Hex(0xC8963C)
                    : l.UpperEra == ArchEra.Future ? Hex(0xB8C4D0)
                    : l.UpperEra == ArchEra.Wasteland ? Hex(0x7A5A44)
                    : Hex(0x8A8E96);
                l.Glow = l.UpperEra == ArchEra.Future ? Color.Lerp(Hex(0x7FF2FF), Hex(RegionGlow[(int)palette]), 0.35f)
                    : Hex(RegionGlow[(int)palette]);

                l.Grown = math.lerp(0.52f, 1f, math.smoothstep(0.03f, 0.25f, spec.Age01));
                l.Child = young;
                l.Cut = PickCut(spec, l, culture, ref rng);
                l.Skirt = l.Cut == Cut.Robe || l.Cut == Cut.Dress || l.Cut == Cut.Wrap;
                l.Fall = l.Cut == Cut.Robe ? 0.93f
                    : l.Cut == Cut.Wrap ? math.lerp(0.3f, 0.45f, rng.NextFloat())
                    : math.lerp(0.5f, 0.92f, rng.NextFloat());
                l.Piece = rng.NextFloat() < 0.7f;
                l.Hat = rng.NextFloat() < culture.HatOdds;
                if (spec.OutfitKind == TrainerOutfitKind.BlackHoleGrunt)
                {
                    l.Cloth = Hex(0x161320);
                    l.Cloth2 = Hex(0x2E1A47);
                    l.Accent = spec.SecondaryElement == Cosmimera.GameData.Element.Wind ||
                               spec.SecondaryElement == Cosmimera.GameData.Element.Thunder
                        ? Hex(0xC83E8E)
                        : Hex(0xE0A82E);
                    l.Leather = Hex(0x1B1824);
                    l.Metal = Hex(0x2D283A);
                    l.Glow = Hex(0xD848FF);
                    l.Cut = spec.SecondaryElement == Cosmimera.GameData.Element.Fire ? Cut.Coat : Cut.Vest;
                    l.Skirt = false;
                    l.Piece = true;
                    l.Hat = true;
                }
                else if (spec.OutfitKind == TrainerOutfitKind.AmateurBattler)
                {
                    Color pri = ElementOutfitColor(spec.PrimaryElement);
                    Color sec = spec.HasSecondaryElement
                        ? ElementOutfitColor(spec.SecondaryElement)
                        : Shade(pri, 0.72f);
                    l.Cloth = Color.Lerp(Hex(0x232732), pri, 0.58f);
                    l.Cloth2 = Hex(0x1F222B);
                    l.Accent = spec.HasSecondaryElement ? sec : Color.Lerp(pri, Color.white, 0.25f);
                    l.Leather = Hex(0x302624);
                    l.Metal = Hex(0xAAB4C4);
                    l.Glow = pri;
                    l.Cut = l.Cut == Cut.Robe || l.Cut == Cut.Dress || l.Cut == Cut.Wrap ? Cut.Vest : l.Cut;
                    l.Skirt = false;
                    l.Piece = true;
                }
                l.HairStyle = PickHair(spec, culture, grey, ref rng);
                (l.Muscle, l.Fat) = Physique(spec, traits, young, ageless, ref rng);
                // Beards follow the blood that grows them (a half-dwarf elf may well wear one); fur and scales grow none.
                float humanBeard = 0.3f + 0.4f * grey;
                float beardOdds = traits.Furred ? 0f
                    : 0.95f * blood.ShareOf(NpcRace.Dwarf, spec.Race) + humanBeard * blood.ShareOf(NpcRace.Human, spec.Race);
                l.Beard = spec.Sex == NpcSex.Male && !l.Child && spec.Age01 > 0.25f && rng.NextFloat() < beardOdds;
                if (l.Beard)
                {
                    bool dwarf = blood.ShareOf(NpcRace.Dwarf, spec.Race) >= 0.5f;
                    // A dwarf's beard is worn long and dressed; a human's is as often trimmed to nothing much.
                    l.BeardStyle = Weighted(dwarf ? BeardOddsDwarf : BeardOddsHuman, ref rng);
                    l.BeardLength = dwarf ? math.lerp(1.3f, 2.4f, rng.NextFloat()) : math.lerp(0.5f, 1f, rng.NextFloat());
                }

                float old = math.smoothstep(0.62f, 0.92f, spec.Age01);
                float ill = 1f - math.smoothstep(0.2f, 0.65f, spec.Health01);
                l.Stoop = (ageless ? 0f : 0.2f * old) + 0.22f * ill;
                l.Cane = !l.Child && (spec.Health01 < 0.35f || (old > 0.5f && spec.Health01 < 0.6f));
                l.Bandaged = spec.Health01 < 0.45f && spec.Race != NpcRace.Skeleton && spec.Race != NpcRace.Automaton;
                return l;
            }

            private static Color ElementOutfitColor(Cosmimera.GameData.Element e) => e switch
            {
                Cosmimera.GameData.Element.Metal => Hex(0x8EA2B8),
                Cosmimera.GameData.Element.Wood => Hex(0x3CA85C),
                Cosmimera.GameData.Element.Water => Hex(0x2B8CD8),
                Cosmimera.GameData.Element.Fire => Hex(0xE2542D),
                Cosmimera.GameData.Element.Earth => Hex(0xC28A42),
                Cosmimera.GameData.Element.Ice => Hex(0x6ED4E8),
                Cosmimera.GameData.Element.Wind => Hex(0x4EC99B),
                Cosmimera.GameData.Element.Thunder => Hex(0xE5BE2E),
                Cosmimera.GameData.Element.Light => Hex(0xF2DC7A),
                Cosmimera.GameData.Element.Shadow => Hex(0x7B46B8),
                _ => Hex(0x8EA2B8),
            };
        }

        private static Color RaceHairTone(NpcRace race, int hairPick, ref Pcg32 rng) => race switch
        {
            NpcRace.Elf => rng.NextUInt(3) == 0 ? Hex(0xE8E4D8) : Hex(HairTones[hairPick]),
            NpcRace.Angel => rng.NextUInt(2) == 0 ? Hex(0xF4EFE0) : Hex(0xE0C070),
            NpcRace.Vampire => rng.NextUInt(3) == 0 ? Hex(0xE4E0E8) : Hex(0x1A1A20),
            NpcRace.Demon => Hex(0x1A1A20),
            NpcRace.Goblin => Hex(0x2A2018),
            NpcRace.Zombie => Color.Lerp(Hex(HairTones[hairPick]), Hex(0x6A6A60), 0.5f),
            // Synthetic fibre: platinum, cyan and pink as often as the natural tones.
            NpcRace.Android => rng.NextUInt(2) == 0 ? Hex(HairTones[hairPick]) : Pick(SyntheticHair, ref rng),
            // A horse's mane runs darker than the coat: black, or one of the darker natural tones.
            NpcRace.Horseface => rng.NextUInt(2) == 0 ? Hex(0x1A1A20) : Hex(HairTones[hairPick % 3]),
            _ => Hex(HairTones[hairPick]),
        };

        // Index of the family culture that claims one garment, or −1 for the town's own mix. No draw for a pure family.
        private static int FamilyLine(in NpcHeritage h, ref Pcg32 rng)
        {
            if (h.CultureLines == 0)
            {
                return -1;
            }

            float u = rng.NextFloat();
            for (int i = 0; i < h.CultureLines; i++)
            {
                u -= h.CultureShare(i);
                if (u < 0f)
                {
                    return i;
                }
            }

            return -1;
        }

        private static ArchEra GarmentEra(in NpcSpec spec, ArchEra era, ArchEra borrowEra, ref Pcg32 rng)
        {
            int line = FamilyLine(spec.Heritage, ref rng);
            if (line >= 0)
            {
                return Worn(spec.Heritage.CultureEra(line));
            }

            return rng.NextFloat() < spec.BorrowShare ? borrowEra : era;
        }

        // ---- culture: what one settlement shares ---------------------------------------------------------------

        internal enum Cut
        {
            Tunic, Robe, Dress, Coat, Mantle, Vest, Wrap,
        }

        private const int CutCount = 7;
        private const int HairCount = 9;

        private struct Culture
        {
            public float HueShift, SatScale, HatOdds, DyedHairOdds;
            public int FavouredCut, FavouredHair; // −1 = none

            // A neutral culture (seed 0) reproduces the region × era wardrobe unshifted: specs built by hand stay comparable.
            public static Culture For(ulong seed, ArchEra era)
            {
                float dyed = era == ArchEra.Future ? 0.3f : era == ArchEra.Wasteland ? 0.2f : 0.03f;
                if (seed == 0ul)
                {
                    return new Culture { SatScale = 1f, HatOdds = 0.55f, DyedHairOdds = dyed, FavouredCut = -1, FavouredHair = -1 };
                }

                var rng = new Pcg32(seed, 0x43554C54ul);
                return new Culture
                {
                    HueShift = math.clamp(0.035f * Gauss(ref rng), -0.08f, 0.08f),
                    SatScale = math.clamp(1f + 0.18f * Gauss(ref rng), 0.65f, 1.35f),
                    HatOdds = math.lerp(0.25f, 0.85f, rng.NextFloat()),
                    DyedHairOdds = dyed * math.lerp(0.3f, 2f, rng.NextFloat()),
                    FavouredCut = (int)rng.NextUInt(CutCount),
                    FavouredHair = (int)rng.NextUInt(HairCount),
                };
            }
        }

        // Base odds of each cut (Tunic, Robe, Dress, Coat, Mantle, Vest, Wrap), one row per worn era.
        private static readonly float[][] CutOdds =
        {
            new[] { 2f, 0.3f, 1f, 0f, 1.5f, 1f, 3f },       // Primal (and Ancient)
            new[] { 3f, 1f, 2f, 0.3f, 1f, 1.5f, 0.3f },     // Agrarian
            new[] { 3f, 1f, 2f, 1.5f, 0.5f, 1.5f, 0f },     // Mercantile
            new[] { 2f, 0.3f, 1.5f, 3f, 0.5f, 1.5f, 0f },   // Industrial
            new[] { 1.5f, 0.3f, 1f, 3f, 1f, 1.5f, 0f },     // Steampunk
            new[] { 3f, 1f, 0.6f, 1.5f, 0.6f, 1.5f, 0.2f }, // Future
            new[] { 2f, 0.5f, 0.5f, 1.5f, 3f, 1.5f, 1f },   // Wasteland
        };

        private static int EraRow(ArchEra era) => era switch
        {
            ArchEra.Agrarian => 1,
            ArchEra.Mercantile => 2,
            ArchEra.Industrial => 3,
            ArchEra.Steampunk => 4,
            ArchEra.Future => 5,
            ArchEra.Wasteland => 6,
            _ => 0,
        };

        private static Cut PickCut(in NpcSpec spec, in Look l, in Culture culture, ref Pcg32 rng)
        {
            if (spec.Role == NpcRole.Scholar || spec.Role == NpcRole.Cleric)
            {
                return Cut.Robe;
            }

            float[] odds = (float[])CutOdds[EraRow(l.UpperEra)].Clone();
            switch (l.PieceRegion)
            {
                case ArchRegion.Ice:
                    odds[(int)Cut.Mantle] *= 2f;
                    odds[(int)Cut.Coat] *= 1.5f;
                    odds[(int)Cut.Wrap] *= 0.2f;
                    odds[(int)Cut.Vest] *= 0.5f;
                    break;
                case ArchRegion.Lava:
                    odds[(int)Cut.Vest] *= 2f;
                    odds[(int)Cut.Wrap] *= 1.5f;
                    odds[(int)Cut.Mantle] *= 0.5f;
                    break;
                case ArchRegion.Storm:
                    odds[(int)Cut.Mantle] *= 1.6f;
                    break;
                case ArchRegion.Crystal:
                    odds[(int)Cut.Coat] *= 1.4f;
                    break;
                case ArchRegion.Twilight:
                    odds[(int)Cut.Robe] *= 2f;
                    break;
                // REQ: characters.md#外觀 (Q-A30): sarong and wrap; robes and wraps; robe and sari-like dress; city coats.
                case ArchRegion.Ocean:
                    odds[(int)Cut.Wrap] *= 2f;
                    odds[(int)Cut.Tunic] *= 1.4f;
                    odds[(int)Cut.Coat] *= 0.5f;
                    odds[(int)Cut.Mantle] *= 0.4f;
                    break;
                case ArchRegion.Gale:
                    odds[(int)Cut.Robe] *= 1.8f;
                    odds[(int)Cut.Wrap] *= 1.6f;
                    odds[(int)Cut.Coat] *= 0.6f;
                    break;
                case ArchRegion.Radiant:
                    odds[(int)Cut.Robe] *= 1.8f;
                    odds[(int)Cut.Dress] *= 1.5f;
                    odds[(int)Cut.Mantle] *= 0.6f;
                    break;
                case ArchRegion.Metropolis:
                    odds[(int)Cut.Coat] *= 1.8f;
                    odds[(int)Cut.Tunic] *= 1.3f;
                    odds[(int)Cut.Wrap] *= 0.3f;
                    odds[(int)Cut.Mantle] *= 0.5f;
                    break;
                default:
                    odds[(int)Cut.Tunic] *= 1.3f;
                    break;
            }

            PlanetCut(odds, l.PieceRegion, l.UpperEra);
            odds[(int)Cut.Dress] *= spec.Sex == NpcSex.Male ? 0.04f : 1.6f;
            if (spec.Role == NpcRole.Laborer || spec.Role == NpcRole.Miner)
            {
                odds[(int)Cut.Vest] *= 3f;
                odds[(int)Cut.Robe] = 0f;
            }

            if (spec.Role == NpcRole.Leader || spec.Role == NpcRole.Merchant)
            {
                odds[(int)Cut.Coat] *= 2f;
            }

            if (l.Child)
            {
                odds[(int)Cut.Coat] *= 0.3f;
                odds[(int)Cut.Robe] *= 0.3f;
            }

            // A favoured cut is a town fashion, not a uniform: it only multiplies what the era already allows.
            if (culture.FavouredCut >= 0 && odds[culture.FavouredCut] > 0f)
            {
                odds[culture.FavouredCut] = odds[culture.FavouredCut] * 3f + 1f;
            }

            return (Cut)Weighted(odds, ref rng);
        }

        // Odds of each hairstyle (cropped, long, bun, tail, bald, braids, crest, topknot, volume).
        private static readonly float[] HairOddsFemale = { 1f, 3f, 2f, 2f, 0.05f, 2f, 0.3f, 1f, 1.5f };
        private static readonly float[] HairOddsMale = { 4f, 0.8f, 0.3f, 1f, 1.2f, 0.4f, 1f, 1f, 1f };

        // Odds of each beard (full, close-trimmed, goatee, forked, braided, moustache).
        private static readonly float[] BeardOddsDwarf = { 3f, 0.5f, 0f, 2f, 3f, 0f };
        private static readonly float[] BeardOddsHuman = { 1f, 2f, 1.5f, 0.3f, 0.3f, 1.5f };

        // Per race, multipliers on the hairstyle odds above: a people's fashion leans one way without forbidding the rest.
        private static readonly float[][] RaceHair =
        {
            null,                                                     // Human
            new[] { 1f, 2.5f, 1f, 1f, 0.1f, 2f, 0.3f, 1f, 1f },       // Elf
            new[] { 1f, 1f, 1f, 1f, 1.5f, 2f, 0.5f, 1.5f, 1f },       // Dwarf
            new[] { 1f, 0.4f, 0.5f, 1f, 2f, 0.5f, 3f, 2f, 0.5f },     // Goblin
            new[] { 0.8f, 0.5f, 0.5f, 1.5f, 1.5f, 1f, 3f, 3f, 0.5f }, // Orc
            null, null, null, null,                                   // Avian, Merfolk, Lizardfolk, Dragonkin (no hair)
            null,                                                     // Zombie
            null,                                                     // Skeleton
            null,                                                     // Werewolf
            new[] { 1.5f, 2f, 1f, 1f, 0.3f, 0.3f, 0.3f, 0.5f, 0.3f }, // Vampire
            new[] { 1f, 2f, 1f, 1f, 0.1f, 1f, 0.1f, 0.5f, 2.5f },     // Angel
            new[] { 1f, 1.5f, 1f, 1.5f, 1f, 1f, 2f, 1f, 1f },         // Demon
            null, null, null, null, null, null, null, null,           // Simian … Mantid (no hair)
            new[] { 1.5f, 1.5f, 1.5f, 1.5f, 0.5f, 0.3f, 0.5f, 0.5f, 0.5f }, // Android: neat, factory-groomed cuts
            null,                                                     // Automaton
        };

        private static int PickHair(in NpcSpec spec, in Culture culture, float grey, ref Pcg32 rng)
        {
            float[] odds = (float[])(spec.Sex == NpcSex.Female ? HairOddsFemale : HairOddsMale).Clone();
            if (spec.Sex == NpcSex.Male)
            {
                odds[4] *= 1f + 4f * grey;
            }

            float[] lean = (int)spec.Race < RaceHair.Length ? RaceHair[(int)spec.Race] : null;
            for (int i = 0; lean != null && i < odds.Length; i++)
            {
                odds[i] *= lean[i];
            }

            if (culture.FavouredHair >= 0)
            {
                odds[culture.FavouredHair] = odds[culture.FavouredHair] * 3f + 0.8f;
            }

            return Weighted(odds, ref rng);
        }

        // Weight (the planner's girth draw) splits into muscle and fat, each a bounded normal around the race's mean, so
        // two equally heavy people can be a docker and a baker.
        // REQ: characters.md#路人-npc (體型).
        private static (float muscle, float fat) Physique(in NpcSpec spec, in Traits t, bool child, bool ageless, ref Pcg32 rng)
        {
            bool female = spec.Sex == NpcSex.Female;
            float sexFat = female ? 0.06f : 0f;
            if (spec.Race == NpcRace.Skeleton)
            {
                return (0f, t.Fat + sexFat);
            }

            bool toil = spec.Role == NpcRole.Laborer || spec.Role == NpcRole.Guard || spec.Role == NpcRole.Miner ||
                        spec.Role == NpcRole.Artisan || spec.Role == NpcRole.Forager || spec.Role == NpcRole.Farmer;
            float habit = toil ? 0.6f : spec.Role == NpcRole.Scholar ? -0.3f : 0f;
            float muscle = child ? 0.4f * Gauss(ref rng) : 0.55f * spec.BulkZ + 0.8f * Gauss(ref rng) + habit;
            // Middle age adds fat; old age and long illness take it away again.
            float spread = ageless ? 0f : 0.05f * math.smoothstep(0.38f, 0.62f, spec.Age01) * (1f - math.smoothstep(0.78f, 0.98f, spec.Age01));
            float ill = 0.06f * (1f - math.smoothstep(0.25f, 0.7f, spec.Health01));
            float fat = t.Fat + sexFat + (child ? 0.03f : 0f) + 0.035f * spec.BulkZ + 0.045f * Gauss(ref rng) + spread - ill;
            return (math.clamp(muscle, -3f, 3f), math.clamp(fat, 0.03f, 0.55f));
        }

        private static int Weighted(float[] odds, ref Pcg32 rng)
        {
            float total = 0f;
            for (int i = 0; i < odds.Length; i++)
            {
                total += odds[i];
            }

            float pick = rng.NextFloat() * total;
            int last = 0;
            for (int i = 0; i < odds.Length; i++)
            {
                if (odds[i] <= 0f)
                {
                    continue;
                }

                last = i;
                pick -= odds[i];
                if (pick < 0f)
                {
                    return i;
                }
            }

            return last;
        }

        private static ArchEra Worn(ArchEra era) => era == ArchEra.Ancient ? ArchEra.Primal : era;

        internal enum ArmPose
        {
            Hang, Hold, Reach, Raise, Lean,
        }

        internal struct Rig
        {
            public float H, HeadR, ArmR, LegR, TrunkX, TrunkZ, Bulk, Belly, NeckR;
            // Limb radii at the root, the belly of the upper segment, the joint, the belly of the lower segment and the
            // far joint, metres. Clothes are lofted through the same nodes, so a sleeve never cuts into a heavy arm.
            public float ThighR, ThighMidR, KneeRad, CalfR, AnkleRad;
            public float UpperR, UpperMidR, ElbowRad, ForeR, WristR;
            public float3 Hip, Waist, Chest, Neck, Head, Fwd;
            public float3 ShoulderL, ShoulderR, ElbowL, ElbowR, HandL, HandR;
            public float3 HipL, HipR, KneeL, KneeR, AnkleL, AnkleR;
            public ArmPose Left, Right;

            public static Rig Pose(in NpcSpec spec, in Traits t, in Look look, ref Pcg32 rng)
            {
                var r = default(Rig);
                r.H = HeightM(spec);
                float head = t.Head * math.lerp(1.3f, 1f, math.smoothstep(0.52f, 1f, look.Grown)) * math.clamp(1f + 0.03f * Gauss(ref rng), 0.9f, 1.1f);
                r.HeadR = 0.086f * r.H * head;
                float neck = 0.03f * r.H;
                float below = r.H - 2f * r.HeadR - neck;
                // Same height, different build: leg share varies by a bounded normal around the race's.
                float leg = below * math.clamp(t.LegShare + 0.012f * Gauss(ref rng), t.LegShare - 0.04f, t.LegShare + 0.04f), torso = below - leg;
                bool female = spec.Sex == NpcSex.Female;
                r.Bulk = t.Bulk * math.clamp(1f + 0.1f * spec.BulkZ, 0.7f, 1.4f) * (look.Child ? 0.9f : 1f);
                float shoulder = t.Shoulder * r.H * (female ? 0.9f : 1f) * math.clamp(1f + 0.04f * spec.BulkZ, 0.85f, 1.15f);
                float hip = 0.08f * r.H * (female ? 1.08f : 1f) * math.sqrt(r.Bulk);
                // Proportions follow muscle and fat relative to the race and sex mean: the race's own build (a dwarf's
                // girth) stays in Traits, and only the person's departure from it reshapes the figure.
                float fatDev = look.Fat - t.Fat - (female ? 0.06f : 0f) - (look.Child ? 0.03f : 0f);
                float m = look.Muscle;
                float fShoulder = math.clamp(1f + 0.045f * m, 0.88f, 1.15f);
                float fArm = math.clamp(1f + 0.09f * m + 0.9f * fatDev, 0.75f, 1.4f);
                float fLeg = math.clamp(1f + 0.07f * m + 0.8f * fatDev, 0.8f, 1.35f);
                float fDepth = math.clamp(1f + 0.04f * m + 0.9f * fatDev, 0.85f, 1.3f);
                float fBelly = math.clamp(1f + (female ? 1.8f : 2.6f) * fatDev - 0.03f * m, 0.8f, 1.65f);
                float fPosture = math.clamp(-0.015f * m, -0.04f, 0.03f);
                hip *= math.clamp(1f + (female ? 1f : 0.5f) * fatDev, 0.9f, 1.25f);
                bool ageless = Ageless(spec.Race);
                float frail = ageless ? 0f : math.smoothstep(0.7f, 0.98f, spec.Age01);
                // Long illness takes the flesh off the limbs before it takes the colour from the skin.
                float wasting = 0.2f * (1f - math.smoothstep(0.25f, 0.7f, spec.Health01)) + 0.1f * frail;
                shoulder *= fShoulder * (1f - 0.06f * frail);
                r.ArmR = 0.027f * r.H * r.Bulk * fArm * (1f - wasting);
                r.LegR = 0.04f * r.H * r.Bulk * fLeg * (1f - wasting);
                r.TrunkX = shoulder * 0.92f;
                r.TrunkZ = 0.07f * r.H * math.sqrt(r.Bulk) * (1f + math.max(0f, 0.12f * spec.BulkZ)) * fDepth;
                r.Belly = fBelly * (1f - 0.5f * wasting);

                // Where the weight sits along a limb. Fat gathers on the upper arm and thigh, hardly at the joints; muscle
                // fills the forearm and calf. Women carry it lower (thigh, hip), men higher (belly, upper arm). So a lean
                // figure shows its knees and elbows, a heavy one tapers to slim wrists and ankles.
                // REQ: characters.md#路人-npc (體型).
                float low = female ? 1.25f : 0.85f, high = female ? 1f : 1.15f;
                float thighK = math.clamp(1f + 0.65f * low * fatDev + 0.02f * m, 0.88f, 1.25f);
                float kneeK = math.clamp(1f - 0.4f * fatDev - 0.015f * m, 0.9f, 1.08f);
                float calfK = math.clamp(1f - 0.15f * fatDev + 0.05f * m, 0.88f, 1.15f);
                float ankleK = math.clamp(1f - 0.45f * fatDev - 0.015f * m, 0.88f, 1.08f);
                float upperK = math.clamp(1f + 0.6f * high * fatDev + 0.025f * m, 0.88f, 1.22f);
                float foreK = math.clamp(1f - 0.15f * fatDev + 0.06f * m, 0.88f, 1.15f);
                float wristK = math.clamp(1f - 0.45f * fatDev - 0.015f * m, 0.88f, 1.08f);
                r.ThighR = r.LegR * 1.15f * thighK;
                r.ThighMidR = r.LegR * 1.1f * thighK;
                r.KneeRad = r.LegR * 0.86f * kneeK;
                r.CalfR = r.LegR * 0.92f * calfK;
                r.AnkleRad = r.LegR * 0.6f * ankleK;
                r.UpperR = r.ArmR * 1.15f * upperK;
                r.UpperMidR = r.ArmR * 1.1f * upperK;
                r.ElbowRad = r.ArmR * 0.86f * kneeK;
                r.ForeR = r.ArmR * 0.95f * foreK;
                r.WristR = r.ArmR * 0.68f * wristK;
                r.NeckR = r.HeadR * 0.42f * math.sqrt(t.Bulk) * math.clamp(1f + 0.9f * fatDev + 0.04f * m, 0.88f, 1.3f) * (1f - 0.5f * wasting);

                float lean = math.clamp(t.Hunch + look.Stoop + fPosture, 0f, 0.6f);
                // Leaning shortens the figure; the legs keep their length so the feet stay on the ground.
                r.Fwd = new float3(0f, math.cos(lean), math.sin(lean));
                r.Hip = new float3(0f, leg, 0f);
                r.Waist = r.Hip + r.Fwd * (torso * 0.35f);
                r.Chest = r.Hip + r.Fwd * torso;
                r.Neck = r.Chest + new float3(0f, neck, 0f);
                r.Head = r.Neck + new float3(0f, r.HeadR * 0.95f, r.HeadR * (0.1f + 0.5f * math.sin(lean)));

                float sway = 0.02f * r.H * (rng.NextFloat() - 0.5f);
                r.HipL = r.Hip + new float3(-hip, 0f, 0f);
                r.HipR = r.Hip + new float3(hip, 0f, 0f);
                r.AnkleL = new float3(-hip * 1.15f, 0.045f * r.H, sway);
                r.AnkleR = new float3(hip * 1.15f, 0.045f * r.H, -sway);
                float bend = 0.015f * r.H + 0.08f * r.H * math.sin(lean);
                r.KneeL = (r.HipL + r.AnkleL) * 0.5f + new float3(0f, 0f, bend);
                r.KneeR = (r.HipR + r.AnkleR) * 0.5f + new float3(0f, 0f, bend);

                r.Right = spec.Race == NpcRace.Zombie ? ArmPose.Reach
                    : spec.Role == NpcRole.Laborer ? ArmPose.Raise
                    : spec.Role == NpcRole.None || spec.Role == NpcRole.Merchant || spec.Role == NpcRole.Healer ||
                      spec.Role == NpcRole.Forager ? (rng.NextUInt(3) == 0 ? ArmPose.Hold : ArmPose.Hang)
                    : ArmPose.Hold;
                r.Left = spec.Race == NpcRace.Zombie ? ArmPose.Reach
                    : look.Cane ? ArmPose.Lean
                    : spec.Role == NpcRole.Guard ? ArmPose.Hold
                    : ArmPose.Hang;
                float upper = 0.17f * r.H * t.Arm, fore = 0.15f * r.H * t.Arm;
                r.ShoulderL = r.Chest + new float3(-shoulder, -0.02f * r.H, 0f);
                r.ShoulderR = r.Chest + new float3(shoulder, -0.02f * r.H, 0f);
                Arm(r.ShoulderL, -1f, r.Left, upper, fore, lean, rng.NextFloat(), out r.ElbowL, out r.HandL);
                Arm(r.ShoulderR, 1f, r.Right, upper, fore, lean, rng.NextFloat(), out r.ElbowR, out r.HandR);
                return r;
            }

            // Angles are from straight down, swinging forward; a hanging arm stays plumb however far the spine leans.
            private static void Arm(float3 shoulder, float side, ArmPose pose, float upper, float fore, float lean, float jitter,
                out float3 elbow, out float3 hand)
            {
                (float a1, float a2, float splay) = pose switch
                {
                    ArmPose.Hold => (0.15f, 1.3f + 0.2f * jitter, 0.05f),
                    ArmPose.Reach => (1.25f + 0.2f * jitter, 1.4f, 0.02f),
                    ArmPose.Raise => (0.35f, 2.7f, 0.1f),
                    ArmPose.Lean => (0.3f, 0.75f, 0.16f),
                    _ => (0.06f + 0.08f * jitter, 0.22f + 0.15f * jitter, 0.1f),
                };
                a1 += lean * 0.3f;
                elbow = shoulder + new float3(side * splay * upper, -math.cos(a1) * upper, math.sin(a1) * upper);
                hand = elbow + new float3(side * splay * fore * 0.5f, -math.cos(a2) * fore, math.sin(a2) * fore);
            }
        }
    }
}
