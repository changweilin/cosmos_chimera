using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using NUnit.Framework;

namespace Cosmimera.WorldGen.Tests.EditMode
{
    public sealed class HazardCycleReachabilityRulesTests
    {
        [Test]
        public void Deterministic_seed_and_timeline_match_across_repeated_evaluations()
        {
            ulong seedA = HazardCycleReachabilityRules.DeriveHazardSeed(42UL, 3, "volcano", "arena_01", "fissure_a");
            ulong seedB = HazardCycleReachabilityRules.DeriveHazardSeed(42UL, 3, "volcano", "arena_01", "fissure_a");
            ulong seedDifferent = HazardCycleReachabilityRules.DeriveHazardSeed(42UL, 3, "volcano", "arena_01", "fissure_b");

            Assert.That(seedA, Is.EqualTo(seedB));
            Assert.That(seedA, Is.Not.EqualTo(seedDifferent));

            var spec = new HazardCycleSpec(
                "fissure_a", "volcano", "arena_01", HazardEventChannel.DirectHit,
                initialOffsetMs: 500,
                idleDurationMs: 1000,
                telegraphDurationMs: 1500,
                triggerDurationMs: 800,
                recoverDurationMs: 700,
                jitterMaxMs: 250,
                rawDamagePermille: 120,
                rawAilmentBuildup: 35,
                coveredZoneMask: 0b0011UL,
                requiresDirectionalVisualCue: true);

            HazardCycleSnapshot initialSnap = HazardCycleReachabilityRules.EvaluateCycleState(spec, 200L, seedA);
            Assert.That(initialSnap.Phase, Is.EqualTo(HazardCyclePhase.Idle));
            Assert.That(initialSnap.PhaseRemainingMs, Is.EqualTo(300));
            Assert.That(initialSnap.VisualWarningActive, Is.False);

            // Determinism check across a full sequence of timestamps
            long[] sampleTimes = { 0L, 499L, 500L, 1800L, 3500L, 4800L, 9200L };
            foreach (long t in sampleTimes)
            {
                HazardCycleSnapshot s1 = HazardCycleReachabilityRules.EvaluateCycleState(spec, t, seedA);
                HazardCycleSnapshot s2 = HazardCycleReachabilityRules.EvaluateCycleState(spec, t, seedB);
                Assert.That(s1.Phase, Is.EqualTo(s2.Phase));
                Assert.That(s1.CycleIndex, Is.EqualTo(s2.CycleIndex));
                Assert.That(s1.PhaseRemainingMs, Is.EqualTo(s2.PhaseRemainingMs));
                Assert.That(s1.NextTransitionAtMs, Is.EqualTo(s2.NextTransitionAtMs));
            }
        }

        [Test]
        public void Telegraph_trigger_and_recover_phases_advance_in_exact_order()
        {
            var spec = new HazardCycleSpec(
                "arc_01", "tower", "room_02", HazardEventChannel.DirectHit,
                initialOffsetMs: 0,
                idleDurationMs: 1000,
                telegraphDurationMs: 1200,
                triggerDurationMs: 600,
                recoverDurationMs: 400,
                jitterMaxMs: 0,
                rawDamagePermille: 150,
                rawAilmentBuildup: 40,
                coveredZoneMask: 0b0100UL,
                requiresDirectionalVisualCue: true);

            ulong seed = HazardCycleReachabilityRules.DeriveHazardSeed(7UL, 1, "tower", "room_02", "arc_01");

            HazardCycleSnapshot idle = HazardCycleReachabilityRules.EvaluateCycleState(spec, 500L, seed);
            Assert.That(idle.Phase, Is.EqualTo(HazardCyclePhase.Idle));
            Assert.That(idle.VisualWarningActive, Is.False);

            HazardCycleSnapshot telegraph = HazardCycleReachabilityRules.EvaluateCycleState(spec, 1000L, seed);
            Assert.That(telegraph.Phase, Is.EqualTo(HazardCyclePhase.Telegraph));
            Assert.That(telegraph.PhaseRemainingMs, Is.EqualTo(1200));
            Assert.That(telegraph.VisualWarningActive, Is.True);

            HazardCycleSnapshot trigger = HazardCycleReachabilityRules.EvaluateCycleState(spec, 2200L, seed);
            Assert.That(trigger.Phase, Is.EqualTo(HazardCyclePhase.Trigger));
            Assert.That(trigger.PhaseRemainingMs, Is.EqualTo(600));
            Assert.That(trigger.VisualWarningActive, Is.True);

            HazardCycleSnapshot recover = HazardCycleReachabilityRules.EvaluateCycleState(spec, 2800L, seed);
            Assert.That(recover.Phase, Is.EqualTo(HazardCyclePhase.Recover));
            Assert.That(recover.PhaseRemainingMs, Is.EqualTo(400));
            Assert.That(recover.VisualWarningActive, Is.False);

            HazardCycleSnapshot nextCycle = HazardCycleReachabilityRules.EvaluateCycleState(spec, 3200L, seed);
            Assert.That(nextCycle.CycleIndex, Is.EqualTo(1));
            Assert.That(nextCycle.Phase, Is.EqualTo(HazardCyclePhase.Idle));
        }

