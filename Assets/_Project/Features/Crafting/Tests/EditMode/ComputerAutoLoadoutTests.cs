using System;
using System.Collections.Generic;
using System.Reflection;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Crafting.Tests
{
    public sealed class ComputerAutoLoadoutTests
    {
        private readonly List<object> _created = new List<object>();

        [TearDown]
        public void TearDown()
        {
            foreach (object obj in _created) DestroyDef(obj);
            _created.Clear();
        }

        private static T CreateDef<T>() where T : class
        {
            for (Type cur = typeof(T); cur != null && cur != typeof(object); cur = cur.BaseType)
            {
                MethodInfo create = cur.GetMethod("CreateInstance", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Type) }, null);
                if (create != null) return (T)create.Invoke(null, new object[] { typeof(T) });
            }
            return Activator.CreateInstance<T>();
        }

        private static void DestroyDef(object instance)
        {
            if (instance == null) return;
            for (Type cur = instance.GetType(); cur != null && cur != typeof(object); cur = cur.BaseType)
            {
                MethodInfo destroy = cur.GetMethod("DestroyImmediate", BindingFlags.Public | BindingFlags.Static, null, new[] { cur }, null);
                if (destroy != null)
                {
                    destroy.Invoke(null, new[] { instance });
                    return;
                }
            }
            if (instance is IDisposable disposable) disposable.Dispose();
        }

        private CreatureDef MakeCreature(
            string id,
            CreatureStage stage,
            Element el,
            bool isMythic = false,
            RangeClass range = RangeClass.Melee,
            Polarity polarity = Polarity.Yang)
        {
            var move = CreateDef<MoveDef>();
            move.SetId("m_" + id);
            move.Set(el, MoveKind.Damage, 55, null, 0, 0, 2000, 100, range, MoveShape.Front, 2000,
                MoveMovement.None, BurstOrigin.Caster);
            move.SetSkill(1, polarity);
            var trait = CreateDef<TraitDef>();
            trait.SetId("t_" + id);
            trait.Set(new TriggerDef(TriggerType.Always, false, el, 0, 0),
                new List<EffectDef> { new EffectDef(EffectType.ResistMod, false, el, 10, 0, 1) });
            var def = CreateDef<CreatureDef>();
            def.SetId(id);
            var stats = new CreatureStats(100, 100, 100, 100, 100, 100);
            var resists = new[] { 100, 100, 100, 100, 100, 100, 100, 100, 100, 100 };
            def.Set("line_" + id, stage, CreatureSizeClass.M, AiStyle.Charge, null, null, 0,
                new List<EvolutionMaterial>(), resists, new List<ElementValue> { new ElementValue(el, 125) },
                stats, move, trait, "{}", false);
            def.SetMythic(isMythic);
            _created.Add(move);
            _created.Add(trait);
            _created.Add(def);
            return def;
        }

        private static CraftCatalog FullCatalogForTest()
        {
            const string itemsJson = "[" +
                "{\"id\":\"sword_1h\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"one_handed\",\"target\":\"both\",\"player\":{\"max_hp_percent\":0,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]," +
                "\"weapon\":{\"element\":\"metal\",\"element_mastery\":15,\"power_permille\":1000,\"speed_permille\":1000,\"range\":\"melee\",\"weapon_type\":\"sword_1h\"}}}," +
                "{\"id\":\"wand_1h\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"one_handed\",\"target\":\"both\",\"player\":{\"max_hp_percent\":0,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]," +
                "\"weapon\":{\"element\":\"fire\",\"element_mastery\":15,\"power_permille\":1130,\"speed_permille\":900,\"range\":\"ranged\",\"weapon_type\":\"wand_gun\"}}}," +
                "{\"id\":\"greatsword_2h\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"two_handed\",\"target\":\"both\",\"player\":{\"max_hp_percent\":0,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]," +
                "\"weapon\":{\"element\":\"metal\",\"element_mastery\":30,\"power_permille\":1200,\"speed_permille\":850,\"range\":\"melee\",\"weapon_type\":\"greatsword\"}}}," +
                "{\"id\":\"shield_spiked\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"shield\",\"target\":\"both\",\"shield_type\":\"spiked\",\"player\":{\"max_hp_percent\":5,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]}}," +
                "{\"id\":\"helm_1\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"head\",\"target\":\"both\",\"player\":{\"max_hp_percent\":2,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]}}," +
                "{\"id\":\"chest_1\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"upper\",\"target\":\"both\",\"player\":{\"max_hp_percent\":4,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]}}," +
                "{\"id\":\"gloves_1\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"hands\",\"target\":\"both\",\"player\":{\"max_hp_percent\":2,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]}}," +
                "{\"id\":\"legs_1\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"lower\",\"target\":\"both\",\"player\":{\"max_hp_percent\":2,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]}}," +
                "{\"id\":\"ring_1\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"accessory\",\"target\":\"both\",\"player\":{\"max_hp_percent\":0,\"move_speed_percent\":0,\"roll_cooldown_percent\":-5},\"creature_effects\":[{\"type\":\"cd_mod_percent\",\"params\":{\"delta\":-4,\"element\":\"any\"}}]}}" +
                "]";
            return new CraftCatalog(itemsJson, "[]");
        }

        private static int StrengthScore(in ComputerAutoLoadoutProfile p)
        {
            int enchants = p.WeaponEnchantSlots + p.ArmorEnchantSlots + p.AccessoryEnchantSlots;
            return p.PartnerCount * 10
                + p.EquipmentTier * 20
                + p.ArmorAccessorySlotBudget * 2
                + p.EnchantTier * 15
                + enchants * 3
                + p.MainAffixTier * 8
                + p.PartnerAffixTier * 6;
        }

        [Test]
        public void Profiles_scale_strictly_across_ai_tiers_and_planet_sizes()
        {
            PlanetSize[] sizes = { PlanetSize.Asteroid, PlanetSize.Moon, PlanetSize.Planet, PlanetSize.Supergiant };
            foreach (PlanetSize size in sizes)
            {
                ComputerAutoLoadoutProfile wild = ComputerAutoLoadoutRules.ProfileFor(ComputerAiTier.Wild, size);
                ComputerAutoLoadoutProfile gen = ComputerAutoLoadoutRules.ProfileFor(ComputerAiTier.GeneralPlayer, size);
                ComputerAutoLoadoutProfile story = ComputerAutoLoadoutRules.ProfileFor(ComputerAiTier.StoryPlayer, size);
                ComputerAutoLoadoutProfile boss = ComputerAutoLoadoutRules.ProfileFor(ComputerAiTier.BossMythic, size);

                Assert.That(wild.PartnerCount, Is.Zero);
                Assert.That(wild.EquipmentTier, Is.Zero);
                Assert.That(wild.EnchantTier, Is.Zero);
                Assert.That(wild.MainAffixTier, Is.Zero);
                Assert.That(wild.PartnerAffixTier, Is.Zero);

                if (size == PlanetSize.Asteroid)
                {
                    Assert.That(StrengthScore(wild), Is.LessThanOrEqualTo(StrengthScore(gen)));
                }
                else
                {
                    Assert.That(StrengthScore(wild), Is.LessThan(StrengthScore(gen)));
                }

                Assert.That(StrengthScore(gen), Is.LessThan(StrengthScore(story)));
                Assert.That(StrengthScore(story), Is.LessThan(StrengthScore(boss)));
            }

            ComputerAiTier[] tiers =
            {
                ComputerAiTier.Wild,
                ComputerAiTier.GeneralPlayer,
                ComputerAiTier.StoryPlayer,
                ComputerAiTier.BossMythic,
            };
            foreach (ComputerAiTier tier in tiers)
            {
                for (int i = 1; i < sizes.Length; i++)
                {
                    ComputerAutoLoadoutProfile prev = ComputerAutoLoadoutRules.ProfileFor(tier, sizes[i - 1]);
                    ComputerAutoLoadoutProfile next = ComputerAutoLoadoutRules.ProfileFor(tier, sizes[i]);
                    Assert.That(StrengthScore(next), Is.GreaterThanOrEqualTo(StrengthScore(prev)));
                }
            }

            ComputerAutoLoadoutProfile mythic = ComputerAutoLoadoutRules.ProfileFor(ComputerAiTier.BossMythic, PlanetSize.Asteroid, isMythic: true);
            ComputerAutoLoadoutProfile peak = ComputerAutoLoadoutRules.ProfileFor(ComputerAiTier.BossMythic, PlanetSize.Supergiant);
            Assert.That(StrengthScore(mythic), Is.EqualTo(StrengthScore(peak)));
        }

        [Test]
        public void Build_is_deterministic_draws_partners_from_planet_pool_and_varies_grips()
        {
            CreatureDef main = MakeCreature("boss_adult", CreatureStage.Adult, Element.Fire);
            var pool = new[]
            {
                main,
                MakeCreature("sub_related", CreatureStage.Juvenile, Element.Water),
                MakeCreature("sub_fire_1", CreatureStage.Adolescent, Element.Fire),
                MakeCreature("sub_fire_2", CreatureStage.Adult, Element.Fire),
                MakeCreature("sub_earth", CreatureStage.Juvenile, Element.Earth),
                MakeCreature("sub_wind", CreatureStage.Adolescent, Element.Wind),
                MakeCreature("sub_too_high", CreatureStage.Overload, Element.Fire),
            };
            CraftCatalog catalog = FullCatalogForTest();
            Func<string, string, bool> areRelated = (a, b) => a == "boss_adult" && b == "sub_related";
            var poolIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (CreatureDef c in pool) poolIds.Add(c.Id);

            ComputerAutoLoadout a = ComputerAutoLoadoutRules.Build(
                4242UL, main, ComputerAiTier.BossMythic, PlanetSize.Supergiant, pool, catalog, areRelated);
            ComputerAutoLoadout b = ComputerAutoLoadoutRules.Build(
                4242UL, main, ComputerAiTier.BossMythic, PlanetSize.Supergiant, pool, catalog, areRelated);

            Assert.That(a.Partners.Count, Is.EqualTo(4));
            Assert.That(a.MainAffix, Is.Not.Null);
            Assert.That(a.MainAffix.Tier, Is.EqualTo(3));
            Assert.That(a.EquipmentEnchantCount, Is.EqualTo(20));
            Assert.That(a.EquipmentEffects.Count, Is.LessThanOrEqualTo(EffectBook.MaxEquipmentEffects));
            Assert.That(a.UnlocksOverload, Is.True);
            Assert.That(a.MasteryFloorElements.Count, Is.GreaterThanOrEqualTo(1));

            for (int i = 0; i < a.Partners.Count; i++)
            {
                Assert.That(a.Partners[i].Species.Id, Is.EqualTo(b.Partners[i].Species.Id));
                Assert.That(a.Partners[i].Role, Is.EqualTo(b.Partners[i].Role));
                Assert.That(a.Partners[i].Affix, Is.EqualTo(b.Partners[i].Affix));
                Assert.That(poolIds.Contains(a.Partners[i].Species.Id), Is.True);
                Assert.That(a.Partners[i].Species.Id, Is.Not.EqualTo(main.Id));
                Assert.That(a.Partners[i].Species.Stage, Is.LessThanOrEqualTo(main.Stage));
            }
            Assert.That(a.Partners[0].Species.Id, Is.EqualTo("sub_related"));

            var seenGrips = new HashSet<GripMode>();
            for (ulong s = 1; s <= 40; s++)
            {
                ComputerAutoLoadout roll = ComputerAutoLoadoutRules.Build(
                    s * 7919UL, main, ComputerAiTier.StoryPlayer, PlanetSize.Planet, pool, catalog);
                if (roll.Grip.HasValue) seenGrips.Add(roll.Grip.Value);
            }
            Assert.That(seenGrips.Count, Is.EqualTo(3), "expected all 3 grips across varied seeds");
        }

        [Test]
        public void Build_wild_produces_empty_loadout_and_mythic_forces_peak_tier()
        {
            CreatureDef main = MakeCreature("myth_adult", CreatureStage.Adult, Element.Light, isMythic: true);
            var pool = new[]
            {
                main,
                MakeCreature("p1", CreatureStage.Juvenile, Element.Light),
                MakeCreature("p2", CreatureStage.Adolescent, Element.Light),
                MakeCreature("p3", CreatureStage.Adult, Element.Fire),
                MakeCreature("p4", CreatureStage.Juvenile, Element.Metal),
            };
            CraftCatalog catalog = FullCatalogForTest();

            ComputerAutoLoadout wild = ComputerAutoLoadoutRules.Build(
                100UL, main, ComputerAiTier.Wild, PlanetSize.Supergiant, pool, catalog);
            Assert.That(wild.Partners, Is.Empty);
            Assert.That(wild.EquippedSlots, Is.Empty);
            Assert.That(wild.EquipmentEffects, Is.Empty);
            Assert.That(wild.MainAffix, Is.Null);
            Assert.That(wild.Weapons.HandCount, Is.Zero);

            ComputerAutoLoadout mythic = ComputerAutoLoadoutRules.Build(
                100UL, main, ComputerAiTier.BossMythic, PlanetSize.Asteroid, pool, catalog);
            Assert.That(mythic.Partners.Count, Is.EqualTo(4));
            Assert.That(mythic.Profile.EquipmentTier, Is.EqualTo(3));
            Assert.That(mythic.Profile.EnchantTier, Is.EqualTo(3));
            Assert.That(mythic.MainAffix.Tier, Is.EqualTo(3));
        }

        [Test]
        public void BuildTeam_selects_mains_and_partners_from_planet_pool()
        {
            var pool = new[]
            {
                MakeCreature("m_fire", CreatureStage.Adolescent, Element.Fire),
                MakeCreature("m_ice", CreatureStage.Adolescent, Element.Ice),
                MakeCreature("m_metal", CreatureStage.Juvenile, Element.Metal),
                MakeCreature("m_wood", CreatureStage.Juvenile, Element.Wood),
                MakeCreature("m_water", CreatureStage.Adult, Element.Water),
                MakeCreature("m_shadow", CreatureStage.Juvenile, Element.Shadow),
            };
            CraftCatalog catalog = FullCatalogForTest();

            ComputerTeamAutoLoadout team = ComputerAutoLoadoutRules.BuildTeam(
                777UL,
                ComputerAiTier.GeneralPlayer,
                PlanetSize.Planet,
                teamSize: 3,
                pool,
                catalog,
                preferredElements: new[] { Element.Fire, Element.Ice },
                maxStage: CreatureStage.Adolescent);

            Assert.That(team.Members.Count, Is.EqualTo(3));
            var poolSet = new HashSet<string>(StringComparer.Ordinal);
            foreach (CreatureDef c in pool) poolSet.Add(c.Id);

            foreach (ComputerAutoLoadout member in team.Members)
            {
                Assert.That(poolSet.Contains(member.Main.Id), Is.True);
                Assert.That(member.Main.Stage, Is.LessThanOrEqualTo(CreatureStage.Adolescent));
                Assert.That(member.Partners.Count, Is.EqualTo(2));
                foreach (ComputerPartnerSlot p in member.Partners)
                {
                    Assert.That(poolSet.Contains(p.Species.Id), Is.True);
                    Assert.That(p.Species.Stage, Is.LessThanOrEqualTo(member.Main.Stage));
                }
            }
        }

        [Test]
        public void EnemyLoadoutRules_tiered_overload_mirrors_computer_auto_loadout()
        {
            CreatureDef main = MakeCreature("trial_master", CreatureStage.Adult, Element.Thunder);
            var pool = new[]
            {
                main,
                MakeCreature("s1", CreatureStage.Juvenile, Element.Thunder),
                MakeCreature("s2", CreatureStage.Adolescent, Element.Thunder),
                MakeCreature("s3", CreatureStage.Adult, Element.Wind),
            };
            CraftCatalog catalog = FullCatalogForTest();

            EnemyDeploymentLoadout story = EnemyLoadoutRules.Build(
                555UL, main, ComputerAiTier.StoryPlayer, PlanetSize.Planet, pool, catalog);
            Assert.That(story.AiTier, Is.EqualTo(ComputerAiTier.StoryPlayer));
            Assert.That(story.EquipmentTier, Is.EqualTo(2));
            Assert.That(story.Enchanted, Is.True);
            Assert.That(story.MainAffix, Is.Not.Null);
            Assert.That(story.MainAffix.Tier, Is.EqualTo(2));
            Assert.That(story.Partners.Count, Is.EqualTo(3));
        }

        [Test]
        public void Preconditions_throw_contract_exception()
        {
            CreatureDef main = MakeCreature("m", CreatureStage.Adult, Element.Metal);
            Assert.Throws<ContractException>(() => ComputerAutoLoadoutRules.ProfileFor((ComputerAiTier)99, PlanetSize.Moon));
            Assert.Throws<ContractException>(() => ComputerAutoLoadoutRules.ProfileFor(ComputerAiTier.Wild, (PlanetSize)99));
            Assert.Throws<ContractException>(() => ComputerAutoLoadoutRules.Build(1UL, null, ComputerAiTier.GeneralPlayer, PlanetSize.Moon, new[] { main }));
            Assert.Throws<ContractException>(() => ComputerAutoLoadoutRules.Build(1UL, main, ComputerAiTier.GeneralPlayer, PlanetSize.Moon, null));
            Assert.Throws<ContractException>(() => ComputerAutoLoadoutRules.Build(1UL, main, (ComputerAiTier)99, PlanetSize.Moon, new[] { main }));
            Assert.Throws<ContractException>(() => ComputerAutoLoadoutRules.Build(1UL, main, ComputerAiTier.GeneralPlayer, (PlanetSize)99, new[] { main }));
            Assert.Throws<ContractException>(() => ComputerAutoLoadoutRules.BuildTeam(1UL, ComputerAiTier.GeneralPlayer, PlanetSize.Moon, 0, new[] { main }));
            Assert.Throws<ContractException>(() => ComputerAutoLoadoutRules.BuildTeam(1UL, ComputerAiTier.GeneralPlayer, PlanetSize.Moon, 7, new[] { main }));
            Assert.Throws<ContractException>(() => ComputerAutoLoadoutRules.BuildTeam(1UL, ComputerAiTier.GeneralPlayer, PlanetSize.Moon, 1, Array.Empty<CreatureDef>()));
        }

        [Test]
        public void Build_excludes_sub_partners_whose_mastery_reaches_twice_main_resist()
        {
            CreatureDef main = MakeCreature("main_adult", CreatureStage.Adult, Element.Metal);
            var weakFireResists = new[] { 100, 100, 100, 62, 100, 100, 100, 100, 100, 100 }; // fire 2x = 124
            main.Set("line_main", CreatureStage.Adult, CreatureSizeClass.M, AiStyle.Charge, null, null, 0,
                new List<EvolutionMaterial>(), weakFireResists, new List<ElementValue> { new ElementValue(Element.Metal, 125) },
                new CreatureStats(100, 100, 100, 100, 100, 100), main.SignatureMove, main.Trait, "{}", false);

            CreatureDef badSub = MakeCreature("bad_fire", CreatureStage.Juvenile, Element.Fire); // 125 >= 124
            CreatureDef okSub = MakeCreature("ok_fire", CreatureStage.Juvenile, Element.Fire);
            okSub.Set("line_ok", CreatureStage.Juvenile, CreatureSizeClass.M, AiStyle.Charge, null, null, 0,
                new List<EvolutionMaterial>(), new[] { 100, 100, 100, 100, 100, 100, 100, 100, 100, 100 },
                new List<ElementValue> { new ElementValue(Element.Fire, 123) },
                new CreatureStats(100, 100, 100, 100, 100, 100), okSub.SignatureMove, okSub.Trait, "{}", false);

            var pool = new[] { main, badSub, okSub };
            ComputerAutoLoadout res = ComputerAutoLoadoutRules.Build(
                77UL, main, ComputerAiTier.BossMythic, PlanetSize.Supergiant, pool, areRelated: (_, __) => true);

            Assert.That(res.Partners.Count, Is.EqualTo(1));
            Assert.That(res.Partners[0].Species.Id, Is.EqualTo("ok_fire"));
        }
    }
}
