using System;
using System.Collections.Generic;
using Cosmimera.Core.Random;
using Cosmimera.Core.Contracts;
using Cosmimera.WorldGen;
using NUnit.Framework;

namespace Cosmimera.WorldGen.Tests.EditMode
{
    public sealed class DungeonRulesWave2Tests
    {
        [Test]
        public void Fixed_seed_pcg32_replays_identical_sequences()
        {
            var a = new Pcg32(0x170C2E9DUL, 57UL);
            var b = new Pcg32(0x170C2E9DUL, 57UL);
            var c = new Pcg32(0x170C2E9DUL, 58UL);

            for (int i = 0; i < 16; i++)
            {
                Assert.That(a.NextUInt(), Is.EqualTo(b.NextUInt()));
            }

            Assert.That(a.NextInt(0, 101), Is.InRange(0, 100));
            Assert.That(new Pcg32(0x170C2E9DUL, 57UL).NextUInt(), Is.Not.EqualTo(c.NextUInt()));
        }

        [Test]
        public void Tower_recomputes_conduction_grounding_insulation_and_boss_overload()
        {
            var nodes = new List<TowerCircuitNode>
            {
                new TowerCircuitNode(0, TowerNodeKind.PowerSource, isClosed: true),
                new TowerCircuitNode(1, TowerNodeKind.Conductor, isClosed: true),
                new TowerCircuitNode(2, TowerNodeKind.WaterPool, isClosed: true),
                new TowerCircuitNode(3, TowerNodeKind.BossShieldRelay, isClosed: true),
                new TowerCircuitNode(4, TowerNodeKind.GroundSwitch, isClosed: false),
                new TowerCircuitNode(5, TowerNodeKind.InsulatedPlatform, isClosed: true),
            };
            var edges = new List<TowerCircuitEdge>
            {
                new TowerCircuitEdge(0, 1, isClosed: true),
                new TowerCircuitEdge(1, 2, isClosed: true),
                new TowerCircuitEdge(2, 3, isClosed: true),
                new TowerCircuitEdge(1, 4, isClosed: true),
                // Even if linked, InsulatedPlatform must never conduct.
                new TowerCircuitEdge(1, 5, isClosed: true),
            };

            var tower = new TowerCircuitStateMachine(nodes, edges, isEnclosedIndoor: true);
            TowerCircuitSnapshot ungrounded = tower.Recompute();

            Assert.That(ungrounded.AllowsSkyLightning, Is.False);
            Assert.That(ungrounded.IsNodeHazardous(1), Is.True);
            Assert.That(ungrounded.IsNodeHazardous(2), Is.True);
            Assert.That(ungrounded.IsBossShieldOverloaded, Is.True);
            Assert.That(ungrounded.IsNodeHazardous(5), Is.False);

            Assert.That(tower.CanDischarge(ungrounded, 2), Is.True);
            // Closing the ground switch diverts the connected component safely.
            TowerCircuitSnapshot grounded = tower.SetNodeClosed(4, isClosed: true);
            Assert.That(grounded.IsNodeGrounded(1), Is.True);
            Assert.That(grounded.IsNodeHazardous(1), Is.False);
            Assert.That(grounded.IsNodeHazardous(3), Is.False);
            Assert.That(grounded.IsBossShieldOverloaded, Is.False);
            Assert.That(grounded.RecomputeCount, Is.EqualTo(2));
            Assert.That(tower.CanDischarge(ungrounded, 2), Is.False);
            Assert.That(tower.CanDischarge(grounded, 2), Is.False);
            var rearmed = tower.SetNodeClosed(4, false);
            Assert.That(tower.CanDischarge(rearmed, 2), Is.True);
            Assert.That(tower.CanDischarge(ungrounded, 2), Is.False);
        }

