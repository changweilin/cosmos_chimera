using System;
using System.Collections.Generic;
using System.Reflection;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Crafting.Tests
{
    public sealed class CreatureAffixRulesTests
    {
        private readonly List<object> _created = new List<object>();

        [TearDown]
        public void TearDown()
        {
            foreach (object o in _created) DestroyDef(o);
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

        private CreatureDef MakeSpecies(
            string id,
            string lineId,
            CreatureStage stage,
            CreatureStats stats,
            int masteryPrimary,
            int masterySecondary,
            int[] resists,
            bool mythic = false,
            CreatureAffixCategory explicitCategory = CreatureAffixCategory.Auto,
            CreatureDef evolvesTo = null,
            CreatureDef overloadOf = null)
        {
            var m = CreateDef<MoveDef>();
            var t = CreateDef<TraitDef>();
            var c = CreateDef<CreatureDef>();
            _created.Add(m);
            _created.Add(t);
            _created.Add(c);
            m.SetId("m_" + id);
            t.SetId("t_" + id);
            c.SetId(id);
            c.Set(lineId, stage, CreatureSizeClass.M, AiStyle.Charge, null, evolvesTo, evolvesTo != null ? 25 : 0,
                new List<EvolutionMaterial>(), resists,
                new List<ElementValue> { new ElementValue(Element.Fire, masteryPrimary), new ElementValue(Element.Wind, masterySecondary) },
                stats, m, t, "{}", false);
            c.SetOverloadLinks(overloadOf, null);
            c.SetMythic(mythic);
            c.SetAffixCategory(explicitCategory);
            return c;
        }

        private static int[] UniformResists(int each = 100)
        {
            var r = new int[10];
            for (int i = 0; i < 10; i++) r[i] = each;
            return r;
        }

        [Test]
        public void ResolveAffixCategory_derives_consistent_line_category_and_respects_explicit_override()
        {
            // Weapon line: atk (380) >> def (180), base element shares (6000)
            CreatureDef adultWeapon = MakeSpecies("w_adult", "line_w", CreatureStage.Adult,
                new CreatureStats(60, 120, 130, 130, 60, 60), 150, 150, UniformResists(100));
            CreatureDef juvWeapon = MakeSpecies("w_juv", "line_w", CreatureStage.Juvenile,
                new CreatureStats(180, 40, 40, 40, 100, 100), 150, 150, UniformResists(100),
                evolvesTo: adultWeapon);
            CreatureDef ovWeapon = MakeSpecies("w_ov", "line_w", CreatureStage.Overload,
                new CreatureStats(300, 50, 50, 50, 200, 200), 150, 150, UniformResists(100),
                overloadOf: adultWeapon);

            Assert.That(adultWeapon.ResolveAffixCategory(), Is.EqualTo(CreatureAffixCategory.Weapon));
            Assert.That(juvWeapon.ResolveAffixCategory(), Is.EqualTo(CreatureAffixCategory.Weapon));
            Assert.That(ovWeapon.ResolveAffixCategory(), Is.EqualTo(CreatureAffixCategory.Weapon));

            // Armor line: def (380) >> atk (180), base element shares
            CreatureDef adultArmor = MakeSpecies("a_adult", "line_a", CreatureStage.Adult,
                new CreatureStats(150, 60, 60, 60, 115, 115), 150, 150, UniformResists(100));
            Assert.That(adultArmor.ResolveAffixCategory(), Is.EqualTo(CreatureAffixCategory.Armor));

            // Accessory line via elevated element/resist shares (6300 > 6000)
            CreatureDef adultAccShares = MakeSpecies("acc_s", "line_acc_s", CreatureStage.Adult,
                new CreatureStats(60, 120, 130, 130, 60, 60), 180, 150, UniformResists(100));
            Assert.That(adultAccShares.ResolveAffixCategory(), Is.EqualTo(CreatureAffixCategory.Accessory));

            // Accessory line via balanced atk/def within 10%
            CreatureDef adultAccBalanced = MakeSpecies("acc_b", "line_acc_b", CreatureStage.Adult,
                new CreatureStats(100, 100, 100, 100, 100, 100), 150, 150, UniformResists(100));
            Assert.That(adultAccBalanced.ResolveAffixCategory(), Is.EqualTo(CreatureAffixCategory.Accessory));

            // Mythic uses 6600 element baseline (330 mastery * 10 + 1100 resist * 3 = 6600), so atk-heavy mythic stays Weapon
            CreatureDef mythicWeapon = MakeSpecies("myth_w", "line_myth_w", CreatureStage.Adult,
                new CreatureStats(80, 120, 120, 120, 80, 80), 205, 125, UniformResists(110), mythic: true);
            Assert.That(mythicWeapon.ResolveAffixCategory(), Is.EqualTo(CreatureAffixCategory.Weapon));

            // Explicit override wins regardless of stats
            CreatureDef forcedArmor = MakeSpecies("forced", "line_forced", CreatureStage.Adult,
                new CreatureStats(60, 120, 130, 130, 60, 60), 150, 150, UniformResists(100),
                explicitCategory: CreatureAffixCategory.Armor);
            Assert.That(forcedArmor.ResolveAffixCategory(), Is.EqualTo(CreatureAffixCategory.Armor));
        }

        [Test]
        public void RollForSpecies_rolls_one_slot_at_requested_tier_and_forces_tier3_for_mythic()
        {
            CreatureDef weaponSp = MakeSpecies("sp_w", "l_w", CreatureStage.Adult,
                new CreatureStats(60, 120, 130, 130, 60, 60), 150, 150, UniformResists(100),
                explicitCategory: CreatureAffixCategory.Weapon);
            CreatureDef armorSp = MakeSpecies("sp_a", "l_a", CreatureStage.Adult,
                new CreatureStats(150, 60, 60, 60, 115, 115), 150, 150, UniformResists(100),
                explicitCategory: CreatureAffixCategory.Armor);
            CreatureDef accSp = MakeSpecies("sp_acc", "l_acc", CreatureStage.Adult,
                new CreatureStats(100, 100, 100, 100, 100, 100), 150, 150, UniformResists(100),
                explicitCategory: CreatureAffixCategory.Accessory);
            CreatureDef mythicSp = MakeSpecies("sp_myth", "l_myth", CreatureStage.Juvenile,
                new CreatureStats(150, 60, 60, 60, 115, 115), 205, 125, UniformResists(110),
                mythic: true, explicitCategory: CreatureAffixCategory.Armor);

            CreatureAffix w1 = CreatureAffixRules.RollForSpecies(weaponSp, 1, 12345UL);
            CreatureAffix w1Again = CreatureAffixRules.RollForSpecies(weaponSp, 1, 12345UL);
            Assert.That(w1, Is.EqualTo(w1Again));
            Assert.That(w1.Category, Is.EqualTo(CreatureAffixCategory.Weapon));
            Assert.That(w1.Tier, Is.EqualTo(1));
            Assert.That(w1.Effects.Count, Is.EqualTo(1));
            Assert.That(w1.FloorElement, Is.Null);

            CreatureAffix a2 = CreatureAffixRules.RollForSpecies(armorSp, 2, 999UL);
            Assert.That(a2.Category, Is.EqualTo(CreatureAffixCategory.Armor));
            Assert.That(a2.Tier, Is.EqualTo(2));
            Assert.That(a2.Effects.Count, Is.EqualTo(1));

            // Check accessory tier scaling across seeds for both elemental (4/8/12) and resist (3/5/8)
            bool sawElemental = false;
            bool sawResist = false;
            for (ulong s = 1; s <= 30 && !(sawElemental && sawResist); s++)
            {
                CreatureAffix acc1 = CreatureAffixRules.RollForSpecies(accSp, 1, s);
                CreatureAffix acc2 = CreatureAffixRules.RollForSpecies(accSp, 2, s);
                CreatureAffix acc3 = CreatureAffixRules.RollForSpecies(accSp, 3, s);
                if (acc1.FloorElement.HasValue)
                {
                    sawElemental = true;
                    Assert.That(acc1.Effects[0].Delta, Is.EqualTo(4));
                    Assert.That(acc2.Effects[0].Delta, Is.EqualTo(8));
                    Assert.That(acc3.Effects[0].Delta, Is.EqualTo(12));
                    Assert.That(acc1.FloorElement, Is.EqualTo(Element.Fire));
                }
                else
                {
                    sawResist = true;
                    Assert.That(acc1.Effects.Count, Is.EqualTo(3));
                    Assert.That(acc1.Effects[0].Delta, Is.EqualTo(3));
                    Assert.That(acc2.Effects[0].Delta, Is.EqualTo(5));
                    Assert.That(acc3.Effects[0].Delta, Is.EqualTo(8));
                }
            }
            Assert.That(sawElemental && sawResist, Is.True);

            // Mythic always forces 3★ even when tier 1 is requested
            CreatureAffix myth = CreatureAffixRules.RollForSpecies(mythicSp, 1, 777UL);
            Assert.That(myth.Tier, Is.EqualTo(3));
            Assert.That(myth.Category, Is.EqualTo(CreatureAffixCategory.Armor));
            Assert.That(myth.Effects[0].Delta, Is.EqualTo(12).Or.EqualTo(24));
        }

        [Test]
        public void BossTier_and_InheritEggTier_follow_planet_stage_and_parent_rules()
        {
            Assert.That(CreatureAffixRules.BossTierFor(PlanetSize.Asteroid), Is.EqualTo(1));
            Assert.That(CreatureAffixRules.BossTierFor(PlanetSize.Moon), Is.EqualTo(1));
            Assert.That(CreatureAffixRules.BossTierFor(PlanetSize.Planet), Is.EqualTo(2));
            Assert.That(CreatureAffixRules.BossTierFor(PlanetSize.Supergiant), Is.EqualTo(3));

            Assert.That(CreatureAffixRules.BossTierFor(CreatureStage.Juvenile), Is.EqualTo(1));
            Assert.That(CreatureAffixRules.BossTierFor(CreatureStage.Adolescent), Is.EqualTo(1));
            Assert.That(CreatureAffixRules.BossTierFor(CreatureStage.Adult), Is.EqualTo(2));
            Assert.That(CreatureAffixRules.BossTierFor(CreatureStage.Overload), Is.EqualTo(3));

            var tier2 = new CreatureAffix(CreatureAffixCategory.Armor, 2, null,
                new[] { new CreatureAffixEffect(EffectType.EvasionModPercent, false, default, 8) });
            var tier3 = new CreatureAffix(CreatureAffixCategory.Weapon, 3, null,
                new[] { new CreatureAffixEffect(EffectType.AccuracyMod, false, default, 10) });

            Assert.That(CreatureAffixRules.InheritEggTier(null), Is.EqualTo(1));
            Assert.That(CreatureAffixRules.InheritEggTier(tier2), Is.EqualTo(2));
            Assert.That(CreatureAffixRules.InheritEggTier(null, isMythic: true), Is.EqualTo(3));
            Assert.That(CreatureAffixRules.InheritEggTier(tier2, tier3), Is.EqualTo(3));
        }

        [Test]
        public void Main_gets_full_affix_and_floor_while_partner_gets_25_percent_without_floor()
        {
            var elementalAcc = new CreatureAffix(CreatureAffixCategory.Accessory, 3, Element.Water,
                new[] { new CreatureAffixEffect(EffectType.MasteryMod, false, Element.Water, 12) });
            var weaponCd = new CreatureAffix(CreatureAffixCategory.Weapon, 2, null,
                new[] { new CreatureAffixEffect(EffectType.CdModPercent, true, Element.Metal, -6) });

            var mainFx = new List<EffectSpec>();
            var mainFloors = new List<Element>();
            CreatureAffixRules.CollectMainEffects(elementalAcc, mainFx, mainFloors);
            Assert.That(mainFx.Count, Is.EqualTo(1));
            Assert.That(mainFx[0].Delta, Is.EqualTo(12));
            Assert.That(mainFloors, Is.EqualTo(new[] { Element.Water }));

            var partnerFx = new List<EffectSpec>();
            CreatureAffixRules.CollectPartnerEffects(elementalAcc, partnerFx);
            CreatureAffixRules.CollectPartnerEffects(weaponCd, partnerFx);
            Assert.That(partnerFx.Count, Is.EqualTo(2));
            // 12 * 25% = 3 (no 100% floor inherited)
            Assert.That(partnerFx[0].Type, Is.EqualTo(EffectType.MasteryMod));
            Assert.That(partnerFx[0].Element, Is.EqualTo(Element.Water));
            Assert.That(partnerFx[0].Delta, Is.EqualTo(3));
            // -6 * 25% rounded away from zero = -2
            Assert.That(partnerFx[1].Type, Is.EqualTo(EffectType.CdModPercent));
            Assert.That(partnerFx[1].Delta, Is.EqualTo(-2));
        }
    }
}
