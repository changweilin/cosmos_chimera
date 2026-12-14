using System;
using System.Collections.Generic;
using System.Reflection;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Crafting.Tests
{
    public sealed class EnemyLoadoutRulesTests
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

        private CreatureDef MakeCreature(string id, CreatureStage stage, Element el)
        {
            var move = CreateDef<MoveDef>();
            move.SetId("m_" + id);
            move.Set(el, MoveKind.Damage, 50, null, 0, 0, 2000, 100, RangeClass.Melee, MoveShape.Front, 2000,
                MoveMovement.None, BurstOrigin.Caster);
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
            _created.Add(move);
            _created.Add(trait);
            _created.Add(def);
            return def;
        }

        [Test]
        public void Planet_tiers_map_to_partner_counts_equipment_stars_and_enchants()
        {
            Assert.That(EnemyLoadoutRules.PartnerCountFor(PlanetSize.Asteroid), Is.EqualTo(1));
            Assert.That(EnemyLoadoutRules.PartnerCountFor(PlanetSize.Moon), Is.EqualTo(2));
            Assert.That(EnemyLoadoutRules.PartnerCountFor(PlanetSize.Planet), Is.EqualTo(3));
            Assert.That(EnemyLoadoutRules.PartnerCountFor(PlanetSize.Supergiant), Is.EqualTo(4));

            Assert.That(EnemyLoadoutRules.EquipmentTierFor(PlanetSize.Asteroid), Is.EqualTo(0));
            Assert.That(EnemyLoadoutRules.EquipmentTierFor(PlanetSize.Moon), Is.EqualTo(1));
            Assert.That(EnemyLoadoutRules.EquipmentTierFor(PlanetSize.Planet), Is.EqualTo(2));
            Assert.That(EnemyLoadoutRules.EquipmentTierFor(PlanetSize.Supergiant), Is.EqualTo(3));

            Assert.That(EnemyLoadoutRules.HasEquipmentEnchant(PlanetSize.Asteroid), Is.False);
            Assert.That(EnemyLoadoutRules.HasEquipmentEnchant(PlanetSize.Moon), Is.False);
            Assert.That(EnemyLoadoutRules.HasEquipmentEnchant(PlanetSize.Planet), Is.False);
            Assert.That(EnemyLoadoutRules.HasEquipmentEnchant(PlanetSize.Supergiant), Is.True);
        }

        [Test]
        public void Build_is_deterministic_and_scales_partners_equipment_and_enchants_by_planet_size()
        {
            CreatureDef main = MakeCreature("main_adult", CreatureStage.Adult, Element.Fire);
            var pool = new[]
            {
                main,
                MakeCreature("sub_1", CreatureStage.Juvenile, Element.Fire),
                MakeCreature("sub_2", CreatureStage.Adolescent, Element.Fire),
                MakeCreature("sub_3", CreatureStage.Adult, Element.Metal),
                MakeCreature("sub_4", CreatureStage.Juvenile, Element.Wood),
                MakeCreature("sub_5", CreatureStage.Adolescent, Element.Water),
            };
            CraftCatalog catalog = CraftJournalCatalogForTest();

            EnemyDeploymentLoadout ast = EnemyLoadoutRules.Build(12345UL, main, PlanetSize.Asteroid, pool, catalog);
            EnemyDeploymentLoadout ast2 = EnemyLoadoutRules.Build(12345UL, main, PlanetSize.Asteroid, pool, catalog);
            Assert.That(ast.PartnerMoves.Count + ast.PartnerTraits.Count, Is.EqualTo(1));
            Assert.That(ast.PartnerMoves[0].Id, Is.EqualTo(ast2.PartnerMoves[0].Id));
            Assert.That(ast.EquipmentTier, Is.EqualTo(0));
            Assert.That(ast.Weapons.HandCount, Is.EqualTo(0));
            Assert.That(ast.EquipmentEffects.Count, Is.EqualTo(0));
            Assert.That(ast.EquippedItemIds.Count, Is.EqualTo(0));

            EnemyDeploymentLoadout moon = EnemyLoadoutRules.Build(12345UL, main, PlanetSize.Moon, pool, catalog);
            Assert.That(moon.PartnerMoves.Count + moon.PartnerTraits.Count, Is.EqualTo(2));
            Assert.That(moon.EquipmentTier, Is.EqualTo(1));
            Assert.That(moon.Enchanted, Is.False);
            Assert.That(moon.Weapons.HandCount, Is.EqualTo(1));
            Assert.That(moon.EquippedItemIds.Count, Is.GreaterThan(0));

            EnemyDeploymentLoadout planet = EnemyLoadoutRules.Build(12345UL, main, PlanetSize.Planet, pool, catalog);
            Assert.That(planet.PartnerMoves.Count + planet.PartnerTraits.Count, Is.EqualTo(3));
            Assert.That(planet.EquipmentTier, Is.EqualTo(2));
            Assert.That(planet.Enchanted, Is.False);

            EnemyDeploymentLoadout super = EnemyLoadoutRules.Build(12345UL, main, PlanetSize.Supergiant, pool, catalog);
            int totalPartners = super.PartnerMoves.Count + super.PartnerTraits.Count + (super.UnlocksOverload ? 1 : 0);
            Assert.That(totalPartners, Is.EqualTo(4));
            Assert.That(super.EquipmentTier, Is.EqualTo(3));
            Assert.That(super.Enchanted, Is.True);
            Assert.That(super.EquipmentEffects.Count, Is.GreaterThan(planet.EquipmentEffects.Count));
        }

        [Test]
        public void TryRollEquipmentDrop_is_100_percent_for_story_boss_and_20_percent_otherwise()
        {
            var items = new[] { "craft_iron_blade", "craft_iron_guard", "craft_gem_pendant" };
            var rng = new Pcg32(99UL, 1UL);

            Assert.That(EnemyLoadoutRules.TryRollEquipmentDrop(System.Array.Empty<string>(), true, ref rng, out _), Is.False);
            for (int i = 0; i < 20; i++)
            {
                Assert.That(EnemyLoadoutRules.TryRollEquipmentDrop(items, isStoryBoss: true, ref rng, out string id), Is.True);
                Assert.That(items, Contains.Item(id));
            }

            int drops = 0;
            const int trials = 1000;
            for (int i = 0; i < trials; i++)
            {
                if (EnemyLoadoutRules.TryRollEquipmentDrop(items, isStoryBoss: false, ref rng, out string id))
                {
                    drops++;
                    Assert.That(items, Contains.Item(id));
                }
            }
            Assert.That(drops, Is.InRange(150, 250));
        }

        [Test]
        public void Preconditions_throw_contract_exception()
        {
            CreatureDef main = MakeCreature("m", CreatureStage.Adult, Element.Fire);
            Assert.Throws<ContractException>(() => EnemyLoadoutRules.PartnerCountFor((PlanetSize)99));
            Assert.Throws<ContractException>(() => EnemyLoadoutRules.EquipmentTierFor((PlanetSize)99));
            Assert.Throws<ContractException>(() => EnemyLoadoutRules.HasEquipmentEnchant((PlanetSize)99));
            Assert.Throws<ContractException>(() => EnemyLoadoutRules.Build(1UL, null, PlanetSize.Moon, new[] { main }));
            Assert.Throws<ContractException>(() => EnemyLoadoutRules.Build(1UL, main, PlanetSize.Moon, null));
            Assert.Throws<ContractException>(() => EnemyLoadoutRules.Build(1UL, main, (PlanetSize)99, new[] { main }));
        }

        [Test]
        public void Build_excludes_sub_partners_whose_mastery_reaches_twice_main_resist()
        {
            CreatureDef main = MakeCreature("main_adult", CreatureStage.Adult, Element.Metal);
            var weakFireResists = new[] { 100, 100, 100, 50, 100, 100, 100, 100, 100, 100 };
            main.Set("line_main", CreatureStage.Adult, CreatureSizeClass.M, AiStyle.Charge, null, null, 0,
                new List<EvolutionMaterial>(), weakFireResists, new List<ElementValue> { new ElementValue(Element.Metal, 125) },
                new CreatureStats(100, 100, 100, 100, 100, 100), main.SignatureMove, main.Trait, "{}", false);

            CreatureDef badSub = MakeCreature("bad_fire", CreatureStage.Juvenile, Element.Fire); // 125 >= 50 * 2
            CreatureDef eqSub = MakeCreature("eq_fire", CreatureStage.Juvenile, Element.Fire);
            eqSub.Set("line_eq", CreatureStage.Juvenile, CreatureSizeClass.M, AiStyle.Charge, null, null, 0,
                new List<EvolutionMaterial>(), new[] { 100, 100, 100, 100, 100, 100, 100, 100, 100, 100 },
                new List<ElementValue> { new ElementValue(Element.Fire, 100) },
                new CreatureStats(100, 100, 100, 100, 100, 100), eqSub.SignatureMove, eqSub.Trait, "{}", false);
            CreatureDef okSub = MakeCreature("ok_water", CreatureStage.Juvenile, Element.Water); // water 125 < 100 * 2

            var pool = new[] { main, badSub, eqSub, okSub };
            EnemyDeploymentLoadout loadout = EnemyLoadoutRules.Build(
                42UL, main, PlanetSize.Supergiant, pool, areRelated: (_, __) => true);

            Assert.That(loadout.PartnerMoves.Count + loadout.PartnerTraits.Count, Is.EqualTo(1));
            Assert.That(loadout.PartnerMoves[0].Id, Is.EqualTo(okSub.SignatureMove.Id));
        }

        private static CraftCatalog CraftJournalCatalogForTest()
        {
            const string itemsJson = "[" +
                "{\"id\":\"craft_iron_blade\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"one_handed\",\"target\":\"creature\",\"player\":{\"max_hp_percent\":0,\"move_speed_percent\":0,\"roll_cooldown_percent\":0},\"creature_effects\":[]," +
                "\"weapon\":{\"element\":\"metal\",\"element_mastery\":15,\"power_permille\":1000,\"speed_permille\":1000,\"weapon_type\":\"sword_1h\"}}}," +
                "{\"id\":\"craft_gem_pendant\",\"category\":\"equipment\",\"sources\":[],\"utility\":\"none\",\"quantity\":1,\"season\":\"all\"," +
                "\"equipment\":{\"kind\":\"accessory\",\"target\":\"both\",\"player\":{\"max_hp_percent\":0,\"move_speed_percent\":0,\"roll_cooldown_percent\":-10},\"creature_effects\":[{\"type\":\"cd_mod_percent\",\"params\":{\"delta\":-5,\"element\":\"any\"}}]}}" +
                "]";
            return new CraftCatalog(itemsJson, "[]");
        }
    }
}
