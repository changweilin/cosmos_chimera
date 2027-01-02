using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using NUnit.Framework;

namespace Cosmimera.Lobby.Tests
{
    public sealed class StarRiftRewardRulesTests
    {
        [Test]
        public void AffixRolls_are_deterministic_and_boosted_offering_upgrades_tiers()
        {
            var r1 = new Pcg32(12345UL, 'A');
            var r2 = new Pcg32(12345UL, 'A');
            bool ok1 = StarRiftRewardRules.TryRollRiftCaptureAffixTier(PlanetSize.Planet, SpawnRole.Elite,
                StarRiftOffering.Free, ref r1, out int tier1);
            bool ok2 = StarRiftRewardRules.TryRollRiftCaptureAffixTier(PlanetSize.Planet, SpawnRole.Elite,
                StarRiftOffering.Free, ref r2, out int tier2);
            Assert.That(ok1, Is.EqualTo(ok2));
            Assert.That(tier1, Is.EqualTo(tier2));

            var boostedRng = new Pcg32(99UL, 'B');
            Assert.That(StarRiftRewardRules.TryRollRiftCaptureAffixTier(PlanetSize.Moon, SpawnRole.Elite,
                StarRiftOffering.ForAffixBoost(Element.Water), ref boostedRng, out int eliteBoostTier), Is.True);
            Assert.That(eliteBoostTier, Is.EqualTo(2));

            Assert.That(StarRiftRewardRules.TryRollRiftCaptureAffixTier(PlanetSize.Planet, SpawnRole.Boss,
                StarRiftOffering.ForAffixBoost(Element.Fire), ref boostedRng, out int bossBoostTier), Is.True);
            Assert.That(bossBoostTier, Is.EqualTo(3));

            Assert.That(StarRiftRewardRules.TryRollRiftCaptureAffixTier(PlanetSize.Supergiant, SpawnRole.Boss,
                StarRiftOffering.ForAffixBoost(Element.Light), ref boostedRng, out int cappedTier), Is.True);
            Assert.That(cappedTier, Is.EqualTo(3));
        }

        [Test]
        public void RareEggRewards_scale_with_size_and_affix_boost()
        {
            StarRiftRewardRules.ResolveRiftBossEggReward(PlanetSize.Asteroid, Element.Fire,
                StarRiftOffering.Free, out int cAst, out int tAst);
            Assert.That(cAst, Is.EqualTo(1));
            Assert.That(tAst, Is.EqualTo(1));

            StarRiftRewardRules.ResolveRiftBossEggReward(PlanetSize.Asteroid, Element.Fire,
                StarRiftOffering.ForAffixBoost(Element.Fire), out _, out int tAstBoost);
            Assert.That(tAstBoost, Is.EqualTo(2));

            StarRiftRewardRules.ResolveRiftBossEggReward(PlanetSize.Supergiant, Element.Shadow,
                StarRiftOffering.Free, out int cSup, out int tSup);
            Assert.That(cSup, Is.EqualTo(2));
            Assert.That(tSup, Is.EqualTo(3));

            Assert.That(StarRiftRewardRules.PreferredEggIdForElement(Element.Light), Is.EqualTo("egg_sun"));
            Assert.That(StarRiftRewardRules.PreferredEggIdForElement(Element.Ice), Is.EqualTo("egg_moon"));
            Assert.That(StarRiftRewardRules.PreferredEggIdForElement(Element.Metal), Is.EqualTo("egg_star"));
        }

        [Test]
        public void EnchantDrops_are_exclusive_to_elite_and_boss_and_directed_adds_bonus()
        {
            var drops = new List<StarRiftCraftDrop>();
            var rng = new Pcg32(777UL, 'E');
            StarRiftRewardRules.RollRiftEnchantMaterialDrops(PlanetSize.Supergiant, SpawnRole.Normal,
                StarRiftOffering.ForDirectedDrop(Element.Thunder), ref rng, drops);
            Assert.That(drops, Is.Empty);

            StarRiftRewardRules.RollRiftEnchantMaterialDrops(PlanetSize.Supergiant, SpawnRole.Boss,
                StarRiftOffering.Free, ref rng, drops);
            Assert.That(drops.Count, Is.EqualTo(3));
            Assert.That(drops[0].ItemId, Is.EqualTo("craft_sigil_stone_t3"));
            Assert.That(drops[1].ItemId, Is.EqualTo("craft_magic_stone"));
            Assert.That(drops[2].ItemId, Is.EqualTo("raw_astral_marrow"));

            drops.Clear();
            StarRiftRewardRules.RollRiftEnchantMaterialDrops(PlanetSize.Planet, SpawnRole.Boss,
                StarRiftOffering.ForDirectedDrop(Element.Wood), ref rng, drops);
            Assert.That(drops.Count, Is.EqualTo(3)); // +1 bonus directed drop

            StarRiftRewardRules.ResolveDirectedMaterialDrop(SpawnRole.Elite,
                StarRiftOffering.ForDirectedDrop(Element.Ice), out bool directed, out Element elem, out int extra);
            Assert.That(directed, Is.True);
            Assert.That(elem, Is.EqualTo(Element.Ice));
            Assert.That(extra, Is.EqualTo(1));
        }

        [Test]
        public void Invalid_preconditions_throw_contract_exception()
        {
            var rng = new Pcg32(1UL, 'X');
            var drops = new List<StarRiftCraftDrop>();
            Assert.Throws<ContractException>(() => StarRiftRewardRules.TryRollRiftCaptureAffixTier(
                (PlanetSize)99, SpawnRole.Normal, StarRiftOffering.Free, ref rng, out _));
            Assert.Throws<ContractException>(() => StarRiftRewardRules.RollRiftEnchantMaterialDrops(
                PlanetSize.Asteroid, SpawnRole.Boss, StarRiftOffering.Free, ref rng, null));
            Assert.Throws<ContractException>(() => new StarRiftCraftDrop("", 1));
            Assert.Throws<ContractException>(() => new StarRiftCraftDrop("raw_stardust", 0));
        }
    }
}