        [Test]
        public void Laboratory_handles_press_conveyor_magnet_liquid_and_power_off_manual_exit()
        {
            var lab = new LaboratoryStateMachine(idleMs: 1000, telegraphMs: 500, triggerMs: 500, recoverMs: 1000);

            Assert.That(lab.PowerOn, Is.True);
            Assert.That(lab.LightsOn, Is.True);
            Assert.That(lab.ElectricDoorsPowered, Is.True);
            Assert.That(lab.ConveyorActive, Is.True);
            Assert.That(lab.EmergencyManualExitOpen, Is.True);

            Assert.That(lab.EvaluatePressPhase(500), Is.EqualTo(Wave2CyclePhase.Idle));
            Assert.That(lab.EvaluatePressPhase(1200), Is.EqualTo(Wave2CyclePhase.Telegraph));
            Assert.That(lab.EvaluatePressPhase(1700), Is.EqualTo(Wave2CyclePhase.Trigger));
            Assert.That(lab.EvaluatePressPhase(2200), Is.EqualTo(Wave2CyclePhase.Recover));

            // Magnet attracts only ferromagnetic debris.
            Assert.That(lab.EvaluateMagneticPullMmPerSec(isFerromagnetic: true), Is.GreaterThan(0));
            Assert.That(lab.EvaluateMagneticPullMmPerSec(isFerromagnetic: false), Is.EqualTo(0));

            // Coolant is slippery; only conductive liquid electrifies.
            LabLiquidTileResult nonCond = lab.EvaluateLiquidTile(isCoolant: true, isConductive: false, adjacentToEnergizedGrid: true);
            Assert.That(nonCond.IsSlippery, Is.True);
            Assert.That(nonCond.IsElectrified, Is.False);

            LabLiquidTileResult cond = lab.EvaluateLiquidTile(isCoolant: true, isConductive: true, adjacentToEnergizedGrid: true);
            Assert.That(cond.IsSlippery, Is.True);
            Assert.That(cond.IsElectrified, Is.True);

            // Power-off halts machinery, lights, electric doors, and keeps manual exit open.
            lab.SetPower(false);
            Assert.That(lab.LightsOn, Is.False);
            Assert.That(lab.ElectricDoorsPowered, Is.False);
            Assert.That(lab.ConveyorActive, Is.False);
            Assert.That(lab.ActiveConveyorSpeedDmPerSec, Is.EqualTo(0));
            Assert.That(lab.EvaluatePressPhase(1700), Is.EqualTo(Wave2CyclePhase.Idle));
            Assert.Throws<ContractException>(() => lab.Restart(-1));
            Assert.That(lab.EvaluateMagneticPullMmPerSec(isFerromagnetic: true), Is.EqualTo(0));
            Assert.That(lab.EvaluateLiquidTile(isCoolant: true, isConductive: true, adjacentToEnergizedGrid: true).IsElectrified, Is.False);
            Assert.That(lab.EmergencyManualExitOpen, Is.True);
            lab.Restart(1700);
            Assert.That(lab.EvaluatePressPhase(1700), Is.EqualTo(Wave2CyclePhase.Idle));
            lab.Restart(2600);
            Assert.That(lab.EvaluatePressPhase(2700), Is.EqualTo(Wave2CyclePhase.Telegraph));
            Assert.That(lab.EvaluatePressPhase(3200), Is.EqualTo(Wave2CyclePhase.Trigger));
        }

        [Test]
        public void Labyrinth_enforces_light_sound_sensing_and_wall_shift_schedule()
        {
            var lab = new LabyrinthStateMachine(idleMs: 4000, telegraphMs: 1000, triggerMs: 2000, recoverMs: 1000);

            LabyrinthLightResult off = lab.EvaluateLightExposure(LabyrinthLightLevel.Off);
            LabyrinthLightResult dim = lab.EvaluateLightExposure(LabyrinthLightLevel.Dim);
            LabyrinthLightResult strong = lab.EvaluateLightExposure(LabyrinthLightLevel.Strong);

            Assert.That(off.TrapRevealRadiusM, Is.EqualTo(0));
            Assert.That(off.RevealsPosition, Is.False);
            Assert.That(strong.TrapRevealRadiusM, Is.GreaterThan(dim.TrapRevealRadiusM));
            Assert.That(strong.EnemyDetectionRadiusM, Is.GreaterThan(dim.EnemyDetectionRadiusM));

            LabyrinthNoiseResult run = lab.EvaluateNoiseEvent(LabyrinthNoiseKind.Run);
            LabyrinthNoiseResult heavy = lab.EvaluateNoiseEvent(LabyrinthNoiseKind.HeavyAttack);
            LabyrinthNoiseResult decoy = lab.EvaluateNoiseEvent(LabyrinthNoiseKind.MimicDecoy);

            Assert.That(heavy.SensingRadiusM, Is.GreaterThan(run.SensingRadiusM));
            Assert.That(run.HasDirectionalVisualCue, Is.True);
            Assert.That(decoy.IsMisleadingDecoy, Is.True);

            LabyrinthWallShiftState s0 = lab.EvaluateWallShift(1000);
            LabyrinthWallShiftState s1 = lab.EvaluateWallShift(4500);
            LabyrinthWallShiftState s2 = lab.EvaluateWallShift(6000);
            LabyrinthWallShiftState s3 = lab.EvaluateWallShift(9000);

            Assert.That(s0.Phase, Is.EqualTo(Wave2CyclePhase.Idle));
            Assert.That(s0.ActiveConfigIndex, Is.EqualTo(0));
            Assert.That(s1.Phase, Is.EqualTo(Wave2CyclePhase.Telegraph));
            Assert.That(s2.Phase, Is.EqualTo(Wave2CyclePhase.Trigger));
            Assert.That(s2.ActiveConfigIndex, Is.EqualTo(1));
            Assert.That(s3.ActiveConfigIndex, Is.EqualTo(1));
            Assert.That(s2.AlwaysPreservesPassableRoute, Is.True);
        }

