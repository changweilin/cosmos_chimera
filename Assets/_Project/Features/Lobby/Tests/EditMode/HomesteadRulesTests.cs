using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.Lobby.Tests
{
    public sealed class HomesteadRulesTests
    {
        [Test]
        public void Slot_policy_and_peace_checks_enforce_bounds_and_guardian_presence()
        {
            Assert.That(HomesteadSlotPolicy.UnlockedSlotCount(false, true, true), Is.EqualTo(0));
            Assert.That(HomesteadSlotPolicy.UnlockedSlotCount(true, false, false), Is.EqualTo(1));
            Assert.That(HomesteadSlotPolicy.UnlockedSlotCount(true, true, false), Is.EqualTo(2));
            Assert.That(HomesteadSlotPolicy.UnlockedSlotCount(true, false, true), Is.EqualTo(2));
            Assert.That(HomesteadSlotPolicy.UnlockedSlotCount(true, true, true), Is.EqualTo(3));

            Assert.That(HomesteadSlotPolicy.IsHomesteadPeaceful(42, new[] { 7, 42, 99 }), Is.True);
            Assert.That(HomesteadSlotPolicy.IsHomesteadPeaceful(42, new[] { 7, 99 }), Is.False);
            Assert.Throws<ContractException>(() => HomesteadSlotPolicy.IsHomesteadPeaceful(0, Array.Empty<int>()));
            Assert.Throws<ContractException>(() => HomesteadSlotPolicy.IsHomesteadPeaceful(1, null));

            Assert.That(HomesteadSlotPolicy.EvaluateStarPortalAccess(true, false, false, false, false),
                Is.EqualTo(CreatureBoxAccessRefusal.None));
            Assert.That(HomesteadSlotPolicy.EvaluateStarPortalAccess(false, false, false, false, false),
                Is.EqualTo(CreatureBoxAccessRefusal.OutsideSafeZone));
            Assert.That(HomesteadSlotPolicy.EvaluateStarPortalAccess(true, true, false, false, false),
                Is.EqualTo(CreatureBoxAccessRefusal.InCombat));
        }

        [Test]
        public void Work_tick_is_deterministic_and_applies_hatch_production_and_build_bonuses()
        {
            var workers = new[]
            {
                new HomesteadWorkerInfo(1, 0, Element.Fire, 50, hasEggHatchBoost: false), // Idle guardian
                new HomesteadWorkerInfo(2, 1, Element.Fire, 20, hasEggHatchBoost: true),  // Hatcher (+50% boost)
                new HomesteadWorkerInfo(3, 2, Element.Wood, 45, hasEggHatchBoost: false), // Producer (>= LV40 -> tier 2)
                new HomesteadWorkerInfo(4, 3, Element.Earth, 30, hasEggHatchBoost: false),// Builder
            };
            var craftPool = new[] { "raw_iron_ore", "raw_stone" };

            HomesteadWorkTickResult r1 = HomesteadWorkRules.ComputeSettlementTick(
                12345UL, 1, Element.Wood, workers, completedHatcheries: 2, completedWorkshops: 1, craftPool);
            HomesteadWorkTickResult r2 = HomesteadWorkRules.ComputeSettlementTick(
                12345UL, 1, Element.Wood, workers, completedHatcheries: 2, completedWorkshops: 1, craftPool);

            // Base 30,000 * 1.5 (boost/Fire) * 1.5 (2 hatcheries = +50%) = 67,500
            Assert.That(r1.EggProgressPpm, Is.EqualTo(67_500L));
            Assert.That(r1.BuildProgressPerBlueprintPpm, Is.EqualTo(HomesteadWorkRules.BaseBuildPerWorkerTickPpm));
            Assert.That(r1.ProducedMaterials.Count, Is.EqualTo(1));
            Assert.That(r1.ProducedMaterials[0].Key.Tier, Is.EqualTo(2));
            Assert.That(r1.ProducedCraftItems.Count, Is.EqualTo(1));
            Assert.That(r1.ProducedCraftItems[0].Quantity, Is.EqualTo(2)); // 1 + 1 workshop bonus

            // Exact determinism
            Assert.That(r2.EggProgressPpm, Is.EqualTo(r1.EggProgressPpm));
            Assert.That(r2.ProducedMaterials[0].Key, Is.EqualTo(r1.ProducedMaterials[0].Key));
            Assert.That(r2.ProducedCraftItems[0].ItemId, Is.EqualTo(r1.ProducedCraftItems[0].ItemId));

            Assert.That(HomesteadWorkRules.ComputeRealtimeBuildStepPpm(2, 1.5f), Is.EqualTo(600_000));
            Assert.Throws<ContractException>(() => HomesteadWorkRules.ComputeRealtimeBuildStepPpm(-1, 1f));
            Assert.Throws<ContractException>(() => HomesteadWorkRules.ComputeSettlementTick(
                1UL, -1, Element.Wood, workers, 0, 0, craftPool));
        }

        [Test]
        public void Placement_validation_rejects_underwater_crowded_invalid_and_over_capacity()
        {
            const float radius = 640f;
            float3 northPole = new float3(0f, 1f, 0f);
            float3 nearby = math.normalize(new float3(2f / radius, 1f, 0f));
            float3 far = math.normalize(new float3(10f / radius, 1f, 0f));

            var existing = new List<(float3 Dir, bool IsBuilding)> { (northPole, true) };

            Assert.That(HomesteadPlacementRules.ValidatePlacement(
                new float3(float.NaN, 1f, 0f), 1f, 0f, radius, true, existing, 10),
                Is.EqualTo(PlacementValidationResult.InvalidDirection));

            Assert.That(HomesteadPlacementRules.ValidatePlacement(
                far, -2f, 0f, radius, true, existing, 10),
                Is.EqualTo(PlacementValidationResult.Underwater));

            Assert.That(HomesteadPlacementRules.ValidatePlacement(
                nearby, 1f, 0f, radius, true, existing, 10),
                Is.EqualTo(PlacementValidationResult.TooCloseToExisting));

            Assert.That(HomesteadPlacementRules.ValidatePlacement(
                far, 1f, 0f, radius, true, existing, 10),
                Is.EqualTo(PlacementValidationResult.Ok));

            Assert.That(HomesteadPlacementRules.ValidatePlacement(
                far, 1f, 0f, radius, true, existing, 1),
                Is.EqualTo(PlacementValidationResult.CapacityReached));

            Assert.Throws<ContractException>(() => HomesteadPlacementRules.ValidatePlacement(
                far, 1f, 0f, 0f, true, existing, 10));
        }
    }
}
