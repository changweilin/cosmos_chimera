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
            NpcRace.Goblin => new Traits { HeightM = 1.12f, Head = 1.4f, LegShare = 0.52f, Shoulder = 0.13f, Bulk = 0.9f, Arm = 1.22f, Hunch = 0.28f, Fat = 0.16f },
            NpcRace.Orc => new Traits { HeightM = 1.98f, Head = 1.05f, LegShare = 0.55f, Shoulder = 0.185f, Bulk = 1.42f, Arm = 1.18f, Hunch = 0.20f, Fat = 0.2f },
            NpcRace.Avian => new Traits { HeightM = 1.66f, Head = 1f, LegShare = 0.6f, Shoulder = 0.115f, Bulk = 0.85f, Arm = 1f, Hunch = 0.12f, Furred = true, Fat = 0.12f },
            NpcRace.Merfolk => new Traits { HeightM = 1.76f, Head = 1f, LegShare = 0.58f, Shoulder = 0.132f, Bulk = 0.98f, Arm = 1.06f, Hunch = 0.26f, Furred = true, Fat = 0.20f },
            NpcRace.Lizardfolk => new Traits { HeightM = 1.82f, Head = 1f, LegShare = 0.56f, Shoulder = 0.132f, Bulk = 1.04f, Arm = 1.08f, Hunch = 0.34f, Furred = true, Fat = 0.12f },
            NpcRace.Dragonkin => new Traits { HeightM = 2.08f, Head = 1.02f, LegShare = 0.56f, Shoulder = 0.178f, Bulk = 1.36f, Arm = 1.10f, Hunch = 0.26f, Furred = true, Fat = 0.16f },
            NpcRace.Zombie => new Traits { HeightM = 1.68f, Head = 1f, LegShare = 0.6f, Shoulder = 0.12f, Bulk = 0.92f, Arm = 1.02f, Hunch = 0.32f, Fat = 0.1f },
            NpcRace.Skeleton => new Traits { HeightM = 1.7f, Head = 1f, LegShare = 0.6f, Shoulder = 0.12f, Bulk = 0.42f, Arm = 1f, Hunch = 0.05f, Furred = true, Fat = 0.18f },
            NpcRace.Werewolf => new Traits { HeightM = 1.96f, Head = 1.08f, LegShare = 0.55f, Shoulder = 0.182f, Bulk = 1.36f, Arm = 1.22f, Hunch = 0.36f, Furred = true, Fat = 0.14f },
            NpcRace.Vampire => new Traits { HeightM = 1.84f, Head = 0.97f, LegShare = 0.62f, Shoulder = 0.12f, Bulk = 0.88f, Arm = 1.02f, Fat = 0.1f },
            NpcRace.Angel => new Traits { HeightM = 1.86f, Head = 0.97f, LegShare = 0.62f, Shoulder = 0.125f, Bulk = 0.95f, Arm = 1f, Fat = 0.16f },
            NpcRace.Demon => new Traits { HeightM = 1.92f, Head = 1f, LegShare = 0.6f, Shoulder = 0.14f, Bulk = 1.1f, Arm = 1.05f, Fat = 0.17f },
            // REQ: npc-world-races.md (體格與外觀). Furred also covers shell, chitin, a hairless cranium and a machine.
            NpcRace.Simian => new Traits { HeightM = 1.58f, Head = 1.05f, LegShare = 0.52f, Shoulder = 0.135f, Bulk = 0.98f, Arm = 1.26f, Hunch = 0.22f, Furred = true, Fat = 0.14f },
            NpcRace.Tengu => new Traits { HeightM = 1.78f, Head = 1f, LegShare = 0.6f, Shoulder = 0.12f, Bulk = 0.88f, Arm = 1.02f, Hunch = 0.08f, Furred = true, Fat = 0.12f },
            NpcRace.Oxhead => new Traits { HeightM = 2.02f, Head = 1.1f, LegShare = 0.54f, Shoulder = 0.192f, Bulk = 1.48f, Arm = 1.14f, Hunch = 0.16f, Furred = true, Fat = 0.22f },
            NpcRace.Horseface => new Traits { HeightM = 1.98f, Head = 1.12f, LegShare = 0.62f, Shoulder = 0.145f, Bulk = 1.16f, Arm = 1.05f, Hunch = 0.08f, Furred = true, Fat = 0.16f },
            NpcRace.Shrimpfolk => new Traits { HeightM = 1.6f, Head = 1f, LegShare = 0.56f, Shoulder = 0.12f, Bulk = 0.86f, Arm = 1.08f, Hunch = 0.22f, Furred = true, Fat = 0.1f },
            NpcRace.Crabfolk => new Traits { HeightM = 1.78f, Head = 0.95f, LegShare = 0.52f, Shoulder = 0.205f, Bulk = 1.44f, Arm = 1.14f, Hunch = 0.10f, Furred = true, Fat = 0.18f },
            NpcRace.Starborn => new Traits { HeightM = 1.7f, Head = 1.25f, LegShare = 0.6f, Shoulder = 0.11f, Bulk = 0.78f, Arm = 1.05f, Furred = true, Fat = 0.1f },
            NpcRace.Mantid => new Traits { HeightM = 1.9f, Head = 0.95f, LegShare = 0.60f, Shoulder = 0.115f, Bulk = 0.76f, Arm = 1.18f, Hunch = 0.34f, Furred = true, Fat = 0.08f },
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


        // PA-25 rev 10: All 25 races unified to Clash Royale hero-miniature chroma (warm luminous skin, crisp jewel scales,
        // sunlit ivory bone, royal steel-indigo armor — zero muddy greys or flat browns at 6-12 m arena camera).
        // PA-25 rev 18: Full 25-race 6-to-8-tone phenotype skin/scale/fur/chitin/alloy spectra
        private static readonly int[][] SkinTones =
        {
            new[] { 0xFFE8D2, 0xFCE0C4, 0xF0BC92, 0xD69666, 0xB8784E, 0x965D3B, 0x72432A, 0x563222 }, // Human: full warm peach-to-deep-ebony continuum
            new[] { 0xFFF4E4, 0xFFF0DA, 0xF4D6B6, 0xDAB084, 0xE0EED0, 0xDCE6F4, 0xC49A74 },           // Elf: alabaster, sunlit gold, wood-bronze, moon-pale, sylvan-mint
            new[] { 0xF8D4B2, 0xF4C8A0, 0xE2A276, 0xC88A5E, 0xA86E48, 0xD8A894 },                     // Dwarf: rosy hearth-warm, ruddy bronze, mountain-tan, iron-ash
            new[] { 0x92CC44, 0x6BB43A, 0xB0D854, 0x54AC74, 0x7EA438, 0x98B84E, 0x4E8E5A },           // Goblin: emerald-lime, moss, chartreus, bog-teal, olive-gold
            new[] { 0x70B24C, 0x569852, 0x84A862, 0xA47858, 0x4A7A42, 0x7A8A54, 0x925C42 },           // Orc: war-green, forest-jade, olive-drab, iron-umber, clay-red
            new[] { 0xFAF0DE, 0xAA6A40, 0x426094, 0xE44C3C, 0xFACF4A, 0x44AA94, 0x323A52, 0xD48A3C }, // Avian: snow-owl, hawk-brown, jay-blue, cardinal, golden-oriole, teal, raven
            new[] { 0x54C8E6, 0x34A2D8, 0x5EE0BC, 0x9280E8, 0x2C84B8, 0x4AD49A, 0xF08A98 },           // Merfolk: sunlit aqua, deep cobalt, seafoam, reef violet, coral-pearl
            new[] { 0x6CBA54, 0xD4B454, 0x3EA692, 0xC8743A, 0x4E8C44, 0x8A9E42, 0x54788E },           // Lizardfolk: emerald, desert-sand, jade-teal, terracotta, swamp-olive, slate-blue
            new[] { 0xDA402E, 0x2E6ECE, 0x3C4462, 0xE8B238, 0x44B45E, 0x8C3CA8, 0xF0ECE4 },           // Dragonkin: crimson, sapphire, obsidian, imperial gold, jade, amethyst, frost-white
            new[] { 0x8AC47E, 0x6EB48E, 0xA2CC7A, 0x789A82, 0x94A888, 0x7C8A98 },                     // Zombie: sage-rot, sea-corpse, moss-pallor, ash-grave, bruised-slate
            new[] { 0xFAF2E0, 0xECE0C6, 0xF4E8D4, 0xD8CCB4, 0xE2E8F0, 0xC8B89C },                     // Skeleton: sunlit ivory, aged parchment, bleached chalk, frost-bone, ancient bronze-bone
            new[] { 0x8A6C56, 0x90A0B8, 0x485068, 0xD4AC72, 0xF2EEE6, 0x5E483A, 0x343844 },           // Werewolf: timber-brown, silver-slate, midnight-wolf, honey-tawny, arctic-white, dark-chestnut
            new[] { 0xF2E8F4, 0xE4DAF2, 0xDACBE8, 0xFAF4F8, 0xD8D4E4, 0xEEDCE4 },                     // Vampire: porcelain-lavender, moonlight-ivory, dusk-lilac, rose-alabaster, ash-pearl
            new[] { 0xFFF2E4, 0xFAE2C8, 0xECC496, 0xCC9868, 0x9E6E46, 0xFFF8EE },                     // Angel: radiant alabaster, sunlit peach, golden honey, warm bronze, celestial amber
            new[] { 0xDA3C3C, 0x8E3CA8, 0x3E467A, 0xE87238, 0xA4243B, 0x4E345A, 0x52586A },           // Demon: crimson, abyssal violet, royal indigo, magma-orange, blood-ruby, ash-obsidian
            new[] { 0xD69C42, 0xAC582C, 0x989A98, 0xF4EEE2, 0x42383A, 0xC47E3A, 0x7E5438 },           // Simian: golden-monkey, russet, silver-langur, snow-macaque, ebony, amber-gibbon
            new[] { 0xE64232, 0xD4382C, 0x343B54, 0x484664, 0xC85438, 0x5A3A48 },                     // Tengu: vivid vermilion, crimson-mask, crow-indigo, storm-plum, autumn-copper
            new[] { 0x563A2C, 0x8A5A38, 0xF4ECE0, 0x2C344C, 0xB46E42, 0x6E4834, 0x3C3230 },           // Oxhead: mahogany, chestnut-bull, sacred-white, iron-slate, russet-bronze, charcoal-bull
            new[] { 0xAE6E44, 0x443632, 0xDCD4CC, 0x7A849A, 0xD4AE74, 0x884A2C, 0xF4EFE8 },           // Horseface: chestnut, black-stallion, dapple-grey, blue-roan, palomino, bay, white-steed
            new[] { 0xFFBEA4, 0xF6764C, 0x9AC4DE, 0x8EC05C, 0xE85234, 0x3CC8C8, 0xF4A236 },           // Shrimpfolk: coral-peach, lobster-vermilion, sea-glass, peacock-mantis green, cyan-irid, amber-shrimp
            new[] { 0xE84632, 0x467CB4, 0x8E7244, 0xFA8632, 0xC42E28, 0x38968C, 0xA85834 },           // Crabfolk: reef-crimson, blue-swimmer, stone-crab, tangerine, king-scarlet, jade-crab
            new[] { 0xD0E0F2, 0xB0CCF4, 0xCCB6F0, 0x9EDAC8, 0xE8D4F8, 0xA4B8EC, 0xF4E4C8 },           // Starborn: astral-porcelain, nebula-blue, cosmos-lilac, aurora-mint, stardust-gold
            new[] { 0x6EC442, 0xB49A42, 0x32B49E, 0x8656AE, 0x94D848, 0xF0A4B8, 0x4A8C3C },           // Mantid: leaf-emerald, autumn-gold, jade-teal, orchid-mantis pink, royal-violet, forest-green
            new[] { 0xFCE0C4, 0xF0BC92, 0xAC6E44, 0xFAF6F4, 0xDCEEFF, 0xC8D4E4, 0xE4D8F0 },           // Android: synthetic peach, tan, bronze, pearl-ceramic, ice-cyan, titanium-silver
            new[] { 0x627494, 0x8498BA, 0x6E5B48, 0x9AB0CE, 0x4A5670, 0xB88848, 0x7A848E },           // Automaton: P.E.K.K.A steel-blue, silver-plate, antique-bronze, cobalt-iron, brass-golem
        };


        private static readonly int[] HairTones = { 0x2C221A, 0x54321C, 0x8A5026, 0xCA923A, 0xEECA68, 0xD85636, 0x1E2230 };
        private static readonly int[] SyntheticHair = { 0xECEEF8, 0x58E0F4, 0xF69AC8 };


        // Per region: three wardrobes of (cloth, second cloth, accent), taken from the roofs, walls and trim of the
        // same region's buildings so a crowd belongs to its street.
        // PA-23: Lifted into Clash Royale's crisp, high-saturation miniature palette with clear figure/ground contrast.
        private static readonly int[][] Wardrobe =
        {
            new[] { 0x4E8E3E, 0xE8D8AE, 0xC45232, 0x985A34, 0xF2E6C6, 0x5EA442, 0x2E7A66, 0xDCA844, 0xF2E6C6 }, // Meadow
            new[] { 0xB43628, 0x322C3A, 0xFF9436, 0x564E60, 0xD67E32, 0xB43628, 0x2A2E3E, 0x8A5C44, 0xF0AE38 }, // Lava
            new[] { 0x266A82, 0xECF4FA, 0x966C4E, 0x6C829C, 0xF6FAFE, 0x2E425C, 0x966C4E, 0xEEF6FC, 0x266A82 }, // Ice
            new[] { 0x324686, 0x8E9EB4, 0x38B496, 0x5E6E8A, 0x26304E, 0xE6B03C, 0x38B496, 0xBCA88A, 0x324686 }, // Storm
            new[] { 0x7248C2, 0xE6C48E, 0x2AA2B2, 0xD6A66C, 0x48388A, 0xEC9ECE, 0x2AA2B2, 0xE6C48E, 0x7248C2 }, // Crystal
            new[] { 0x243066, 0x74629C, 0xECC04E, 0x524878, 0xECC04E, 0x243066, 0x74629C, 0x1C244E, 0xFFD062 }, // Twilight
            // REQ: characters.md#外觀 (Q-A30) — the newer planets' own dyes.
            new[] { 0x264492, 0x985E30, 0xF0B228, 0x7C3C24, 0xEFE0B6, 0x247C7C, 0x2E6E46, 0xE4CA94, 0xDA4E2A }, // Ocean: indigo, teak, turmeric; batik brown; palm
            new[] { 0xC6642A, 0x283676, 0xF4C22C, 0x9E3820, 0xEFE0B2, 0x268C52, 0x262C3E, 0xE4A848, 0xD42E26 }, // Gale: ochre, indigo, gold; red earth; black
            new[] { 0xF29024, 0xF6F0E0, 0xE8B432, 0xC62662, 0xF0D08A, 0x249C74, 0x2652A4, 0xF2A234, 0xE8B432 }, // Radiant: saffron, white, gold; magenta; blue
            new[] { 0x343E52, 0xEEF2F6, 0x24D4E8, 0x1E2434, 0x8694A8, 0xF2448E, 0x4E607A, 0xDCE4EC, 0xF4CE2A }, // Metropolis: steel-indigo, white, neon cyan
        };


        // Natural fibres before dye: warm linen, golden oat, cool slate wool, rich walnut, cool steel-indigo felt.
        private static readonly int[] Undyed = { 0xF2E7CE, 0xDDD0B4, 0x8290A8, 0x7A563E, 0x2E3854 };


        // Hair dyes a town might take up: rust, plum, teal, ink blue, bleach, moss.
        private static readonly int[] DyeTones = { 0xCC482C, 0x7A2E6C, 0x249C9C, 0x284092, 0xF2E8C6, 0x568C36 };


        private static readonly int[] RegionGlow =
        {
            0xFFD87A, 0xFF8E38, 0xFFE6A4, 0xBCEAFF, 0x94F6E4, 0xFFD064, 0xFFD68A, 0xFFC05E, 0xFFE684, 0x82F4FF,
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
                // PA-23: Warm, luminous skin treatment — illness softens hue without turning living flesh muddy grey.
                l.Skin = WarmLuminousSkin(skin, spec.Race, spec.Health01);
                l.Bone = Hex(0xF4ECD8);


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
                l.Hair = Color.Lerp(hair, Hex(0xE2DFD6), grey);


                int set = math.min(2, (int)(3f * math.saturate(spec.Textile01 + 0.10f * Gauss(ref rng)))) * 3;
                int[] wardrobe = Wardrobe[(int)palette];
                Color cloth = Hex(wardrobe[set]), cloth2 = Hex(wardrobe[set + 1]), accent = Hex(wardrobe[set + 2]);
                // The era decides what the cloth is made of; the region still shows through as its dye.
                switch (l.UpperEra)
                {
                    case ArchEra.Primal:
                        cloth = Color.Lerp(cloth, Hex(0xA87A4E), 0.52f);
                        cloth2 = Color.Lerp(cloth2, Hex(0xD8BE94), 0.45f);
                        break;
                    case ArchEra.Industrial:
                        cloth = Color.Lerp(cloth, Hex(0x323C54), 0.32f);
                        break;
                    case ArchEra.Steampunk:
                        cloth2 = Color.Lerp(cloth2, Hex(0x764828), 0.42f);
                        accent = Color.Lerp(accent, Hex(0xE8B43C), 0.62f);
                        break;
                    case ArchEra.Future:
                        cloth = Color.Lerp(cloth, Hex(0xEAF2F8), 0.52f);
                        cloth2 = Color.Lerp(cloth2, Hex(0x2E3E66), 0.48f);
                        break;
                    case ArchEra.Wasteland:
                        cloth = Color.Lerp(cloth, Hex(0x9A8468), 0.45f);
                        cloth2 = Color.Lerp(cloth2, Hex(0x524A56), 0.45f);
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
                float value = math.clamp(0.07f * Gauss(ref rng), -0.18f, 0.16f);
                l.Cloth = Retint(cloth, hue, culture.SatScale, value);
                l.Cloth2 = Retint(cloth2, hue * 0.5f, culture.SatScale, value);
                l.Accent = Retint(accent, culture.HueShift, math.max(1.08f, culture.SatScale), 0.04f);


                // PA-23: Sculpted warm saddle leather, gilded gold vs. cool steel-indigo metal, and luminous region glow.
                l.Leather = Shade(Hex(0x76482B), math.clamp(1f + 0.1f * Gauss(ref rng), 0.76f, 1.24f));
                l.Metal = PickMetalTone(l.UpperEra, palette, spec.Role);
                l.Glow = l.UpperEra == ArchEra.Future ? Color.Lerp(Hex(0x78F4FF), Hex(RegionGlow[(int)palette]), 0.35f)
                    : Hex(RegionGlow[(int)palette]);


                // PA-23: Strengthen race & role color identity for 6-12 m readability, then enforce crisp upper/lower layering.
                ApplyRoleTheme(spec.Role, spec.Seed, ref l.Cloth, ref l.Cloth2, ref l.Accent, ref l.Leather, ref l.Metal, ref l.Glow);
                ApplyRaceTheme(spec.Race, ref l.Cloth, ref l.Cloth2, ref l.Accent, ref l.Metal, ref l.Glow);
                SeparateGarmentLayers(ref l.Cloth, ref l.Cloth2, ref l.Accent);


                l.Grown = math.lerp(0.52f, 1f, math.smoothstep(0.03f, 0.25f, spec.Age01));
                l.Child = young;
                l.Cut = PickCut(spec, l, culture, ref rng);
                l.Skirt = l.Cut == Cut.Robe || l.Cut == Cut.Dress || l.Cut == Cut.Wrap;
                l.Fall = l.Cut == Cut.Robe ? 0.93f
                    : l.Cut == Cut.Wrap ? math.lerp(0.3f, 0.45f, rng.NextFloat())
                    : math.lerp(0.5f, 0.92f, rng.NextFloat());
                l.Piece = rng.NextFloat() < 0.7f;
                l.Hat = rng.NextFloat() < culture.HatOdds;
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
                l.Cane = !l.Child && !spec.Archetype.IsCustom && (spec.Health01 < 0.35f || (old > 0.5f && spec.Health01 < 0.6f));
                l.Bandaged = !spec.Archetype.IsCustom && spec.Health01 < 0.45f && spec.Race != NpcRace.Skeleton && spec.Race != NpcRace.Automaton;
                // PA-25: Apply AmateurBattler / VillainGrunt Clash Royale palette & silhouette lock.
                ApplyArchetypeTheme(spec, ref l);
                return l;
            }
        }


        // ---- PA-23 Clash Royale miniature color harmony helpers (zero-alloc, deterministic) --------------------


        private static Color WarmLuminousSkin(Color skin, NpcRace race, float health01)
        {
            bool coolPaleRace = race == NpcRace.Zombie || race == NpcRace.Skeleton || race == NpcRace.Vampire ||
                                race == NpcRace.Starborn || race == NpcRace.Automaton;
            float pallor = (1f - math.saturate(health01)) * (coolPaleRace ? 0.36f : 0.28f);
            Color pallorTarget = coolPaleRace ? Hex(0xCBD3DE) : Hex(0xE6D4C2);
            Color c = Color.Lerp(skin, pallorTarget, pallor);


            if (coolPaleRace)
            {
                c.a = 1f;
                return c;
            }


            // Preserve warm translucent flesh glow: prevent muddy grey-brown compression under shadow shading.
            Color.RGBToHSV(c, out float h, out float s, out float v);
            float liftedV = math.clamp(v * 1.04f + 0.02f, 0.30f, 0.98f);
            float cleanS = s > 0.08f ? math.clamp(s * 1.07f, s, 0.88f) : s;
            Color warm = Color.HSVToRGB(h, cleanS, liftedV);
            // Gentle peach-gold subsurface warmth on human/elf/dwarf/angel/android skin tones.
            if (race == NpcRace.Human || race == NpcRace.Elf || race == NpcRace.Dwarf ||
                race == NpcRace.Angel || race == NpcRace.Android)
            {
                warm = Color.Lerp(warm, Hex(0xFFE0C2), 0.08f);
            }


            warm.a = 1f;
            return warm;
        }


        private static Color CoolShadow(Color c, float factor)
        {
            Color darkened = Shade(c, factor);
            // Supercell-style cool steel-indigo shadow tint prevents dark fabrics from crushing into muddy black.
            Color tinted = Color.Lerp(darkened, Hex(0x223052), 0.28f);
            tinted.a = 1f;
            return tinted;
        }


        private static Color SculptChroma(Color c, float satBoost, float minVal, float maxVal)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            float nextS = s > 0.12f ? math.clamp(s * satBoost, 0.24f, 0.92f) : s;
            float nextV = math.clamp(v, minVal, maxVal);
            Color o = Color.HSVToRGB(h, nextS, nextV);
            o.a = 1f;
            return o;
        }


        private static Color PickMetalTone(ArchEra era, ArchRegion palette, NpcRole role)
        {
            // Authority and ceremonial roles carry warm gilded gold highlights; martial/industrial roles carry cool steel-indigo.
            if (role == NpcRole.Leader || role == NpcRole.Cleric || role == NpcRole.Performer)
            {
                return Hex(0xF2C248);
            }


            if (role == NpcRole.Merchant)
            {
                return Hex(0xE8B43C);
            }


            if (era == ArchEra.Steampunk || palette == ArchRegion.Radiant || palette == ArchRegion.Twilight)
            {
                return Hex(0xEAB840);
            }


            if (era == ArchEra.Future)
            {
                return Hex(0xB8D4F0);
            }


            if (era == ArchEra.Wasteland || era == ArchEra.Primal)
            {
                return Hex(0xC2844C);
            }


            if (role == NpcRole.Guard || role == NpcRole.Miner || role == NpcRole.Artisan || era == ArchEra.Industrial)
            {
                return Hex(0x8AA6CC);
            }


            return Hex(0x98B0CE);
        }


        // PA-25 rev 3: Curated Clash Royale multi-color clothing palettes for all 14 existing NPC roles
        // (5 vibrant, role-authentic multi-color outfits per role = 70 outfits, deterministic via spec.Seed).
        private readonly struct RoleColorSwatch
        {
            public readonly int Cloth, Cloth2, Accent, Leather, Metal, Glow;
            public RoleColorSwatch(int c1, int c2, int acc, int lea, int met, int glw)
            {
                Cloth = c1; Cloth2 = c2; Accent = acc; Leather = lea; Metal = met; Glow = glw;
            }
        }

        private static readonly RoleColorSwatch[][] RoleMultiPalettes =
        {
            // 0: None (Civilian — warm, vibrant Clash Royale townsfolk variety, distinct from battlers & villains)
            new[]
            {
                new RoleColorSwatch(0xC85A42, 0xF0E6D2, 0xE6A83A, 0x6E4832, 0xB8A488, 0x000000),
                new RoleColorSwatch(0x3E8A58, 0xE8DEC8, 0xE29A38, 0x6A4A30, 0xB8A682, 0x000000),
                new RoleColorSwatch(0x3A74B8, 0x2E3B56, 0xECA63E, 0x644430, 0xA8B8CC, 0x000000),
                new RoleColorSwatch(0xD89A32, 0x4E3E36, 0x42987C, 0x5E3E2A, 0xC8AA68, 0x000000),
                new RoleColorSwatch(0x7C54A8, 0xEAE2D6, 0xE8AE42, 0x5C4238, 0xBCA894, 0x000000),
            },
            // 1: Farmer
            new[]
            {
                new RoleColorSwatch(0x5CA038, 0x8A5C38, 0xE89236, 0x6E482C, 0xC49C54, 0x000000),
                new RoleColorSwatch(0xC84A38, 0x3E587A, 0xF0B842, 0x68442C, 0xC8A258, 0x000000),
                new RoleColorSwatch(0xD87A2E, 0x4A6838, 0xF2C848, 0x664428, 0xBE964C, 0x000000),
                new RoleColorSwatch(0xCCA432, 0x6C4A32, 0x549844, 0x5E3E28, 0xB89452, 0x000000),
                new RoleColorSwatch(0x648E58, 0xA6623E, 0xEAB248, 0x684830, 0xBFA060, 0x000000),
            },
            // 2: Fisher
            new[]
            {
                new RoleColorSwatch(0x2682BE, 0x243A5E, 0xEE7E48, 0x5E4230, 0x9CB4CC, 0x000000),
                new RoleColorSwatch(0x1E7E8C, 0xE6EEF4, 0xF0963E, 0x584030, 0xA6BAC8, 0x000000),
                new RoleColorSwatch(0xC2443C, 0x223658, 0xF2C246, 0x5C3E2C, 0xB0BAC8, 0x000000),
                new RoleColorSwatch(0x369488, 0x264454, 0xF4BA42, 0x604432, 0xA2B8C8, 0x000000),
                new RoleColorSwatch(0x46689A, 0x2A3850, 0xEA8A3C, 0x5C4232, 0xA8B8CA, 0x000000),
            },
            // 3: Forager
            new[]
            {
                new RoleColorSwatch(0x2B824E, 0x4A3A2C, 0xDC6832, 0x7A4A28, 0xB89858, 0x000000),
                new RoleColorSwatch(0x467C3E, 0x6E482E, 0xE4A638, 0x724426, 0xB49252, 0x000000),
                new RoleColorSwatch(0xC6682C, 0x2E4E34, 0xE8B844, 0x6C4226, 0xC09A54, 0x000000),
                new RoleColorSwatch(0x3A8A6C, 0x42382E, 0xD85648, 0x70462A, 0xB69A60, 0x000000),
                new RoleColorSwatch(0x6C8838, 0x583C28, 0xE28836, 0x76482A, 0xBA9654, 0x000000),
            },
            // 4: Miner
            new[]
            {
                new RoleColorSwatch(0x3A4E74, 0x283248, 0xF09630, 0x60402A, 0xB0A494, 0xFFBA58),
                new RoleColorSwatch(0x9C4434, 0x2E303C, 0xF2B23A, 0x5A3C28, 0xB89A78, 0xFFC264),
                new RoleColorSwatch(0x2E5C8E, 0x262E3E, 0xF4C43E, 0x5E402C, 0xA4B4C8, 0xFFD068),
                new RoleColorSwatch(0x6E523A, 0x32303A, 0xEC8E2E, 0x583C26, 0xC29864, 0xFFB24C),
                new RoleColorSwatch(0x3C6874, 0x2A343E, 0xE89C34, 0x5C3E28, 0xACB6C0, 0xFFBE58),
            },
            // 5: Laborer
            new[]
            {
                new RoleColorSwatch(0x44608C, 0x343E54, 0xDC9438, 0x66442C, 0x9CA8B8, 0x000000),
                new RoleColorSwatch(0xA88246, 0x2E3A52, 0xD86434, 0x62422A, 0xA8A090, 0x000000),
                new RoleColorSwatch(0xA6483C, 0x363A46, 0xE6A63C, 0x5E3E28, 0xA0A8B4, 0x000000),
                new RoleColorSwatch(0x526E44, 0x383630, 0xE49C38, 0x64422A, 0xACA28C, 0x000000),
                new RoleColorSwatch(0x526274, 0x323640, 0xDC7A36, 0x60402A, 0xA4AEB8, 0x000000),
            },
            // 6: Artisan
            new[]
            {
                new RoleColorSwatch(0xCC6228, 0x3A3236, 0xECB23C, 0x884E28, 0xD4A852, 0x000000),
                new RoleColorSwatch(0x9E2E44, 0x322E3C, 0xF0C044, 0x7C4626, 0xD8B058, 0x000000),
                new RoleColorSwatch(0x28788E, 0x2E3648, 0xECA838, 0x804A28, 0xCCA454, 0x000000),
                new RoleColorSwatch(0x2E8458, 0x34383E, 0xE6963C, 0x7E4826, 0xD09E56, 0x000000),
                new RoleColorSwatch(0xB87A2A, 0x363238, 0xDC5838, 0x7A4424, 0xC8A258, 0x000000),
            },
            // 7: Merchant
            new[]
            {
                new RoleColorSwatch(0xBE2C4E, 0x2A3656, 0xF2C242, 0x6E422C, 0xF0C448, 0x000000),
                new RoleColorSwatch(0x24825E, 0x263448, 0xF4C844, 0x68422C, 0xF2C84C, 0x000000),
                new RoleColorSwatch(0x2C54A8, 0x242C4A, 0xF6CA46, 0x66402C, 0xF0C648, 0x000000),
                new RoleColorSwatch(0x963282, 0xEDE4D4, 0xF4C442, 0x6A422E, 0xF2C64A, 0x000000),
                new RoleColorSwatch(0xD46A28, 0x283654, 0xF6CE48, 0x684028, 0xF0C244, 0x000000),
            },
            // 8: Scholar
            new[]
            {
                new RoleColorSwatch(0x2B489E, 0x222D4E, 0xEAB844, 0x64442E, 0xD8B458, 0x000000),
                new RoleColorSwatch(0x266A56, 0x223438, 0xECC048, 0x62422C, 0xD6B256, 0x000000),
                new RoleColorSwatch(0x8E2E4A, 0x2A2438, 0xE8C252, 0x60402C, 0xCBD4E4, 0x000000),
                new RoleColorSwatch(0x3E3E8C, 0x262646, 0xF0C44C, 0x624230, 0xDCBA5C, 0x000000),
                new RoleColorSwatch(0x347892, 0x243444, 0xE8B444, 0x64442E, 0xD4AC56, 0x000000),
            },
            // 9: Healer
            new[]
            {
                new RoleColorSwatch(0x26AC84, 0xEEF4E4, 0xF2CE54, 0x6E5238, 0xDCE6D8, 0x96F6D8),
                new RoleColorSwatch(0x3298B8, 0xF0F6FA, 0xF0CA52, 0x684E38, 0xD8E8F2, 0x8EEEFF),
                new RoleColorSwatch(0xD46E8C, 0xF8F0F2, 0xF4CC58, 0x70503C, 0xEADCE0, 0xFFB8D0),
                new RoleColorSwatch(0x46B072, 0xF2F6EA, 0xF2C84C, 0x6C5036, 0xDCE8D4, 0xA4FAC4),
                new RoleColorSwatch(0x7E74BE, 0xF2F0F8, 0xF4CE56, 0x6A4E3A, 0xE0DCF0, 0xC8C0FF),
            },
            // 10: Cleric
            new[]
            {
                new RoleColorSwatch(0xF4EAD2, 0x32569E, 0xF4C646, 0x70543A, 0xF4C84E, 0xFFE88C),
                new RoleColorSwatch(0xF2EEF2, 0xA82E42, 0xF6CA48, 0x6E4E38, 0xF6CE52, 0xFFE28A),
                new RoleColorSwatch(0xF4E6C4, 0x5E3896, 0xF8CE4A, 0x6C4E3A, 0xF6CA4C, 0xFFEA96),
                new RoleColorSwatch(0xECF4F0, 0x287C64, 0xF4C648, 0x6A5038, 0xF2C84E, 0xAEFCE0),
                new RoleColorSwatch(0xE8F0F8, 0x2A6AA4, 0xF6CC4A, 0x6A4E38, 0xF4CA50, 0xA6E4FF),
            },
            // 11: Performer
            new[]
            {
                new RoleColorSwatch(0xDC387C, 0x2C3A7E, 0xF8CC3E, 0x644034, 0xF4C848, 0x000000),
                new RoleColorSwatch(0x26A8B8, 0x7A2E8C, 0xF8D042, 0x604034, 0xF4CA4A, 0x000000),
                new RoleColorSwatch(0xE03E36, 0x382C7E, 0xF6CA3E, 0x643E30, 0xF4C646, 0x000000),
                new RoleColorSwatch(0x2CAE68, 0x283A68, 0xF69638, 0x624230, 0xF2C446, 0x000000),
                new RoleColorSwatch(0x8838CC, 0x284C8C, 0xF8D244, 0x624034, 0xF6CC4A, 0x000000),
            },
            // 12: Guard
            new[]
            {
                new RoleColorSwatch(0x2B5FC8, 0x263250, 0xEE4438, 0x5C402C, 0x9CBCE0, 0x000000),
                new RoleColorSwatch(0xB83232, 0x2E2838, 0xF2C442, 0x5A3C28, 0xB8C4D4, 0x000000),
                new RoleColorSwatch(0x287E52, 0x24343C, 0xF0C244, 0x5C402A, 0xAEC2D4, 0x000000),
                new RoleColorSwatch(0x364498, 0x242A48, 0xF4C848, 0x5A3E2C, 0xC8D2E2, 0x000000),
                new RoleColorSwatch(0xC27828, 0x2E3240, 0x3474C8, 0x5E4028, 0xB6C2D2, 0x000000),
            },
            // 13: Leader
            new[]
            {
                new RoleColorSwatch(0x782EB8, 0x2A2852, 0xF6C842, 0x664232, 0xF8CE4E, 0xFFE074),
                new RoleColorSwatch(0xB22642, 0x2A2438, 0xF8CC44, 0x644030, 0xF8D050, 0xFFE47C),
                new RoleColorSwatch(0x244EA8, 0x222A48, 0xF8CE46, 0x624030, 0xF8CE4E, 0xFFE278),
                new RoleColorSwatch(0x227A58, 0x223438, 0xF6CA44, 0x624230, 0xF6CC4C, 0xFFE074),
                new RoleColorSwatch(0xEFE4CC, 0x5E2C88, 0xF8CE48, 0x684634, 0xF8D050, 0xFFE888),
            },
        };

        private static int RolePaletteIndex(NpcRole role)
        {
            switch (role)
            {
                case NpcRole.Farmer: return 1;
                case NpcRole.Fisher: return 2;
                case NpcRole.Forager: return 3;
                case NpcRole.Miner: return 4;
                case NpcRole.Laborer: return 5;
                case NpcRole.Artisan: return 6;
                case NpcRole.Merchant: return 7;
                case NpcRole.Scholar: return 8;
                case NpcRole.Healer: return 9;
                case NpcRole.Cleric: return 10;
                case NpcRole.Performer: return 11;
                case NpcRole.Guard: return 12;
                case NpcRole.Leader: return 13;
                default: return 0;
            }
        }

        private static void ApplyRoleTheme(NpcRole role, ulong seed, ref Color cloth, ref Color cloth2, ref Color accent,
            ref Color leather, ref Color metal, ref Color glow)
        {
            int rIdx = RolePaletteIndex(role);
            RoleColorSwatch[] swatches = RoleMultiPalettes[rIdx];
            ulong mix = seed ^ ((ulong)(rIdx + 1) * 0x9E3779B97F4A7C15UL);
            mix ^= mix >> 33;
            mix *= 0xFF51AFD7ED558CCDUL;
            mix ^= mix >> 33;
            RoleColorSwatch sw = swatches[(int)(mix % (ulong)swatches.Length)];

            float cW = role == NpcRole.None ? 0.50f : 0.56f;
            float c2W = role == NpcRole.None ? 0.42f : 0.48f;
            float aW = role == NpcRole.Leader || role == NpcRole.Performer ? 0.62f : 0.54f;
            cloth = Color.Lerp(cloth, Hex(sw.Cloth), cW);
            cloth2 = Color.Lerp(cloth2, Hex(sw.Cloth2), c2W);
            accent = Color.Lerp(accent, Hex(sw.Accent), aW);
            leather = Color.Lerp(leather, Hex(sw.Leather), 0.40f);
            metal = Color.Lerp(metal, Hex(sw.Metal), role == NpcRole.Guard || role == NpcRole.Leader ? 0.62f : 0.42f);
            if (sw.Glow != 0)
            {
                glow = Color.Lerp(glow, Hex(sw.Glow), 0.45f);
            }
        }


        private static void ApplyRaceTheme(NpcRace race, ref Color cloth, ref Color cloth2, ref Color accent,
            ref Color metal, ref Color glow)
        {
            switch (race)
            {
                case NpcRace.Elf:
                    accent = Color.Lerp(accent, Hex(0x34B878), 0.24f);
                    metal = Color.Lerp(metal, Hex(0xECC454), 0.28f);
                    break;
                case NpcRace.Dwarf:
                    accent = Color.Lerp(accent, Hex(0xEC9C30), 0.28f);
                    metal = Color.Lerp(metal, Hex(0xD8A844), 0.24f);
                    break;
                case NpcRace.Goblin:
                    accent = Color.Lerp(accent, Hex(0xE4662C), 0.26f);
                    break;
                case NpcRace.Orc:
                    cloth2 = Color.Lerp(cloth2, Hex(0x2C2E42), 0.22f);
                    accent = Color.Lerp(accent, Hex(0xDC3E2E), 0.30f);
                    break;
                case NpcRace.Angel:
                    cloth = Color.Lerp(cloth, Hex(0xF8F2E2), 0.24f);
                    accent = Color.Lerp(accent, Hex(0xF8CE4E), 0.42f);
                    metal = Color.Lerp(metal, Hex(0xFAD458), 0.50f);
                    glow = Color.Lerp(glow, Hex(0xFFF09A), 0.45f);
                    break;
                case NpcRace.Demon:
                    cloth2 = Color.Lerp(cloth2, Hex(0x242440), 0.28f);
                    accent = Color.Lerp(accent, Hex(0xF04434), 0.36f);
                    glow = Color.Lerp(glow, Hex(0xFF7038), 0.40f);
                    break;
                case NpcRace.Dragonkin:
                    accent = Color.Lerp(accent, Hex(0xF2BE3E), 0.34f);
                    metal = Color.Lerp(metal, Hex(0xEAB840), 0.35f);
                    break;
                case NpcRace.Vampire:
                    cloth = Color.Lerp(cloth, Hex(0x4E1E3C), 0.26f);
                    cloth2 = Color.Lerp(cloth2, Hex(0x202238), 0.28f);
                    accent = Color.Lerp(accent, Hex(0xDC2E44), 0.38f);
                    break;
                case NpcRace.Merfolk:
                    accent = Color.Lerp(accent, Hex(0x32C8C8), 0.30f);
                    glow = Color.Lerp(glow, Hex(0x78F2E8), 0.35f);
                    break;
                case NpcRace.Starborn:
                    accent = Color.Lerp(accent, Hex(0x64DCFF), 0.34f);
                    glow = Color.Lerp(glow, Hex(0x90EEFF), 0.45f);
                    break;
                case NpcRace.Android:
                    accent = Color.Lerp(accent, Hex(0x38D4F0), 0.28f);
                    metal = Color.Lerp(metal, Hex(0xB8D6F2), 0.40f);
                    break;
                case NpcRace.Automaton:
                    metal = Color.Lerp(metal, Hex(0x88A6CE), 0.40f);
                    accent = Color.Lerp(accent, Hex(0xF0B83C), 0.34f);
                    break;
                case NpcRace.Tengu:
                    accent = Color.Lerp(accent, Hex(0xDC3C2C), 0.30f);
                    break;
            }
        }


        private static void SeparateGarmentLayers(ref Color upper, ref Color lower, ref Color accent)
        {
            upper = SculptChroma(upper, 1.12f, 0.24f, 0.94f);
            lower = SculptChroma(lower, 1.06f, 0.20f, 0.92f);
            accent = SculptChroma(accent, 1.18f, 0.52f, 0.98f);


            Color.RGBToHSV(upper, out float hU, out float sU, out float vU);
            Color.RGBToHSV(lower, out float hL, out float sL, out float vL);


            // Enforce crisp upper/lower value separation (>= 0.24) so silhouettes read cleanly at 6-12 m.
            if (math.abs(vU - vL) < 0.24f)
            {
                lower = vU >= 0.44f
                    ? CoolShadow(lower, 0.62f)
                    : Color.Lerp(lower, Hex(0xF4E8CE), 0.56f);
                Color.RGBToHSV(lower, out hL, out sL, out vL);
            }


            // Enforce hue separation when both garments are chromatic so torso and legs never merge into one block.
            float hueDelta = math.abs(hU - hL);
            hueDelta = math.min(hueDelta, 1f - hueDelta);
            if (sU > 0.18f && sL > 0.18f && hueDelta < 0.085f)
            {
                float shift = vL < vU ? 0.095f : -0.095f;
                lower = Color.HSVToRGB(math.frac(hL + shift + 1f), math.clamp(sL * 0.96f, 0.22f, 0.88f), vL);
                lower.a = 1f;
            }


            // Keep trim/accent unmistakably distinct from the upper garment (warm gilded fallback when too close).
            Color.RGBToHSV(accent, out float hA, out float sA, out float vA);
            float accentHueDelta = math.abs(hU - hA);
            accentHueDelta = math.min(accentHueDelta, 1f - accentHueDelta);
            if (math.abs(vU - vA) < 0.18f && accentHueDelta < 0.09f)
            {
                accent = Color.Lerp(accent, Hex(0xF4C446), 0.65f);
                accent.a = 1f;
            }
            else if (sA < 0.42f && vA < 0.82f)
            {
                accent = Color.HSVToRGB(hA, math.max(sA, 0.52f), math.max(vA, 0.62f));
                accent.a = 1f;
            }
        }


        // PA-25 rev 18: Dedicated 6-to-8-tone hair / mane / crest / plume color spectra for EVERY single one of the 25 races
        private static readonly int[][] RaceHairTones =
        {
            new[] { 0x1E2230, 0x2C221A, 0x54321C, 0x8A5026, 0xCA923A, 0xEECA68, 0xD85636, 0x9A8C84 }, // Human
            new[] { 0xF4F0E4, 0xEECA68, 0xD8E8D8, 0xA86E42, 0x242A3C, 0xE8C4A8, 0xC8D8F0 },           // Elf: moon-silver, gold, sylvan-mint, copper, raven, rose-gold, star-silver
            new[] { 0xC85A28, 0x9C3E1C, 0x2C221A, 0x7A828E, 0xD49A3E, 0x54321C, 0xDCD8D0 },           // Dwarf: flame-copper, auburn, charcoal, iron-grey, honey-blonde, chestnut, frost
            new[] { 0x2C221A, 0x3E2E22, 0x7A321C, 0x4A5A28, 0x8E7A4A, 0x1E2028 },                     // Goblin: soot-black, rust-brown, burnt-red, bog-moss, dirty-straw
            new[] { 0x1E2028, 0x2C221A, 0x6E2A22, 0x8A7A68, 0xB83228, 0x3A4236 },                     // Orc: jet-black, war-crimson, ash-grey, bone-bleached, dark-iron
            new[] { 0xFAF0DE, 0xE44C3C, 0xFACF4A, 0x2E5496, 0x282E3E, 0x44AA94 },                     // Avian: crest plumes
            new[] { 0x5EE0BC, 0x9280E8, 0xFF7E62, 0x247C9C, 0x324686, 0xE8F6FA },                     // Merfolk: seafoam, reef-violet, coral-pink, deep-kelp, ocean-indigo, pearl
            new[] { 0xD4B454, 0xE87238, 0x3EA692, 0x985A34, 0xC43E28, 0xF2C242 },                     // Lizardfolk: dorsal crest scales
            new[] { 0xE8B238, 0x2C221A, 0xDA402E, 0xF4ECE0, 0x3890D8, 0x8E3CA8 },                     // Dragonkin: draconic crest & whisker hues
            new[] { 0x383E4C, 0x5A6258, 0x6E6454, 0x485046, 0x7A7268, 0x2E3438 },                     // Zombie: decayed ash, moss-grey, faded brown, grave-slate
            new[] { 0xFAF2E0, 0xECE0C6, 0xC8D6E8, 0xD8CCB4, 0xE8C884, 0xA8B8CC },                     // Skeleton: crown & bone-trim tint
            new[] { 0x485068, 0x2C2830, 0x8A6448, 0xD4B07A, 0xE8E4DC, 0x5A3A2C },                     // Werewolf: mane & ruff fur tones
            new[] { 0x1E2230, 0xEAE4F0, 0x8A1C34, 0xD8D0E4, 0x322248, 0x141620 },                     // Vampire: raven, silver-moon, crimson-wine, platinum, midnight-violet
            new[] { 0xFCF8EC, 0xF6D472, 0xE8B858, 0xF4D4C8, 0xD8E8FA, 0xE29E4C },                     // Angel: pearl-white, sunlit gold, champagne, rose-gold, sky-silver, honey
            new[] { 0x1E202E, 0xA8202E, 0xE8E0EC, 0x5A2C8A, 0xD85A24, 0x2C3454 },                     // Demon: obsidian, magma-crimson, ash-white, abyssal-violet, ember-orange
            new[] { 0x8A4824, 0xD69C42, 0x3A2E28, 0xD8D4CC, 0xB83C28, 0x5E4232 },                     // Simian: chestnut, golden-king, ebony, silver-mane, fiery-red
            new[] { 0x262C3E, 0x181C28, 0xEAE4DA, 0xB83228, 0x3A4668, 0x4A3832 },                     // Tengu: crow-black, mountain-white, crimson-crest, indigo-plume
            new[] { 0x2C221A, 0x563A2C, 0x1E2028, 0x8A5A38, 0xC8B8A2, 0x3C3440 },                     // Oxhead: bull-mane dark brown, black, bronze, ash-horn
            new[] { 0x1E202E, 0x382820, 0x7A4828, 0xF0E8DC, 0x8E8680, 0xB88642 },                     // Horseface: jet-black, dark-bay, chestnut, snow-mane, dapple-silver, flaxen-gold
            new[] { 0xF6764C, 0x26E2D8, 0xF4C846, 0xE8422C, 0x9AC4DE, 0x78D448 },                     // Shrimpfolk: antenna & crest highlights
            new[] { 0xB43628, 0xFA8632, 0xE8BC7C, 0x3264A0, 0xC45C32, 0xF4C846 },                     // Crabfolk: shell & crest highlights
            new[] { 0xCCB6F0, 0x88ECFF, 0xF4E8FF, 0x7A8CE8, 0xFFE494, 0x9CF4D4 },                     // Starborn: nebula-lilac, astral-cyan, starlight-white, cosmic-blue, solar-gold
            new[] { 0x32B49E, 0xB4E852, 0xE8B432, 0xF09AC0, 0x58A838, 0x9A6CE0 },                     // Mantid: jade, lime-blade, amber-gold, orchid-pink, emerald
            new[] { 0xECEEF8, 0x58E0F4, 0xF69AC8, 0x242A3A, 0xA888F4, 0xF4D468, 0x3878E8 },           // Android: pearl-white, cyber-cyan, sakura-pink, jet-black, neon-violet, gold, cobalt
            new[] { 0x343C54, 0xF2448E, 0x38E8FF, 0xE8B432, 0x9AB0CE, 0xFF6836 },                     // Automaton: visor & crest trim
        };

        private static Color RaceHairTone(NpcRace race, int hairPick, ref Pcg32 rng)
        {
            int idx = (int)race;
            int[] palette = (idx >= 0 && idx < RaceHairTones.Length) ? RaceHairTones[idx] : HairTones;
            int pick = (int)((uint)(hairPick + (int)rng.NextUInt((uint)palette.Length)) % (uint)palette.Length);
            Color baseCol = Hex(palette[pick]);
            return race == NpcRace.Zombie ? Color.Lerp(baseCol, Hex(0x6E726A), 0.30f) : baseCol;
        }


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
                    return new Culture { SatScale = 1.06f, HatOdds = 0.55f, DyedHairOdds = dyed, FavouredCut = -1, FavouredHair = -1 };
                }


                var rng = new Pcg32(seed, 0x43554C54ul);
                return new Culture
                {
                    HueShift = math.clamp(0.035f * Gauss(ref rng), -0.08f, 0.08f),
                    SatScale = math.clamp(1.08f + 0.16f * Gauss(ref rng), 0.86f, 1.38f),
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
        // PA-25 rev 18: All 25 races have curated hairstyle / crest / mane / plume silhouette weights
        // Indices: 0 cropped, 1 long, 2 bun, 3 tail, 4 bald/smooth, 5 braids, 6 crest/mohawk, 7 topknot, 8 volume/wave
        private static readonly float[][] RaceHair =
        {
            new[] { 1.4f, 1.4f, 1.2f, 1.3f, 0.8f, 1.2f, 0.8f, 1.0f, 1.3f }, // Human: balanced full spectrum
            new[] { 0.8f, 2.8f, 1.2f, 1.4f, 0.05f, 2.4f, 0.2f, 1.0f, 1.6f }, // Elf: flowing long, braids, noble waves
            new[] { 1.0f, 1.2f, 0.8f, 1.0f, 1.5f, 2.8f, 0.8f, 1.6f, 1.2f }, // Dwarf: braided warrior locks & stout cuts
            new[] { 1.2f, 0.4f, 0.5f, 1.2f, 2.2f, 0.6f, 3.2f, 2.2f, 0.5f }, // Goblin: wild spiky crest, topknot, scruffy bald
            new[] { 0.8f, 0.6f, 0.5f, 1.8f, 1.4f, 1.5f, 3.2f, 3.0f, 0.4f }, // Orc: war-crest, topknot, battle braids, ponytail
            new[] { 0.6f, 1.0f, 0.4f, 1.2f, 0.4f, 0.4f, 3.5f, 1.2f, 2.2f }, // Avian: swept head-plume crest & volume
            new[] { 0.8f, 2.2f, 0.8f, 1.6f, 0.6f, 1.4f, 2.8f, 0.6f, 1.8f }, // Merfolk: dorsal fin-crest, flowing kelp-locks, waves
            new[] { 0.4f, 0.4f, 0.2f, 0.6f, 1.4f, 0.2f, 3.8f, 0.8f, 0.6f }, // Lizardfolk: serrated dorsal crest spines
            new[] { 0.6f, 1.0f, 0.4f, 1.2f, 1.0f, 0.6f, 3.2f, 1.0f, 1.2f }, // Dragonkin: draconic ridge-crest & sweeping mane
            new[] { 1.2f, 1.4f, 0.4f, 0.8f, 2.4f, 0.4f, 1.2f, 0.6f, 0.8f }, // Zombie: tattered lank locks or patchy bald
            new[] { 0.2f, 0.2f, 0.2f, 0.2f, 5.0f, 0.2f, 1.0f, 0.4f, 0.2f }, // Skeleton: bare skull or iron-crown crest
            new[] { 1.0f, 1.4f, 0.3f, 0.8f, 0.2f, 0.6f, 2.8f, 0.6f, 3.0f }, // Werewolf: wild bristling mane & wolf ruff
            new[] { 1.4f, 2.6f, 1.2f, 1.2f, 0.2f, 0.5f, 0.4f, 0.6f, 1.6f }, // Vampire: slick noble waves, long aristocrat hair
            new[] { 0.8f, 2.6f, 1.2f, 1.2f, 0.05f, 1.6f, 0.1f, 0.6f, 2.8f }, // Angel: radiant voluminous waves & braided locks
            new[] { 1.0f, 1.8f, 0.8f, 1.8f, 0.8f, 1.0f, 2.4f, 1.2f, 1.4f }, // Demon: wild flame-crest, long dark locks, fierce tail
            new[] { 1.0f, 0.8f, 0.6f, 1.2f, 0.4f, 0.8f, 2.8f, 2.2f, 2.4f }, // Simian: Monkey-King crest, wild tuft volume, topknot
            new[] { 0.8f, 1.8f, 1.2f, 1.6f, 0.4f, 0.8f, 2.2f, 2.6f, 1.2f }, // Tengu: yamabushi topknot, sweeping crow-plume, long locks
            new[] { 0.8f, 0.8f, 0.4f, 0.8f, 0.6f, 1.6f, 2.6f, 1.2f, 2.8f }, // Oxhead: thick bull-mane, braided locks, broad tuft
            new[] { 0.6f, 2.2f, 0.4f, 1.6f, 0.2f, 2.4f, 3.2f, 0.8f, 1.6f }, // Horseface: sweeping crest-mane, braided war-mane, flowing locks
            new[] { 0.4f, 0.4f, 0.2f, 0.8f, 2.0f, 0.2f, 3.0f, 0.4f, 0.6f }, // Shrimpfolk: rostrum crest & sweeping antennae
            new[] { 0.4f, 0.2f, 0.2f, 0.2f, 3.0f, 0.2f, 2.2f, 0.4f, 0.8f }, // Crabfolk: carapace ridge & twin eye-stalks
            new[] { 1.0f, 2.4f, 1.2f, 1.4f, 0.6f, 1.2f, 1.4f, 0.8f, 2.2f }, // Starborn: floating astral waves & luminous crest
            new[] { 0.4f, 0.2f, 0.2f, 0.4f, 2.5f, 0.2f, 2.8f, 0.4f, 0.4f }, // Mantid: sleek triangular head & whip antennae
            new[] { 1.8f, 1.8f, 1.6f, 1.8f, 0.4f, 0.6f, 1.0f, 0.8f, 1.2f }, // Android: precision cyber-bob, sleek ponytail, asymmetric cut
            new[] { 0.4f, 0.2f, 0.2f, 0.2f, 2.8f, 0.2f, 3.2f, 0.6f, 0.4f }, // Automaton: forged helm-crest & vent fin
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
            // PA-25 rev 11: Explicit shoulder/chest/waist/hip half-widths & depths calibrated to chr_protagonist_yeh_chengxi.
            public float ChestX, ChestZ, WaistX, WaistZ, HipX, HipZ;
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
                // PA-25 rev 11: Directly calibrated to chr_protagonist_yeh_chengxi orthographic front T-pose measurements:
                //   - Head-to-body ratio: ~6.4 heads (HeadR = 0.078 H, Neck = 0.034 H, NeckR = 0.028 H)
                //   - Elongated agile legs: ~54.8% of total height (crotch/hip at 0.548 H, waist at 0.669 H, shoulder at 0.805 H)
                //   - Shoulder / Chest / Waist / Hip: Female (0.103 / 0.095 / 0.066 / 0.098 H); Male (0.118 / 0.108 / 0.084 / 0.094 H)
                //   - Limb radii (per H): Thigh 0.034->0.030, Knee 0.0245, Calf 0.0272, Ankle 0.0210; UpperArm 0.0235->0.0215, Elbow 0.0185, Forearm 0.0195, Wrist 0.0155
                // Race-specific Traits deltas (e.g. Dwarf/Orc/Oxhead bulk vs. Elf/Starborn grace) scale cleanly relative to Human baseline.
                r.HeadR = 0.078f * r.H * head;
                float neck = 0.034f * r.H;
                float below = r.H - 2f * r.HeadR - neck;
                float targetLegShare = math.clamp(t.LegShare + 0.055f, 0.48f, 0.64f);
                float leg = below * math.clamp(targetLegShare + 0.010f * Gauss(ref rng), targetLegShare - 0.035f, targetLegShare + 0.035f), torso = below - leg;
                bool female = spec.Sex == NpcSex.Female;
                // PA-25 rev 18: Individual BodyBuild archetype (0 Slim, 1 Athletic, 2 Broad, 3 Stout, 4 Tall/Lanky, 5 Curvy)
                // drawn deterministically from spec.Seed so every race displays rich, natural physique variety!
                int buildType = (int)((spec.Seed ^ 0x5B1D9A2FUL) % 6UL);
                float bHeight = buildType == 4 ? 1.055f : buildType == 3 ? 0.955f : buildType == 0 ? 0.985f : 1.0f;
                float bSh     = buildType == 2 ? 1.11f  : buildType == 3 ? 1.07f  : buildType == 0 ? 0.90f  : buildType == 4 ? 0.94f : buildType == 5 ? 0.95f : 1.03f;
                float bBulk   = buildType == 3 ? 1.16f  : buildType == 2 ? 1.10f  : buildType == 0 ? 0.86f  : buildType == 4 ? 0.90f : 1.0f;
                float bHip    = buildType == 5 ? 1.14f  : buildType == 3 ? 1.10f  : buildType == 0 ? 0.92f  : 1.0f;
                r.H *= bHeight;
                r.Bulk = t.Bulk * bBulk * math.clamp(1f + 0.1f * spec.BulkZ, 0.72f, 1.42f) * (look.Child ? 0.9f : 1f);
                float raceShoulderScale = t.Shoulder / 0.125f;
                float baseShoulderH = female ? 0.103f : 0.118f;
                float shoulder = baseShoulderH * raceShoulderScale * bSh * r.H * math.clamp(1f + 0.04f * spec.BulkZ, 0.85f, 1.18f);
                float hip = (female ? 0.074f : 0.072f) * bHip * r.H * math.sqrt(r.Bulk);
                // Proportions follow muscle and fat relative to the race and sex mean: the race's own build (a dwarf's
                // girth) stays in Traits, and only the person's departure from it reshapes the figure.
                float fatDev = look.Fat - t.Fat - (female ? 0.06f : 0f) - (look.Child ? 0.03f : 0f);
                float m = look.Muscle;
                float fShoulder = math.clamp(1f + 0.045f * m, 0.88f, 1.15f);
                float fArm = math.clamp(1f + 0.08f * m + 0.8f * fatDev, 0.78f, 1.32f);
                float fLeg = math.clamp(1f + 0.07f * m + 0.75f * fatDev, 0.80f, 1.30f);
                float fDepth = math.clamp(1f + 0.04f * m + 0.85f * fatDev, 0.85f, 1.28f);
                float fBelly = math.clamp(1f + (female ? 1.4f : 2.1f) * fatDev - 0.03f * m, 0.85f, 1.45f);
                float fPosture = math.clamp(-0.015f * m, -0.04f, 0.03f);
                hip *= math.clamp(1f + (female ? 0.9f : 0.45f) * fatDev, 0.92f, 1.20f);
                bool ageless = Ageless(spec.Race);
                float frail = ageless ? 0f : math.smoothstep(0.7f, 0.98f, spec.Age01);
                // Long illness takes the flesh off the limbs before it takes the colour from the skin.
                float wasting = 0.2f * (1f - math.smoothstep(0.25f, 0.7f, spec.Health01)) + 0.1f * frail;
                shoulder *= fShoulder * (1f - 0.06f * frail);

                // Calibrated shoulder / chest / waist / hip envelope matching chr_protagonist_yeh_chengxi
                float bulkRoot = math.sqrt(r.Bulk);
                r.Belly = fBelly * (1f - 0.5f * wasting);
                // PA-25 rev 15: Top-heavy upper-body bulk for brute/predatory archetypes (Orc, Oxhead, Werewolf, Crabfolk, Dragonkin, Automaton).
                float upperBulk = spec.Race is NpcRace.Orc or NpcRace.Oxhead or NpcRace.Werewolf or NpcRace.Crabfolk or NpcRace.Dragonkin or NpcRace.Automaton ? 1.16f
                    : spec.Race is NpcRace.Dwarf or NpcRace.Demon ? 1.08f : 1.0f;
                r.ChestX = shoulder * (female ? 0.92f : 0.94f) * upperBulk;
                r.ChestZ = (female ? 0.063f : 0.068f) * r.H * bulkRoot * upperBulk * (1f + math.max(0f, 0.10f * spec.BulkZ)) * fDepth;
                r.WaistX = shoulder * (female ? 0.64f : 0.74f) * math.lerp(1f, r.Belly, 0.65f);
                r.WaistZ = r.ChestZ * (female ? 0.74f : 0.82f) * math.lerp(1f, r.Belly, 0.75f);
                float baseHipX = (female ? 0.098f : 0.094f) * r.H * bulkRoot * math.clamp(1f + (female ? 0.8f : 0.4f) * fatDev, 0.90f, 1.22f);
                // PA-25 rev 12: Guarantee pelvis width always encloses both hip sockets across all 25 race builds (zero hip gap).
                r.HipX = math.max(baseHipX, hip + 0.022f * r.H * bulkRoot);
                r.HipZ = r.ChestZ * (female ? 0.96f : 0.88f);
                r.TrunkX = r.ChestX;
                r.TrunkZ = r.ChestZ;

                // Measured chr_protagonist_yeh_chengxi slender athletic limb thicknesses
                float sexArm = female ? 0.96f : 1.08f;
                float sexLeg = female ? 0.98f : 1.06f;
                r.ArmR = 0.0205f * r.H * bulkRoot * sexArm * fArm * (1f - wasting);
                r.LegR = 0.0295f * r.H * bulkRoot * sexLeg * fLeg * (1f - wasting);

                // Where the weight sits along a limb (tapered thighs -> defined knees -> slender calves -> fine ankles/wrists).
                float low = female ? 1.20f : 0.85f, high = female ? 1f : 1.15f;
                float thighK = math.clamp(1f + 0.55f * low * fatDev + 0.02f * m, 0.88f, 1.22f);
                float kneeK = math.clamp(1f - 0.35f * fatDev - 0.015f * m, 0.90f, 1.06f);
                float calfK = math.clamp(1f - 0.15f * fatDev + 0.05f * m, 0.88f, 1.14f);
                float ankleK = math.clamp(1f - 0.40f * fatDev - 0.015f * m, 0.88f, 1.06f);
                float upperK = math.clamp(1f + 0.50f * high * fatDev + 0.025f * m, 0.88f, 1.20f);
                float foreK = math.clamp(1f - 0.15f * fatDev + 0.05f * m, 0.88f, 1.14f);
                float wristK = math.clamp(1f - 0.40f * fatDev - 0.015f * m, 0.88f, 1.06f);
                r.ThighR = r.LegR * 1.15f * thighK;       // ~0.034 H
                r.ThighMidR = r.LegR * 1.02f * thighK;    // ~0.030 H
                r.KneeRad = r.LegR * 0.83f * kneeK;       // ~0.0245 H
                r.CalfR = r.LegR * 0.92f * calfK;         // ~0.0272 H
                r.AnkleRad = r.LegR * 0.71f * ankleK;     // ~0.0210 H
                r.UpperR = r.ArmR * 1.15f * upperK;       // ~0.0235 H
                r.UpperMidR = r.ArmR * 1.05f * upperK;    // ~0.0215 H
                r.ElbowRad = r.ArmR * 0.90f * kneeK;      // ~0.0185 H
                r.ForeR = r.ArmR * 0.95f * foreK;         // ~0.0195 H
                r.WristR = r.ArmR * 0.75f * wristK;       // ~0.0155 H
                r.NeckR = 0.028f * r.H * math.sqrt(t.Bulk) * (female ? 0.95f : 1.08f) * math.clamp(1f + 0.7f * fatDev + 0.03f * m, 0.88f, 1.22f) * (1f - 0.4f * wasting);


                float lean = math.clamp(t.Hunch + look.Stoop + fPosture, 0f, 0.6f);
                // Leaning shortens the figure; the legs keep their length so the feet stay on the ground.
                r.Fwd = new float3(0f, math.cos(lean), math.sin(lean));
                r.Hip = new float3(0f, leg, 0f);
                // High agile waist matching chr_protagonist_yeh_chengxi (~0.669 H)
                r.Waist = r.Hip + r.Fwd * (torso * 0.44f);
                r.Chest = r.Hip + r.Fwd * torso;
                r.Neck = r.Chest + new float3(0f, neck, 0f);
                r.Head = r.Neck + new float3(0f, r.HeadR * 0.95f, r.HeadR * (0.1f + 0.5f * math.sin(lean)));


                // PA-25 rev 16: Natural asymmetric contrapposto stride (one foot forward, one planted back, slight hip shift)
                // so characters never stand in stiff mirror-symmetric mannequin poses.
                bool predator = spec.Race is NpcRace.Werewolf or NpcRace.Dragonkin or NpcRace.Lizardfolk
                    or NpcRace.Merfolk or NpcRace.Mantid or NpcRace.Orc;
                float stride = (predator ? 0.068f : spec.Race == NpcRace.Zombie ? 0.058f : 0.036f) * r.H;
                float sway = stride + 0.018f * r.H * (rng.NextFloat() - 0.5f);
                float hipShiftX = (predator ? 0.012f : 0.008f) * r.H;
                r.HipL = r.Hip + new float3(-hip + hipShiftX, 0.004f * r.H, 0.006f * r.H);
                r.HipR = r.Hip + new float3(hip + hipShiftX, -0.004f * r.H, -0.006f * r.H);
                r.AnkleL = new float3(-hip * 1.18f, 0.045f * r.H, sway);
                r.AnkleR = new float3(hip * 1.18f, 0.045f * r.H, -sway * 0.85f);
                float bendL = 0.020f * r.H + 0.085f * r.H * math.sin(lean);
                float bendR = 0.012f * r.H + 0.065f * r.H * math.sin(lean);
                r.KneeL = (r.HipL + r.AnkleL) * 0.5f + new float3(-0.008f * r.H, 0f, bendL);
                r.KneeR = (r.HipR + r.AnkleR) * 0.5f + new float3(0.010f * r.H, 0f, bendR);


                r.Right = spec.Race == NpcRace.Zombie ? ArmPose.Reach
                    : spec.Role == NpcRole.Laborer ? ArmPose.Raise
                    : spec.Role == NpcRole.None || spec.Role == NpcRole.Merchant || spec.Role == NpcRole.Healer ||
                      spec.Role == NpcRole.Forager ? (rng.NextUInt(3) == 0 ? ArmPose.Hold : ArmPose.Hang)
                    : ArmPose.Hold;
                r.Left = spec.Race == NpcRace.Zombie ? ArmPose.Reach
                    : look.Cane ? ArmPose.Lean
                    : spec.Role == NpcRole.Guard ? ArmPose.Hold
                    : ArmPose.Hang;
                // Slightly longer agile arms matching chr_protagonist_yeh_chengxi T-pose wingspan.
                float upper = 0.18f * r.H * t.Arm, fore = 0.16f * r.H * t.Arm;
                // PA-25 rev 12: Anchor shoulder sockets flush to chest/clavicle edge so arms never detach on any race build.
                float shAttachX = math.min(shoulder, r.ChestX + r.UpperR * 0.45f);
                // PA-25 rev 16: Subtle natural torso twist (chest yaw) & zombie shoulder drop to break mirror stiffness.
                float yawZ = (predator ? 0.026f : 0.012f) * r.H;
                float zDrop = spec.Race == NpcRace.Zombie ? 0.024f * r.H : 0.005f * r.H;
                r.ShoulderL = r.Chest + new float3(-shAttachX, -0.024f * r.H + zDrop * 0.5f, yawZ);
                r.ShoulderR = r.Chest + new float3(shAttachX, -0.024f * r.H - zDrop, -yawZ);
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