        [Test]
        public void Temple_traces_beam_reflection_lens_focus_occlusion_and_residual_heat()
        {
            var temple = new TempleBeamStateMachine(6, 6, residualHeatDurationMs: 2000);
            // Beam starts at (0, 1) going East -> hits Lens at (1, 1) -> hits Slash Mirror (/) at (3, 1) -> turns North -> hits BossChargeReceiver at (3, 4).
            temple.SetCell(new GridCoord(1, 1), new TempleGridCell(TempleCellKind.Lens));
            temple.SetCell(new GridCoord(3, 1), new TempleGridCell(TempleCellKind.Mirror, MirrorOrientation.Slash));
            temple.SetCell(new GridCoord(3, 4), new TempleGridCell(TempleCellKind.BossChargeReceiver));

            Assert.Throws<ContractException>(() => temple.PreviewBeam(default, (CardinalDirection)99));
            Assert.Throws<ContractException>(() => temple.PreviewBeam(default, CardinalDirection.East, 0));
            var preview = temple.PreviewBeam(new GridCoord(0, 1), CardinalDirection.East);
            Assert.That(preview.ReachedBossReceiver, Is.True);
            Assert.That(temple.GetResidualHeatPermille(new GridCoord(3, 2), 0), Is.Zero);
            TempleBeamTraceResult lit = temple.TraceBeam(new GridCoord(0, 1), CardinalDirection.East, simTimeMs: 1000);
            Assert.That(lit.IsFocused, Is.True);
            Assert.That(lit.ReachedBossReceiver, Is.True);
            Assert.That(lit.BlockedByPillar, Is.False);
            Assert.That(temple.GetResidualHeatPermille(new GridCoord(3, 2), simTimeMs: 2000), Is.EqualTo(500));

            // Turn mirror to Backslash (\) so beam turns South instead of hitting receiver.
            Assert.That(temple.TurnMirror(new GridCoord(3, 1)), Is.EqualTo(MirrorOrientation.Backslash));
            TempleBeamTraceResult deflected = temple.TraceBeam(new GridCoord(0, 1), CardinalDirection.East, simTimeMs: 1500);
            Assert.That(deflected.ReachedBossReceiver, Is.False);

            // Movable pillar occludes beam.
            temple.SetCell(new GridCoord(2, 1), new TempleGridCell(TempleCellKind.MovablePillar));
            TempleBeamTraceResult occluded = temple.TraceBeam(new GridCoord(0, 1), CardinalDirection.East, simTimeMs: 1600);
            Assert.That(occluded.BlockedByPillar, Is.True);
            Assert.That(occluded.ReachedBossReceiver, Is.False);

            Assert.That(temple.TryMovePillar(new GridCoord(2, 1), new GridCoord(3, 1)), Is.False);
            Assert.That(temple.TryMovePillar(new GridCoord(2, 1), new GridCoord(2, 0)), Is.True);
            Assert.That(temple.PreviewBeam(new GridCoord(0, 1), CardinalDirection.East).BlockedByPillar, Is.False);
            // Power loss disables beam completely while residual heat decays to 0 after expiry.
            temple.SetPowerSource(false);
            Assert.That(temple.TraceBeam(new GridCoord(0, 1), CardinalDirection.East, simTimeMs: 4000).LitTiles.Count, Is.EqualTo(0));
            Assert.That(temple.GetResidualHeatPermille(new GridCoord(3, 2), simTimeMs: 4000), Is.EqualTo(0));
        }