        [Test]
        public void Door_spawn_and_interaction_grace_prevent_unwarned_hits()
        {
            DoorTransitionGracePolicy policy = DoorTransitionGracePolicy.Default;
            long doorGraceUntil = HazardCycleReachabilityRules.ComputeGraceUntilMs(1000L, ActorInteractionState.DoorTransition, policy);
            Assert.That(doorGraceUntil, Is.EqualTo(2500L));

            TerrainAdmissionResult admission = TerrainExposureImmunityMatrix.EvaluateAdmission(
                "volcano",
                TerrainPlanetContext.HomePlanet,
                Array.Empty<PartyUtilityContributor>(),
                isTrialActive: false,
                isTrialCompleted: false);

            var request = new HazardDamageRequest(
                eventId: 101L,
                targetId: 1,
                channel: HazardEventChannel.DirectHit,
                rawDamagePermille: 200,
                rawAilmentBuildup: 50,
                elementResistancePermille: 0,
                isTargetInvincible: false);

            var doorTarget = new HazardActorTarget(
                actorId: 1,
                role: HazardActorRole.Player,
                currentHpPermille: 1000,
                interactionState: ActorInteractionState.DoorTransition,
                graceUntilMs: doorGraceUntil,
                recentHazardDamageInWindowPermille: 0,
                controlProtectedUntilMs: 0L);

            var ledger = new HazardEventLedger();
            HazardTargetingResolution blocked = HazardCycleReachabilityRules.ResolveActorHit(
                admission, request, doorTarget, 2499L, BossProtectionConfig.Default, appliesControlEffect: false, ledger: ledger);
            Assert.That(blocked.Outcome, Is.EqualTo(HazardTargetOutcome.BlockedByDoorGrace));
            Assert.That(blocked.FinalDamagePermille, Is.EqualTo(0));
            Assert.That(ledger.SettledCount, Is.EqualTo(0));

            HazardTargetingResolution afterGrace = HazardCycleReachabilityRules.ResolveActorHit(
                admission, request, doorTarget, 2500L, BossProtectionConfig.Default, appliesControlEffect: false, ledger: ledger);
            Assert.That(afterGrace.Outcome, Is.EqualTo(HazardTargetOutcome.Applied));
            Assert.That(afterGrace.FinalDamagePermille, Is.EqualTo(200));
            Assert.That(ledger.SettledCount, Is.EqualTo(1));

            var spawnTarget = new HazardActorTarget(1, HazardActorRole.Player, 1000, ActorInteractionState.Spawning, 2000L, 0, 0L);
            Assert.That(
                HazardCycleReachabilityRules.ResolveActorHit(admission, request, spawnTarget, 1500L, BossProtectionConfig.Default, false).Outcome,
                Is.EqualTo(HazardTargetOutcome.BlockedBySpawnGrace));

            var interactTarget = new HazardActorTarget(1, HazardActorRole.Player, 1000, ActorInteractionState.Interacting, 1750L, 0, 0L);
            Assert.That(
                HazardCycleReachabilityRules.ResolveActorHit(admission, request, interactTarget, 1749L, BossProtectionConfig.Default, false).Outcome,
                Is.EqualTo(HazardTargetOutcome.BlockedByInteractionGrace));
        }

