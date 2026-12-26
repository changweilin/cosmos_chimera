#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Net;
using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class DungeonSyncReloadPlayModeTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private readonly List<GameObject> _live = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _live.Count; i++)
            {
                if (_live[i] != null)
                {
                    Object.Destroy(_live[i]);
                }
            }

            _live.Clear();
        }

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset, Is.Not.Null, path);
            return asset;
        }

        private static IEnumerator WaitUntil(System.Func<bool> condition, float seconds, string what)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(condition(), Is.True, what + " within " + seconds + " s");
        }

        [UnityTest]
        public IEnumerator HeadlessServerBootstrap_syncs_dungeon_hazards_destructibles_switches_late_join_reconnect_and_reload()
        {
            const ulong seed = 424242UL;
            var go = new GameObject("HeadlessDungeonSyncTest");
            _live.Add(go);
            HeadlessServerBootstrap server = go.AddComponent<HeadlessServerBootstrap>();
            var cfg = new HeadlessServerConfig("DungeonDed", 0, 0, RoomGameMode.CoOp, "mineral_planet", seed, 4);
            server.StartServer(cfg, "demo-v1");
            Assert.That(server.DungeonSyncHost, Is.Not.Null);
            Assert.That(server.DungeonSyncHost.GeneratorVersion, Is.EqualTo(RoomDungeonPlanner.GeneratorVersion));

            RoomDungeon dungeon = RoomDungeonPlanner.Generate(seed, "tower", PlanetSize.Planet, new[] { "affix_frenzy" });
            RoomDungeonGeometry geometry = RoomDungeonGeometry.Build(dungeon, 640f, new float3(0f, 1f, 0f));
            var edges = new List<DungeonRouteEdge>();
            for (int r = 0; r < geometry.Dungeon.Rooms.Count; r++)
            {
                for (int side = RoomDungeon.North; side <= RoomDungeon.West; side <<= 1)
                {
                    int nb = geometry.Dungeon.Neighbour(r, side);
                    if (nb > r)
                    {
                        edges.Add(new DungeonRouteEdge("room_" + r, "room_" + nb));
                    }
                }
            }

            string entryNode = "room_" + geometry.Dungeon.EntranceRoom;
            string arenaNode = "room_" + geometry.Dungeon.BossRoom;
            edges.Add(new DungeonRouteEdge(entryNode, "exit"));
            edges.Add(new DungeonRouteEdge(entryNode, "side_alt", blockerElementId: "collapse_sole"));
            edges.Add(new DungeonRouteEdge("side_alt", arenaNode));

            var snap = new DungeonSyncSnapshot(
                DungeonSyncDataRules.CodecVersion,
                RoomDungeonPlanner.GeneratorVersion,
                seed,
                "tower",
                "dungeon_main",
                serverTick: 0L,
                sequence: 0L,
                serverTimeMs: 0L,
                destructibles: new[]
                {
                    new DungeonDestructibleState("dprop_0", false, false, false, -1L),
                    new DungeonDestructibleState("collapse_sole", false, true, false, -1L),
                },
                hazards: new[]
                {
                    new DungeonHazardTimerState("arc_1", DungeonHazardPhase.Idle, 3000, 1000, 1000, 1000, 3000, 0, 0L),
                },
                switches: new[]
                {
                    new DungeonSwitchState("arena_seal", false, true, -1L),
                });

            server.DungeonSyncHost.RegisterRoom(snap, entryNode, arenaNode, "exit", edges);
            server.DungeonSyncHost.CapturePreBattleCheckpoint("pre_boss", "tower", "dungeon_main");

            var req1 = new HandshakeRequest("P1", NetRoomInfo.CurrentProtocolVersion, RunPlanner.GeneratorVersion, "demo-v1");
            Assert.That(NetRoomClient.TryConnect("127.0.0.1", server.Host.BoundPort, req1, out NetRoomClient c1, out string e1), Is.True, e1);
            var req2 = new HandshakeRequest("P2", NetRoomInfo.CurrentProtocolVersion, RunPlanner.GeneratorVersion, "demo-v1");
            Assert.That(NetRoomClient.TryConnect("127.0.0.1", server.Host.BoundPort, req2, out NetRoomClient c2, out string e2), Is.True, e2);

            using (c1)
            using (c2)
            {
                var sc1 = new AuthoritativeDungeonSyncClient(seed, RoomDungeonPlanner.GeneratorVersion);
                var sc2 = new AuthoritativeDungeonSyncClient(seed, RoomDungeonPlanner.GeneratorVersion);
                c1.DungeonSnapshotReceived += (s, r) => sc1.ApplyFullSnapshot(s, r);
                c1.DungeonDiffReceived += d => sc1.ApplyDiff(d);
                c2.DungeonSnapshotReceived += (s, r) => sc2.ApplyFullSnapshot(s, r);
                c2.DungeonDiffReceived += d => sc2.ApplyDiff(d);

                yield return WaitUntil(() =>
                {
                    c1.Poll();
                    c2.Poll();
                    return c1.HandshakeCompleted && c2.HandshakeCompleted && c1.Handshake.Accepted && c2.Handshake.Accepted;
                }, 5f, "handshake");

                c1.SendDungeonSyncRequest("tower", "dungeon_main", -1L, string.Empty);
                c2.SendDungeonSyncRequest("tower", "dungeon_main", -1L, string.Empty);
                yield return WaitUntil(() =>
                {
                    c1.Poll();
                    c2.Poll();
                    return sc1.GetLastKnownSequence("tower", "dungeon_main") >= 0L &&
                           sc2.GetLastKnownSequence("tower", "dungeon_main") >= 0L;
                }, 5f, "initial dungeon sync");

                c1.SendDungeonDestroyCommand("tower", "dungeon_main", "dprop_0", false, false);
                c1.SendDungeonSwitchCommand("tower", "dungeon_main", "arena_seal", true, true);
                yield return WaitUntil(() =>
                {
                    c1.Poll();
                    c2.Poll();
                    return sc1.TryGetSnapshot("tower", "dungeon_main", out DungeonSyncSnapshot s1) &&
                           sc2.TryGetSnapshot("tower", "dungeon_main", out DungeonSyncSnapshot s2) &&
                           s1.Destructibles[1].IsDestroyed && s2.Destructibles[1].IsDestroyed &&
                           s1.Switches[0].IsActivated && s2.Switches[0].IsActivated;
                }, 5f, "destroy + switch broadcast");

                // Pre-battle reload restores baseline and syncs both connected clients.
                Assert.That(server.Host.RestoreAndBroadcastDungeonCheckpoint(
                    "pre_boss", "tower", "dungeon_main",
                    server.DungeonSyncHost.CurrentServerTick + 1L,
                    server.DungeonSyncHost.CurrentServerTimeMs + 100L,
                    out DungeonSyncSnapshot reloaded), Is.EqualTo(DungeonSyncApplyStatus.Applied));

                yield return WaitUntil(() =>
                {
                    c1.Poll();
                    c2.Poll();
                    return sc1.GetLastKnownSequence("tower", "dungeon_main") == reloaded.Sequence &&
                           sc2.GetLastKnownSequence("tower", "dungeon_main") == reloaded.Sequence;
                }, 5f, "reload broadcast");

                Assert.That(sc1.TryGetSnapshot("tower", "dungeon_main", out DungeonSyncSnapshot r1), Is.True);
                Assert.That(r1.Destructibles[1].IsDestroyed, Is.False);
                Assert.That(r1.Switches[0].IsActivated, Is.False);

                // Duplicate-hit suppression after reload.
                var hit = new DungeonHitEventKey("arc_1", "player_1", 0, 50L);
                Assert.That(server.DungeonSyncHost.TryAcceptHazardHit("tower", "dungeon_main", hit), Is.True);
                Assert.That(server.DungeonSyncHost.TryAcceptHazardHit("tower", "dungeon_main", hit), Is.False);
            }
        }

        [UnityTest]
        public IEnumerator PreBattle_RandomPreDungeonBoss_checkpoint_reload_keeps_route_open_and_enforces_save_boundaries()
        {
            Assert.That(SaveCheckpointPolicy.CanSaveCheckpoint(SaveWorldKind.LobbyPlanet, SaveCheckpointKind.OverworldAuto, insideDungeon: true), Is.False);
            Assert.That(SaveCheckpointPolicy.CanSaveCheckpoint(SaveWorldKind.CradlePlanet, SaveCheckpointKind.OverworldAuto, insideDungeon: true), Is.False);
            Assert.That(SaveCheckpointPolicy.CanSaveCheckpoint(SaveWorldKind.RandomPlanet, SaveCheckpointKind.RandomPreDungeonBoss, insideDungeon: true), Is.True);

            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            CombatBalance balance = CombatBalance.FromJson(balanceJson);
            Progression progression = Progression.FromJson(balanceJson);

            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef mineral = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c)
                {
                    (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                }
                else if (d is PlanetTypeDef t && t.Id == "mineral_planet")
                {
                    mineral = t;
                }
            }

            Assert.That(mineral, Is.Not.Null);
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            const CreatureStage stage = CreatureStage.Adolescent;
            PlanetSize size = BossDraw.SizeFor(stage);
            float radius = DemoGame.RadiusFor(size);

            ulong chosenSeed = 0UL;
            for (ulong seed = 11UL; seed < 40UL; seed++)
            {
                var elements = PlanetElementDraw.Draw(seed, size, mineral.ElementBias);
                if (DungeonEntrance.TryDraw(seed, size, elements, out AdvancedTerrainSpec entry) &&
                    entry.Form == AdvancedDungeonForm.Rooms)
                {
                    chosenSeed = seed;
                    break;
                }
            }

            Assert.That(chosenSeed, Is.GreaterThan(0UL), "expected a room-dungeon seed for mineral_planet");

            var resumeCp = new RunCheckpointSave(
                SaveWorldKind.RandomPlanet,
                SaveCheckpointKind.RandomPreDungeonBoss,
                chosenSeed,
                mineral.Id,
                size,
                stage,
                0f, 1f, 0f,
                beginnerQuestPhase: 0,
                discoveredSettlements: null,
                surfaceBossDefeated: false,
                dungeonBossDefeated: false);

            var session = new GameObject("RunPreBossReload").AddComponent<RunSession>();
            _live.Add(session.gameObject);
            session.Configure(
                copy,
                balance,
                Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = mineral,
                    Seed = chosenSeed,
                    Radius = radius,
                    IsLobbyPlanet = false,
                    BossStage = stage,
                    Party = party,
                    PartyIds = Enumerable.Range(1, party.Count).ToList(),
                    PartyExp = Enumerable.Repeat(progression.XpThreshold(60), party.Count).ToList(),
                    Progression = progression,
                    Materials = MaterialDrops.FromJson(balanceJson),
                    ResumeCheckpoint = resumeCp,
                },
                wild,
                _ => { },
                Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                null,
                null);

            Assert.That(session.HasTrialForTests, Is.True);
            yield return WaitUntil(() => session.StartedForTests, 60f, "pre-boss reload landing");
            yield return WaitUntil(() => session.TrialInsideForTests, 15f, "entered interior after reload");
            yield return null;

            Assert.That(session.TrialProgressForTests, Is.Not.Null);
            Assert.That(session.TrialProgressForTests.Step, Is.EqualTo(TrialStep.GuardDefeated));
            Assert.That(session.IsTrialArenaSealedForTests, Is.False, "arena seal must remain open after RandomPreDungeonBoss reload");

            RoomDungeonGeometry g = session.TrialGeometryForTests;
            int playerRoom = g.RoomAt(session.DirectionForTests(session.PlayerPositionForTests));
            Assert.That(playerRoom, Is.GreaterThanOrEqualTo(0), "reloaded player must stand inside a valid dungeon room");
            Assert.That(g.TryRoute(playerRoom, g.Dungeon.EntranceRoom, arenaSealed: false, null, out _), Is.True);
            Assert.That(g.TryRoute(playerRoom, g.Dungeon.BossRoom, arenaSealed: false, null, out _), Is.True);

            AuthoritativeDungeonSyncHost syncHost = session.DungeonSyncHostForTests;
            Assert.That(syncHost, Is.Not.Null);
            string dId = session.TrialTerrainForTests;
            Assert.That(syncHost.TryGetSnapshot(dId, "dungeon_main", out DungeonSyncSnapshot snap), Is.True);
            Assert.That(snap.Switches.Any(sw => sw.SwitchId == "arena_seal" && sw.IsActivated), Is.True);

            var hitKey = new DungeonHitEventKey("hazard_check", "player_1", 0, 100L);
            Assert.That(syncHost.TryAcceptHazardHit(dId, "dungeon_main", hitKey), Is.True);
            Assert.That(syncHost.TryAcceptHazardHit(dId, "dungeon_main", hitKey), Is.False);
        }
    }
}
#endif
