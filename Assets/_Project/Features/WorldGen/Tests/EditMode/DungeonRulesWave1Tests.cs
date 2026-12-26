using System;
using System.Collections.Generic;
using NUnit.Framework;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests.EditMode
{
    [TestFixture]
    public sealed class DungeonRulesWave1Tests
    {
        private const ulong FixedSeed = 0x52_53_54_55_56UL;

        [Test]
        public void Volcano_uses_actual_rim_links_and_never_reignites_cooled_ground()
        {
            var spec = new HazardCycleSpec("rift", "volcano", "rim", HazardEventChannel.DirectHit,
                0, 0, 100, 100, 100, 0, 0, 0, 3, true);
            var vm = new VolcanoDungeonStateMachine(FixedSeed, spec, new[]
            {
                new VolcanoZoneNode(0, true, 1UL << 9),
                new VolcanoZoneNode(1, false, 0),
                new VolcanoZoneNode(9, true, 1)
            });
            Assert.That(vm.Advance(100).ActiveLavaMask, Is.EqualTo(2UL));
            Assert.That(vm.TryCoolLavaToCrust(1, 100, 500), Is.True);
            vm.Advance(200);
            Assert.That(vm.TryBreakCrust(1, true), Is.True);
            Assert.That(vm.GetSnapshot().ActiveLavaMask, Is.Zero);
            bool CanEscape(ulong blocked) => vm.EvaluateBossEruptionReachability(
                Array.Empty<HazardAttackWindow>(),
                new HazardAttackWindow("slam", HazardWindowSource.BossAttack, 0, 100, 200, blocked),
                1, 2, 100).IsSolvable;
            Assert.That(CanEscape(3), Is.True);
            Assert.That(CanEscape(1 | (1UL << 9)), Is.False);
        }

        [Test]
        public void Ice_patch_can_collapse_again_and_extreme_load_cannot_wrap()
        {
            var ice = new IceCapDungeonStateMachine(IceCapDomain.LandIceCap, new[]
            {
                new IceTileConfig(0, IceTileKind.ThickIce, 2, 4, 2, true),
                new IceTileConfig(1, IceTileKind.IceFissure, 2, 4, 2, false)
            });
            Assert.That(ice.ApplyIcePatch(1), Is.True);
            Assert.That(ice.ApplyLoad(1, 2, false).Stability, Is.EqualTo(IceTileStability.Cracked));
            Assert.That(ice.ApplyLoad(1, int.MaxValue, false).Stability, Is.EqualTo(IceTileStability.Broken));
            Assert.That(ice.ApplyIcePatch(1), Is.True);
            Assert.That(ice.ApplyFireToBridge(1), Is.True);
            Assert.That(ice.ApplyFireToBridge(1), Is.False);
        }

        [Test]
        public void Volcano_EruptionCoolCrustBreakAndReachability_Deterministic()
        {
            var spec = new HazardCycleSpec(
                "volcano_eruption_main",
                "volcano",
                "crater_rim",
                HazardEventChannel.DirectHit,
                0,
                1000,
                1500,
                3000,
                1000,
                0,
                120,
                40,
                1UL << 1,
                true);

            var zones = new[]
            {
                new VolcanoZoneNode(0, true, 1UL << 1),
                new VolcanoZoneNode(1, false, (1UL << 0) | (1UL << 2)),
                new VolcanoZoneNode(2, true, 1UL << 1),
            };

            var vm = new VolcanoDungeonStateMachine(FixedSeed, spec, zones);
            Assert.That(vm.IsCShapeSingleRim, Is.True);

            VolcanoSnapshot idle = vm.Advance(500);
            Assert.That(idle.Phase, Is.EqualTo(HazardCyclePhase.Idle));
            Assert.That(vm.GetZoneState(1), Is.EqualTo(VolcanoTileState.CoolRidge));

            VolcanoSnapshot tele = vm.Advance(1500);
            Assert.That(tele.Phase, Is.EqualTo(HazardCyclePhase.Telegraph));
            Assert.That(vm.GetZoneState(1), Is.EqualTo(VolcanoTileState.TremorCrack));

            VolcanoSnapshot trig = vm.Advance(3000);
            Assert.That(trig.Phase, Is.EqualTo(HazardCyclePhase.Trigger));
            Assert.That(vm.GetZoneState(1), Is.EqualTo(VolcanoTileState.ActiveLava));
            Assert.That(vm.HasReachableSafeZone(0), Is.True);
            Assert.That(vm.HasReachableSafeZone(1), Is.False);

            // Water/ice cools active lava into walkable crust.
            Assert.That(vm.TryCoolLavaToCrust(1, 3100, 1000), Is.True);
            Assert.That(vm.GetZoneState(1), Is.EqualTo(VolcanoTileState.CoolingCrust));
            Assert.That(vm.HasReachableSafeZone(1), Is.True);

            // Light hit does not break crust; heavy hit breaks it back to lava.
            Assert.That(vm.TryBreakCrust(1, false), Is.False);
            Assert.That(vm.TryBreakCrust(1, true), Is.True);
            Assert.That(vm.GetZoneState(1), Is.EqualTo(VolcanoTileState.ActiveLava));

            // Cool again and verify expiry restores ActiveLava during Trigger, then CoolRidge in Recover.
            Assert.That(vm.TryCoolLavaToCrust(1, 3500, 1000), Is.True);
            vm.Advance(4600);
            Assert.That(vm.GetZoneState(1), Is.EqualTo(VolcanoTileState.ActiveLava));
            vm.Advance(5600);
            Assert.That(vm.GetZoneState(1), Is.EqualTo(VolcanoTileState.CoolRidge));
        }

        [Test]
        public void IceCap_LoadCrackProgression_FireBridge_IcePatch_SeaVsLandSplit()
        {
            var seaTiles = new[]
            {
                new IceTileConfig(0, IceTileKind.ThickIce, 100, 200, 10, true),
                new IceTileConfig(1, IceTileKind.ThinIce, 50, 100, 3, false),
                new IceTileConfig(2, IceTileKind.SnowBridge, 40, 80, 2, false),
                new IceTileConfig(3, IceTileKind.DriftingFloe, 100, 200, 10, false),
            };

            var sea = new IceCapDungeonStateMachine(IceCapDomain.SeaIceShelf, seaTiles);
            Assert.That(sea.ApplyLoad(0, 500, true).Stability, Is.EqualTo(IceTileStability.Stable));
            Assert.That(sea.ApplyLoad(1, 30, false).Stability, Is.EqualTo(IceTileStability.Stable));
            Assert.That(sea.ApplyLoad(1, 25, false).Stability, Is.EqualTo(IceTileStability.Cracked));
            Assert.That(sea.ApplyLoad(1, 5, true).Stability, Is.EqualTo(IceTileStability.Broken));
            Assert.That(sea.GetRecoveryAnchorTileId(1), Is.EqualTo(0));

            Assert.That(sea.ApplyFireToBridge(2), Is.True);
            Assert.That(sea.GetTileState(2).Stability, Is.EqualTo(IceTileStability.Broken));
            Assert.That(sea.ApplyIcePatch(2), Is.True);
            Assert.That(sea.GetTileState(2).Stability, Is.EqualTo(IceTileStability.Stable));
            Assert.That(sea.GetTileState(2).IsPatchedByIce, Is.True);

            Assert.That(sea.TryDriftFloe(3, 15), Is.True);
            Assert.That(sea.GetFloeDriftOffsetDm(3), Is.EqualTo(15));
            Assert.That(sea.TryTriggerAvalanche(), Is.False);

            var landTiles = new[]
            {
                new IceTileConfig(0, IceTileKind.ThickIce, 100, 200, 10, true),
                new IceTileConfig(1, IceTileKind.IceFissure, 10, 20, 1, false),
                new IceTileConfig(2, IceTileKind.DriftingFloe, 100, 200, 10, false),
            };
            var land = new IceCapDungeonStateMachine(IceCapDomain.LandIceCap, landTiles);
            Assert.That(land.GetTileState(1).Stability, Is.EqualTo(IceTileStability.Broken));
            Assert.That(land.TryDriftFloe(2, 10), Is.False);
            Assert.That(land.TryTriggerAvalanche(), Is.True);
            Assert.That(land.AvalancheCount, Is.EqualTo(1));
        }

        [Test]
        public void Rainforest_FourLayer_WetDryFlammability_BridgeCutReturnReachability()
        {
            var nodes = new[] { 0, 1, 2, 3 };
            var buttress = new[] { 0, 2 };
            var bridges = new[]
            {
                new RainforestBridgeEdge(10, 0, 1, RainforestLayer.RootSystem, false),
                new RainforestBridgeEdge(11, 1, 2, RainforestLayer.Understory, true),
                new RainforestBridgeEdge(12, 0, 2, RainforestLayer.Trunk, true),
                new RainforestBridgeEdge(13, 2, 3, RainforestLayer.Canopy, true),
            };

            var rf = new RainforestDungeonStateMachine(0, nodes, buttress, bridges, false, 0);
            Assert.That(rf.GetSnapshot().ActiveLayerMask, Is.EqualTo(0x0F));
            Assert.That(rf.IsButtressHighRoad(2), Is.True);

            // Living wet vine resists ignition; dry vine ignites when dry.
            Assert.That(rf.TryIgniteBridge(10), Is.False);
            Assert.That(rf.TryIgniteBridge(11), Is.True);
            Assert.That(rf.GetBridgeState(11), Is.EqualTo(VineBridgeState.Burning));

            // Rain elevates root water and stops new ignition on dry vines.
            rf.SetRainState(true, 15);
            Assert.That(rf.GetSnapshot().RootWaterLevelDm, Is.EqualTo(15));
            Assert.That(rf.TryIgniteBridge(12), Is.False);

            // Edge 13 is the sole path to canopy node 3 -> cut refused.
            Assert.That(rf.TryCutBridge(13), Is.False);
            Assert.That(rf.AreAllNodesConnectedToReturn(), Is.True);

            // Edge 12 is redundant (0-1-2 still connects node 2) -> cut allowed.
            Assert.That(rf.TryCutBridge(12), Is.True);
            Assert.That(rf.GetBridgeState(12), Is.EqualTo(VineBridgeState.Cut));
            Assert.That(rf.AreAllNodesConnectedToReturn(), Is.True);
        }

        [Test]
        public void Cave_collapses_check_party_and_do_not_commit_failed_destruction()
        {
            var d = RoomDungeonPlanner.Generate(42, "cave", PlanetSize.Supergiant,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" });
            var g = RoomDungeonGeometry.Build(d, 640, new float3(0, 1, 0));
            var cave = new CaveDungeonStateMachine(new[] { new CavePillarNode(1, 9, false) }, Array.Empty<CaveCellConfig>());
            int[] party = { d.EntranceRoom, d.GuardRoom };
            bool Impact(int room) => cave.ImpactRoomSupport(1, room, g, false, party);
            Assert.Throws<ContractException>(() => Impact(-1));
            Assert.Throws<ContractException>(() => cave.ImpactRoomSupport(2, 0, g, false, party));
            Assert.Throws<ContractException>(() => cave.ImpactRoomSupport(1, 0, null, false, party));
            Assert.Throws<ContractException>(() => cave.ImpactRoomSupport(1, 0, g, false, null));
            Assert.Throws<ContractException>(() => cave.ImpactRoomSupport(1, 0, g, false, new[] { -1 }));
            Assert.That(Impact(d.GuardRoom), Is.True);
            Assert.That(Impact(d.GuardRoom), Is.False);
            Assert.That(Impact(d.EntranceRoom), Is.False);
            Assert.That(cave.RockfallCount, Is.Zero);
            Assert.That(cave.IsShortcutUnlocked(9), Is.False);
            for (int room = 0; room < d.Rooms.Count; room++)
            {
                if (room == d.BossRoom || room == d.GuardRoom || room == d.EntranceRoom) continue;
                if (!g.TryRoute(d.EntranceRoom, d.BossRoom, false, new[] { room }, out _)) continue;
                party[1] = room;
                Assert.That(Impact(room), Is.False);
                party[1] = d.GuardRoom;
                Assert.That(Impact(room), Is.True);
                Assert.That(cave.IsShortcutUnlocked(9), Is.True);
                return;
            }
            Assert.Fail("fixture needs a side room");
        }

        [Test]
        public void Cave_PillarSupport_SchedulerDestruction_WaterAndGasOxidizer()
        {
            var scheduler = new HazardTimelineScheduler(FixedSeed, 1, 0b1111UL, 2);
            var pillars = new[]
            {
                new CavePillarNode(1, 99, false),
                new CavePillarNode(2, -1, true),
            };
            var cells = new[]
            {
                new CaveCellConfig(10, -20, false, true, 400),
                new CaveCellConfig(11, -10, true, false, 400),
                new CaveCellConfig(12, 0, true, true, 400),
                new CaveCellConfig(13, 30, false, true, 400),
            };

            var cave = new CaveDungeonStateMachine(pillars, cells, scheduler);

            // Non-critical pillar cracks then collapses, unlocks shortcut, and records destruction in P3-51 scheduler.
            Assert.That(cave.ApplyPillarImpact(1, false), Is.False);
            Assert.That(cave.ApplyPillarImpact(1, true), Is.True);
            Assert.That(cave.GetPillarState(1), Is.EqualTo(CavePillarState.Cracked));
            Assert.That(cave.ApplyPillarImpact(1, true), Is.True);
            Assert.That(cave.GetPillarState(1), Is.EqualTo(CavePillarState.Collapsed));
            Assert.That(cave.IsShortcutUnlocked(99), Is.True);
            Assert.That(cave.RockfallCount, Is.EqualTo(1));
            Assert.That(scheduler.IsObstacleDestroyed("cave_pillar_1"), Is.True);

            // Sole high-path support cracks but refuses collapse.
            Assert.That(cave.ApplyPillarImpact(2, true), Is.True);
            Assert.That(cave.ApplyPillarImpact(2, true), Is.False);
            Assert.That(cave.GetPillarState(2), Is.EqualTo(CavePillarState.Cracked));

            // Groundwater seepage permitted when dry high road exists above.
            Assert.That(cave.TryExcavateAndSeep(10, true), Is.True);
            Assert.That(cave.IsCellFlooded(10), Is.True);
            // Highest cell cannot flood because no dry high road exists above it.
            Assert.That(cave.TryExcavateAndSeep(13, true), Is.False);

            // Gas requires source; combustion requires both source and oxidizer.
            Assert.That(cave.AccumulateGas(10, 500), Is.False);
            Assert.That(cave.AccumulateGas(11, 500), Is.True);
            Assert.That(cave.TryIgniteGas(11), Is.False);
            Assert.That(cave.AccumulateGas(12, 300), Is.True);
            Assert.That(cave.TryIgniteGas(12), Is.False);
            Assert.That(cave.AccumulateGas(12, 200), Is.True);
            Assert.That(cave.TryIgniteGas(12), Is.True);
            Assert.That(cave.ExplosionCount, Is.EqualTo(1));
            Assert.That(cave.GetGasConcentrationPermille(12), Is.EqualTo(0));
        }

        [Test]
        public void DeepSea_CurrentField_DoorwayCalmZone_LeeShelter_NoOxygenDrain()
        {
            var zones = new[]
            {
                new DeepSeaCurrentZone(1, 0, 100, 0, 100, 0, 100, new IntVec3(1000, 0, 0), false, false, false, false, 1000),
                new DeepSeaCurrentZone(2, 0, 10, 0, 100, 0, 100, new IntVec3(0, 0, 0), false, false, true, false, 0),
                new DeepSeaCurrentZone(3, 40, 60, 0, 100, 0, 100, new IntVec3(0, 0, 0), false, false, false, true, 200),
                new DeepSeaCurrentZone(4, 70, 90, 0, 100, 0, 100, new IntVec3(0, 1500, 0), true, true, false, false, 1000),
                new DeepSeaCurrentZone(5, 70, 90, 0, 100, 0, 100, new IntVec3(0, 2000, 0), true, false, false, false, 1000),
            };

            var ds = new DeepSeaDungeonStateMachine(zones);
            Assert.That(ds.IsOxygenDrainDisabledInRoom, Is.True);

            DeepSeaMotionSample openFlow = ds.SampleCurrentField(new IntVec3(20, 50, 50));
            Assert.That(openFlow.NetVelocityMmPerSec.X, Is.EqualTo(1000));
            Assert.That(openFlow.OxygenDrainPermillePerSec, Is.EqualTo(0));

            DeepSeaMotionSample calm = ds.SampleCurrentField(new IntVec3(5, 50, 50));
            Assert.That(calm.InsideDoorwayCalmZone, Is.True);
            Assert.That(calm.NetVelocityMmPerSec.X, Is.EqualTo(0));
            Assert.That(calm.OxygenDrainPermillePerSec, Is.EqualTo(0));

            DeepSeaMotionSample lee = ds.SampleCurrentField(new IntVec3(50, 50, 50));
            Assert.That(lee.InsideLeeShelter, Is.True);
            Assert.That(lee.NetVelocityMmPerSec.X, Is.EqualTo(200));
            Assert.That(lee.OxygenDrainPermillePerSec, Is.EqualTo(0));

            // Hydrothermal updraft requires active heat source (zone 4 adds 1500, zone 5 ignored).
            DeepSeaMotionSample vent = ds.SampleCurrentField(new IntVec3(80, 50, 50));
            Assert.That(vent.NetVelocityMmPerSec.Y, Is.EqualTo(1500));
            Assert.That(vent.DepthCueSign, Is.EqualTo(1));

            Assert.That(DeepSeaDungeonStateMachine.GetDepthCueSign(50, 20), Is.EqualTo(-1));
            Assert.That(DeepSeaDungeonStateMachine.GetDepthCueSign(50, 50), Is.EqualTo(0));
            Assert.That(DeepSeaDungeonStateMachine.GetDepthCueSign(50, 80), Is.EqualTo(1));

            ds.TriggerSiltCloud(1, 1000, 2500);
            Assert.That(ds.IsSiltCloudActive(1, 3000), Is.True);
            Assert.That(ds.IsSiltCloudActive(1, 3500), Is.False);
        }


        [Test]
        public void Volcano_cooling_crust_emits_steam_vent_mask_and_expires()
        {
            var spec = new HazardCycleSpec(
                "eruption", "volcano", "r1", HazardEventChannel.DirectHit,
                0, 1000, 1000, 2000, 1000, 0, 100, 0, 0b10UL, false);
            var zones = new[]
            {
                new VolcanoZoneNode(0, true, 0b10UL),
                new VolcanoZoneNode(1, false, 0b01UL),
            };
            var sm = new VolcanoDungeonStateMachine(1UL, spec, zones);
            sm.Advance(2500);
            Assert.That(sm.TryCoolLavaToCrust(1, 2500, 4000), Is.True);
            VolcanoSnapshot cooled = sm.GetSnapshot();
            Assert.That((cooled.SteamVentMask & (1UL << 1)) != 0UL, Is.True);
            Assert.That((cooled.CoolingCrustMask & (1UL << 1)) != 0UL, Is.True);

            VolcanoSnapshot later = sm.Advance(4100);
            Assert.That((later.SteamVentMask & (1UL << 1)) == 0UL, Is.True);
        }

        [Test]
        public void IceCap_recovery_anchor_and_cave_gas_handle_extreme_integers()
        {
            var tiles = new[]
            {
                new IceTileConfig(10, IceTileKind.ThickIce, 100, 200, 10, true),
                new IceTileConfig(11, IceTileKind.ThinIce, 10, 20, 2, false),
            };
            var ice = new IceCapDungeonStateMachine(IceCapDomain.SeaIceShelf, tiles);
            Assert.That(ice.GetRecoveryAnchorTileId(int.MinValue), Is.EqualTo(10));

            var cells = new[] { new CaveCellConfig(1, 0, hasGasSource: true, hasOxidizer: true, ignitionThresholdPermille: 500) };
            var cave = new CaveDungeonStateMachine(Array.Empty<CavePillarNode>(), cells);
            Assert.That(cave.AccumulateGas(1, int.MaxValue), Is.True);
            Assert.That(cave.GetGasConcentrationPermille(1), Is.EqualTo(1000));
        }
    }
}