        [Test]
        public void Unsolvable_overlapping_hazard_with_boss_attack_is_deferred_and_re_telegraphed()
        {
            ulong allSafeZones = 0b1111UL;
            var activeBossAttack = new HazardAttackWindow(
                "boss_slam",
                HazardWindowSource.BossAttack,
                telegraphStartMs: 1000L,
                triggerStartMs: 2000L,
                triggerEndMs: 3500L,
                coveredZoneMask: 0b0011UL);

            var candidateUnsolvable = new HazardAttackWindow(
                "lava_wave",
                HazardWindowSource.TerrainHazard,
                telegraphStartMs: 1200L,
                triggerStartMs: 2200L,
                triggerEndMs: 3200L,
                coveredZoneMask: 0b1100UL);

            ReachabilityCheckResult unsolvable = HazardCycleReachabilityRules.EvaluateCombinedReachability(
                allSafeZones,
                currentSafeZoneMask: 0b0001UL,
                activeWindows: new[] { activeBossAttack },
                candidate: candidateUnsolvable,
                maxSimultaneousHazards: 3,
                reTelegraphLeadMs: 1000);

            Assert.That(unsolvable.IsSolvable, Is.False);
            Assert.That(unsolvable.Reason, Is.EqualTo(HazardDeferReason.NoSafeZoneRemaining));
            Assert.That(unsolvable.RemainingSafeZoneMask, Is.EqualTo(0UL));
            Assert.That(unsolvable.NewTelegraphStartMs, Is.EqualTo(3500L));
            Assert.That(unsolvable.NewTriggerStartMs, Is.EqualTo(4500L));
            Assert.That(unsolvable.RecommendedDeferMs, Is.EqualTo(2300));

            // Leaving one zone safe is solvable
            var candidateSolvable = new HazardAttackWindow(
                "lava_wave",
                HazardWindowSource.TerrainHazard,
                telegraphStartMs: 1200L,
                triggerStartMs: 2200L,
                triggerEndMs: 3200L,
                coveredZoneMask: 0b0100UL);

            ReachabilityCheckResult solvable = HazardCycleReachabilityRules.EvaluateCombinedReachability(
                allSafeZones,
                currentSafeZoneMask: 0b0100UL,
                activeWindows: new[] { activeBossAttack },
                candidate: candidateSolvable,
                maxSimultaneousHazards: 3,
                reTelegraphLeadMs: 1000);

            Assert.That(solvable.IsSolvable, Is.True);
            Assert.That(solvable.RemainingSafeZoneMask, Is.EqualTo(0b1000UL));
            Assert.That(solvable.RecommendedDeferMs, Is.EqualTo(0));
        }

        [Test]
        public void Scheduler_tracks_deferrals_and_protects_sole_primary_path_from_permanent_destruction()
        {
            var scheduler = new HazardTimelineScheduler(99UL, 2, allSafeZonesMask: 0b1111UL, maxSimultaneousHazards: 2);
            var spec = new HazardCycleSpec(
                "press_01", "laboratory", "lab_boss", HazardEventChannel.MechanicalImpact,
                0, 1000, 1000, 500, 500, 0, 100, 0, 0b1100UL, true);
            scheduler.RegisterHazard(spec);

            Assert.That(scheduler.TryRecordPermanentDestruction("bridge_sole", isSolePrimaryPath: true), Is.False);
            Assert.That(scheduler.DestroyedObstacleCount, Is.EqualTo(0));
            Assert.That(scheduler.TryRecordPermanentDestruction("crate_side", isSolePrimaryPath: false), Is.True);
            Assert.That(scheduler.IsObstacleDestroyed("crate_side"), Is.True);

            var activeBoss = new HazardAttackWindow("boss_beam", HazardWindowSource.BossAttack, 0L, 1500L, 2600L, 0b0011UL);
            var candidate = new HazardAttackWindow("press_01", HazardWindowSource.TerrainHazard, 1000L, 2000L, 2500L, 0b1100UL);
            ReachabilityCheckResult res = scheduler.EvaluateAndMaybeDefer(new[] { activeBoss }, candidate, 0b0001UL, 1000);
            Assert.That(res.IsSolvable, Is.False);

            IReadOnlyList<HazardCycleSnapshot> snaps = scheduler.GetSnapshots(2000L);
            Assert.That(snaps.Count, Is.EqualTo(1));
            Assert.That(snaps[0].WasDeferred, Is.True);
            Assert.That(snaps[0].DeferCount, Is.EqualTo(1));
            Assert.That(snaps[0].DeferReason, Is.EqualTo(HazardDeferReason.NoSafeZoneRemaining));
        }