        [Test]
        public void Space_computes_rotating_gravity_pressure_loss_decay_and_vacuum_disables_air_weather()
        {
            var velocity = new IntVec3(100, 200, int.MaxValue);
            var drift = SpaceEnvironmentStateMachine.ApplyOrbitalImpulse(velocity, new IntVec3(-100, -300, 1), false);
            Assert.That(drift.X, Is.Zero);
            Assert.That(drift.Y, Is.EqualTo(-100));
            Assert.That(drift.Z, Is.EqualTo(int.MaxValue));
            Assert.That(SpaceEnvironmentStateMachine.ApplyOrbitalImpulse(drift, velocity, true), Is.EqualTo(IntVec3.Zero));
            // ω = 1.0 rad/s (1000 mrad/s), r = 10 m (1000 cm) => 10.0 m/s² (10000 mm/s²).
            Assert.That(SpaceEnvironmentStateMachine.ComputeApparentGravityMmPerSec2(1000, 1000), Is.EqualTo(10000));
            Assert.That(SpaceEnvironmentStateMachine.ComputeApparentGravityMmPerSec2(0, 1000), Is.EqualTo(0));

            var space = new SpaceEnvironmentStateMachine(initialCabinPressurePermille: 1000, externalPressurePermille: 0, decayRatePermillePerSec: 250, hasHullBreach: false);
            SpaceEnvironmentSnapshot sealedState = space.StepPressureLoss(1000);
            Assert.That(sealedState.CabinPressurePermille, Is.EqualTo(1000));
            Assert.That(sealedState.OutwardThrustPermille, Is.EqualTo(0));
            Assert.That(sealedState.AllowsTornado, Is.True);
            Assert.That(sealedState.HasRecoveryAnchorPoint, Is.True);

            // Open breach -> pressure decays deterministically and thrust acts only while differential exists.
            space.SetHullBreach(true);
            SpaceEnvironmentSnapshot leaking = space.StepPressureLoss(2000);
            Assert.That(leaking.CabinPressurePermille, Is.EqualTo(500));
            Assert.That(leaking.OutwardThrustPermille, Is.EqualTo(500));
            Assert.That(leaking.IsVacuum, Is.False);

            // Equalize to vacuum -> thrust drops to 0; tornadoes, rain, and airborne sound disabled.
            SpaceEnvironmentSnapshot vacuum = space.StepPressureLoss(3000);
            Assert.That(vacuum.CabinPressurePermille, Is.EqualTo(0));
            Assert.That(vacuum.OutwardThrustPermille, Is.EqualTo(0));
            Assert.That(vacuum.IsVacuum, Is.True);
            Assert.That(vacuum.AllowsTornado, Is.False);
            Assert.That(vacuum.AllowsRain, Is.False);
            Assert.That(vacuum.AllowsAirSound, Is.False);
            Assert.That(vacuum.UsesStructuralVibrationCue, Is.True);
        }


        [Test]
        public void Space_pressure_decay_accumulates_substep_ticks_at_high_frame_rate()
        {
            var space = new SpaceEnvironmentStateMachine(1000, 0, decayRatePermillePerSec: 200, hasHullBreach: true);
            for (int i = 0; i < 250; i++)
            {
                space.StepPressureLoss(4); // 4ms * 250 = 1000ms -> should drop exactly 200 permille
            }

            Assert.That(space.GetSnapshot().CabinPressurePermille, Is.EqualTo(800));
        }

        [Test]
        public void Temple_beam_terminates_cleanly_on_mirror_loop()
        {
            var temple = new TempleBeamStateMachine(4, 4);
            temple.SetCell(new GridCoord(1, 0), new TempleGridCell(TempleCellKind.Mirror, MirrorOrientation.Backslash));
            temple.SetCell(new GridCoord(1, 1), new TempleGridCell(TempleCellKind.Mirror, MirrorOrientation.Slash));
            temple.SetCell(new GridCoord(0, 1), new TempleGridCell(TempleCellKind.Mirror, MirrorOrientation.Backslash));
            temple.SetCell(new GridCoord(0, 0), new TempleGridCell(TempleCellKind.Mirror, MirrorOrientation.Slash));

            TempleBeamTraceResult trace = temple.TraceBeam(new GridCoord(0, 0), CardinalDirection.East, simTimeMs: 0, maxSteps: 64);
            Assert.That(trace.LitTiles.Count, Is.LessThanOrEqualTo(4));
        }
    }
}
