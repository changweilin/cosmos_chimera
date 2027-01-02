using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.WorldGen;
using NUnit.Framework;

namespace Cosmimera.Lobby.Tests
{
    public sealed class FastTravelRulesTests
    {
        private static StoryProgressSnapshot Progress(
            bool tutorialDone = true,
            bool foodDone = false,
            bool migratoryDone = false,
            int[] defeated = null) =>
            new StoryProgressSnapshot(
                tutorialDone, foodDone, migratoryDone, false, false, false, false, false,
                0, null, defeated, null, null, null);

        [Test]
        public void UnlockedTier_progresses_from_locked_to_settlement2_to_migratory_return()
        {
            var none = default(TeamUtilityModifiers);
            Assert.That(FastTravelRules.UnlockedTier(Progress(), none, false), Is.EqualTo(FastTravelTier.Locked));
            Assert.That(FastTravelRules.UnlockedTier(Progress(), none, true), Is.EqualTo(FastTravelTier.SettlementToSettlement));
            Assert.That(FastTravelRules.UnlockedTier(Progress(defeated: new[] { 1 }), none, false),
                Is.EqualTo(FastTravelTier.SettlementToSettlement));
            Assert.That(FastTravelRules.UnlockedTier(Progress(foodDone: true), none, false),
                Is.EqualTo(FastTravelTier.SettlementToSettlement));
            Assert.That(FastTravelRules.UnlockedTier(Progress(migratoryDone: true), none, false),
                Is.EqualTo(FastTravelTier.WildernessAndCrossPlanet));

            TeamUtilityModifiers withReturn = FieldUtilityRules.ComputeTeamModifiers(new[] { Cosmimera.GameData.FieldUtility.ReturnVillage });
            Assert.That(FastTravelRules.UnlockedTier(Progress(), withReturn, false),
                Is.EqualTo(FastTravelTier.WildernessAndCrossPlanet));
        }

        [Test]
        public void CanTeleportToSettlement_enforces_tier_safezone_combat_indoor_and_dive_gates()
        {
            Assert.That(FastTravelRules.CanTeleportToSettlement(
                FastTravelTier.Locked, true, false, false, false, false, SettlementDomain.Land, true, false),
                Is.EqualTo(FastTravelRefusal.Locked));

            Assert.That(FastTravelRules.CanTeleportToSettlement(
                FastTravelTier.SettlementToSettlement, false, false, false, false, false, SettlementDomain.Land, true, false),
                Is.EqualTo(FastTravelRefusal.RequiresSettlement));

            Assert.That(FastTravelRules.CanTeleportToSettlement(
                FastTravelTier.SettlementToSettlement, true, false, false, false, false, SettlementDomain.Land, true, false),
                Is.EqualTo(FastTravelRefusal.None));

            Assert.That(FastTravelRules.CanTeleportToSettlement(
                FastTravelTier.WildernessAndCrossPlanet, false, false, false, false, false, SettlementDomain.Land, true, false),
                Is.EqualTo(FastTravelRefusal.None));

            Assert.That(FastTravelRules.CanTeleportToSettlement(
                FastTravelTier.WildernessAndCrossPlanet, false, true, false, false, false, SettlementDomain.Land, true, false),
                Is.EqualTo(FastTravelRefusal.InCombat));

            Assert.That(FastTravelRules.CanTeleportToSettlement(
                FastTravelTier.WildernessAndCrossPlanet, false, false, true, false, false, SettlementDomain.Land, true, false),
                Is.EqualTo(FastTravelRefusal.InTrainerBattle));

            Assert.That(FastTravelRules.CanTeleportToSettlement(
                FastTravelTier.WildernessAndCrossPlanet, false, false, false, true, false, SettlementDomain.Land, true, false),
                Is.EqualTo(FastTravelRefusal.InIndoorDungeon));

            Assert.That(FastTravelRules.CanTeleportToSettlement(
                FastTravelTier.WildernessAndCrossPlanet, false, false, false, false, true, SettlementDomain.Land, true, false),
                Is.EqualTo(FastTravelRefusal.BeginnerQuestLocked));

            Assert.That(FastTravelRules.CanTeleportToSettlement(
                FastTravelTier.WildernessAndCrossPlanet, false, false, false, false, false, SettlementDomain.Land, false, false),
                Is.EqualTo(FastTravelRefusal.TargetNotDiscovered));

            Assert.That(FastTravelRules.CanTeleportToSettlement(
                FastTravelTier.WildernessAndCrossPlanet, false, false, false, false, false, SettlementDomain.DeepSea, true, false),
                Is.EqualTo(FastTravelRefusal.RequiresDive));

            Assert.That(FastTravelRules.CanTeleportToSettlement(
                FastTravelTier.WildernessAndCrossPlanet, false, false, false, false, false, SettlementDomain.DeepSea, true, true),
                Is.EqualTo(FastTravelRefusal.None));
        }

        [Test]
        public void CanTravelCrossPlanet_requires_tier2_and_clear_state()
        {
            Assert.That(FastTravelRules.CanTravelCrossPlanet(
                FastTravelTier.SettlementToSettlement, true, false, false, false, false, false),
                Is.EqualTo(FastTravelRefusal.Locked));
            Assert.That(FastTravelRules.CanTravelCrossPlanet(
                FastTravelTier.WildernessAndCrossPlanet, false, false, false, false, false, false),
                Is.EqualTo(FastTravelRefusal.BeginnerQuestLocked));
            Assert.That(FastTravelRules.CanTravelCrossPlanet(
                FastTravelTier.WildernessAndCrossPlanet, true, false, false, false, false, true),
                Is.EqualTo(FastTravelRefusal.AlreadyOnTargetPlanet));
            Assert.That(FastTravelRules.CanTravelCrossPlanet(
                FastTravelTier.WildernessAndCrossPlanet, true, true, false, false, false, false),
                Is.EqualTo(FastTravelRefusal.InCombat));
            Assert.That(FastTravelRules.CanTravelCrossPlanet(
                FastTravelTier.WildernessAndCrossPlanet, true, false, false, false, false, false),
                Is.EqualTo(FastTravelRefusal.None));
        }

        [Test]
        public void Invalid_preconditions_throw_contract_exception()
        {
            var mods = default(TeamUtilityModifiers);
            Assert.Throws<ContractException>(() => FastTravelRules.UnlockedTier(null, mods));
            Assert.Throws<ContractException>(() => FastTravelRules.CanTeleportToSettlement(
                (FastTravelTier)99, true, false, false, false, false, SettlementDomain.Land, true, false));
            Assert.Throws<ContractException>(() => FastTravelRules.CanTeleportToSettlement(
                FastTravelTier.Locked, true, false, false, false, false, (SettlementDomain)99, true, false));
            Assert.Throws<ContractException>(() => FastTravelRules.CanTravelCrossPlanet(
                (FastTravelTier)99, true, false, false, false, false, false));
        }
    }
}