        [Test]
        public void Guided_entry_needs_no_species_and_direct_hits_respect_resistance_and_remaining_boss_budget()
        {
            var caps = BossProtectionConfig.Default;
            foreach (var terrain in AdvancedTerrains.All)
            {
                var admission = TerrainExposureImmunityMatrix.EvaluateAdmission(terrain.Id,
                    TerrainPlanetContext.RandomPlanet, Array.Empty<PartyUtilityContributor>(), true, false);
                Assert.That(admission.IsAdmitted && admission.BackgroundExposureWaived, Is.True, terrain.Id);
                int previous = int.MaxValue;
                foreach (int resistance in new[] { -1000, 0, 500, 1000 })
                {
                    var hit = new HazardDamageRequest(1, 1, HazardEventChannel.DirectHit,
                        QuakeSchedule.CrackPermille, 0, resistance, false);
                    int damage = TerrainExposureImmunityMatrix.ResolveEvent(admission, hit).AppliedDamagePermille;
                    Assert.That(damage, Is.InRange(0, previous - 1), terrain.Id);
                    previous = damage;
                    foreach (int remaining in new[] { caps.BossComboCapPermille, 1, 0 })
                    {
                        var boss = new HazardActorTarget(1, HazardActorRole.Boss, 1000, ActorInteractionState.None,
                            0, caps.BossComboCapPermille - remaining, 0);
                        var result = HazardCycleReachabilityRules.ResolveActorHit(admission, hit, boss, 1, caps, false);
                        Assert.That(result.FinalDamagePermille,
                            Is.EqualTo(Math.Min(damage, Math.Min(remaining, caps.BossSingleHazardCapPermille))), terrain.Id);
                    }
                }
                Assert.That(previous, Is.Zero, terrain.Id);
            }
        }

        [Test]
        public void Unified_actor_targeting_caps_boss_one_shot_and_enforces_control_protection()
        {
            TerrainAdmissionResult admission = TerrainExposureImmunityMatrix.EvaluateAdmission(
                "laboratory",
                TerrainPlanetContext.HomePlanet,
                Array.Empty<PartyUtilityContributor>(),
                isTrialActive: false,
                isTrialCompleted: false);

            BossProtectionConfig bossConfig = BossProtectionConfig.Default;

            // Huge mechanical impact that would otherwise one-shot any target
            var lethalBossRequest = new HazardDamageRequest(
                eventId: 500L, targetId: 99, channel: HazardEventChannel.MechanicalImpact,
                rawDamagePermille: 1200, rawAilmentBuildup: 100, elementResistancePermille: 0, isTargetInvincible: false);

            var bossTarget = new HazardActorTarget(
                actorId: 99, role: HazardActorRole.Boss, currentHpPermille: 1000,
                interactionState: ActorInteractionState.None, graceUntilMs: 0L,
                recentHazardDamageInWindowPermille: 0, controlProtectedUntilMs: 0L);

            HazardTargetingResolution bossFirst = HazardCycleReachabilityRules.ResolveActorHit(
                admission, lethalBossRequest, bossTarget, 5000L, bossConfig, appliesControlEffect: true);
            Assert.That(bossFirst.Outcome, Is.EqualTo(HazardTargetOutcome.AppliedWithBossProtection));
            Assert.That(bossFirst.FinalDamagePermille, Is.EqualTo(bossConfig.BossSingleHazardCapPermille));
            Assert.That(bossFirst.DamageCapped, Is.True);
            Assert.That(bossFirst.ControlEffectAllowed, Is.True);
            Assert.That(bossFirst.NextControlProtectedUntilMs, Is.EqualTo(6500L));

            // Subsequent hit while BOSS is nearly dead and inside control protection
            var lowHpBoss = new HazardActorTarget(
                actorId: 99, role: HazardActorRole.Boss, currentHpPermille: 50,
                interactionState: ActorInteractionState.None, graceUntilMs: 0L,
                recentHazardDamageInWindowPermille: 200, controlProtectedUntilMs: 6500L);

            HazardTargetingResolution bossLow = HazardCycleReachabilityRules.ResolveActorHit(
                admission, lethalBossRequest, lowHpBoss, 5500L, bossConfig, appliesControlEffect: true);
            Assert.That(bossLow.FinalDamagePermille, Is.EqualTo(49));
            Assert.That(bossLow.ControlEffectAllowed, Is.False);

            // Standard enemy and ally creature use the same rules without BOSS caps
            var enemyTarget = new HazardActorTarget(10, HazardActorRole.Enemy, 1000, ActorInteractionState.None, 0L, 0, 0L);
            var allyTarget = new HazardActorTarget(11, HazardActorRole.AllyCreature, 1000, ActorInteractionState.None, 0L, 0, 0L);
            var sharedHitEnemy = new HazardDamageRequest(501L, 10, HazardEventChannel.DirectHit, 250, 20, 0, false);
            var sharedHitAlly = new HazardDamageRequest(501L, 11, HazardEventChannel.DirectHit, 250, 20, 0, false);

            HazardTargetingResolution enemyRes = HazardCycleReachabilityRules.ResolveActorHit(
                admission, sharedHitEnemy, enemyTarget, 5000L, bossConfig, appliesControlEffect: true);
            HazardTargetingResolution allyRes = HazardCycleReachabilityRules.ResolveActorHit(
                admission, sharedHitAlly, allyTarget, 5000L, bossConfig, appliesControlEffect: true);

            Assert.That(enemyRes.Outcome, Is.EqualTo(HazardTargetOutcome.Applied));
            Assert.That(allyRes.Outcome, Is.EqualTo(HazardTargetOutcome.Applied));
            Assert.That(enemyRes.FinalDamagePermille, Is.EqualTo(allyRes.FinalDamagePermille));
            Assert.That(enemyRes.ControlEffectAllowed, Is.EqualTo(allyRes.ControlEffectAllowed));
        }

        [Test]
        public void Invalid_arguments_throw_contract_exception()
        {
            Assert.Throws<ContractException>(() =>
                new BossProtectionConfig(1000, 1000, 2000, 1500, true, 600, 850));

            Assert.Throws<ContractException>(() =>
                new HazardTimelineScheduler(1UL, 1, allSafeZonesMask: 0UL, maxSimultaneousHazards: 2));

            Assert.Throws<ContractException>(() =>
                HazardCycleReachabilityRules.DeriveHazardSeed(1UL, 1, "", "room", "hazard"));
        }


        [Test]
        public void Background_exposure_bypasses_door_grace_while_direct_hit_is_negated()
        {
            var admission = TerrainExposureImmunityMatrix.EvaluateAdmission(
                "volcano", TerrainPlanetContext.RandomPlanet, Array.Empty<PartyUtilityContributor>(), false, false);
            var target = new HazardActorTarget(
                actorId: 10, role: HazardActorRole.Player, currentHpPermille: 1000,
                interactionState: ActorInteractionState.DoorTransition,
                graceUntilMs: 5000L, recentHazardDamageInWindowPermille: 0, controlProtectedUntilMs: 0L);
            var bossCfg = new BossProtectionConfig(300, 600, 3000, 1500, false, 700, 900);

            var bgReq = new HazardDamageRequest(1L, 10, HazardEventChannel.BackgroundExposure, 100, 10, 0, false);
            HazardTargetingResolution bgRes = HazardCycleReachabilityRules.ResolveActorHit(
                admission, bgReq, target, simTimeMs: 2000L, bossCfg, false);
            Assert.That(bgRes.Outcome, Is.EqualTo(HazardTargetOutcome.Applied));

            var directReq = new HazardDamageRequest(2L, 10, HazardEventChannel.DirectHit, 200, 20, 0, false);
            HazardTargetingResolution directRes = HazardCycleReachabilityRules.ResolveActorHit(
                admission, directReq, target, simTimeMs: 2000L, bossCfg, false);
            Assert.That(directRes.Outcome, Is.EqualTo(HazardTargetOutcome.BlockedByDoorGrace));
        }

        [Test]
        public void Zero_jitter_cycle_evaluates_large_sim_time_in_constant_time()
        {
            var spec = new HazardCycleSpec(
                "h1", "volcano", "r1", HazardEventChannel.DirectHit,
                0, 1000, 500, 500, 500, 0, 100, 0, 1UL, false);
            HazardCycleSnapshot snap = HazardCycleReachabilityRules.EvaluateCycleState(spec, 250_000_000_250L, 42UL);
            Assert.That(snap.Phase, Is.EqualTo(HazardCyclePhase.Idle));
            Assert.That(snap.PhaseElapsedMs, Is.EqualTo(250));
        }

        [Test]
        public void Non_overlapping_active_windows_are_evaluated_per_subinterval()
        {
            ulong allZones = 0b111UL;
            var active = new[]
            {
                new HazardAttackWindow("a", HazardWindowSource.TerrainHazard, 0, 1000, 2000, 0b010UL),
                new HazardAttackWindow("b", HazardWindowSource.TerrainHazard, 1000, 2000, 3000, 0b100UL),
            };
            var candidate = new HazardAttackWindow("c", HazardWindowSource.TerrainHazard, 500, 1000, 3000, 0b001UL);
            ReachabilityCheckResult res = HazardCycleReachabilityRules.EvaluateCombinedReachability(
                allZones, 0UL, active, candidate, maxSimultaneousHazards: 2, reTelegraphLeadMs: 500);
            Assert.That(res.IsSolvable, Is.True);
        }
    }
}
