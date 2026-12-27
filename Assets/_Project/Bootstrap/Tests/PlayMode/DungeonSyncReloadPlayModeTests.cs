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
using Cosmimera.Planet;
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

                var late = new List<NetRoomClient>();
                try
                {
                    var replicas = new[] { sc1, sc2, null, null };
                    for (int i = 2; i < replicas.Length; i++)
                    {
                        var request = new HandshakeRequest("P" + (i + 1), NetRoomInfo.CurrentProtocolVersion,
                            RunPlanner.GeneratorVersion, "demo-v1");
                        Assert.That(NetRoomClient.TryConnect("127.0.0.1", server.Host.BoundPort, request,
                            out var client, out string error), Is.True, error);
                        late.Add(client);
                        var replica = new AuthoritativeDungeonSyncClient(seed, RoomDungeonPlanner.GeneratorVersion);
                        replicas[i] = replica;
                        client.DungeonSnapshotReceived += (s, reload) => replica.ApplyFullSnapshot(s, reload);
                        client.DungeonDiffReceived += diff => replica.ApplyDiff(diff);
                        yield return WaitUntil(() =>
                        {
                            client.Poll();
                            return client.HandshakeCompleted && client.Handshake.Accepted;
                        }, 5f, "late handshake");
                        Assert.That(client.SendDungeonSyncRequest("tower", "dungeon_main", -1, string.Empty), Is.True);
                    }
                    yield return WaitUntil(() =>
                    {
                        c1.Poll();
                        c2.Poll();
                        foreach (var client in late) client.Poll();
                        return replicas.All(replica => replica.TryGetSnapshot("tower", "dungeon_main", out var state) &&
                            state.Destructibles[1].IsDestroyed && state.Switches[0].IsActivated &&
                            state.StateHash == sc1.GetLastKnownStateHash("tower", "dungeon_main"));
                    }, 5f, "four peers converge after late join");
                }
                finally
                {
                    foreach (var client in late) client.Dispose();
                }

                // Pre-battle reload restores baseline and syncs both remaining clients.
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

        private static DemoCopy LoadCopy() =>
            new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);

        private static IEnumerable<TestCaseData> DungeonCases()
        {
            foreach (var spec in AdvancedTerrains.All)
            foreach (PlanetSize size in System.Enum.GetValues(typeof(PlanetSize)))
            {
                if (AdvancedTerrains.AppearsOn(spec, size))
                    yield return new TestCaseData(spec.Id, size);
            }
        }

        [TestCaseSource(nameof(DungeonCases))]
        public void Dungeon_tier_routes_revisit_and_authority(string id, PlanetSize size)
        {
            Assert.That(AdvancedTerrains.TryGet(id, out var spec), Is.True);
            var affixes = LoadCopy().GenericAffixIds;
            var pool = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset").All.OfType<CreatureDef>()
                .Where(c => !c.LineId.StartsWith("starter_")).ToList();
            foreach (ulong seed in new[] { 42UL, 424242UL })
            {
                RoomDungeon Generate() => spec.Form == AdvancedDungeonForm.SurfaceMaze
                    ? RoomDungeonPlanner.GenerateSurfaceMaze(seed, id, size, affixes, 0f)
                    : RoomDungeonPlanner.Generate(seed, id, size, affixes);
                var grid = Generate();
                var replay = Generate();
                CollectionAssert.AreEqual(grid.Rooms.Select(r => (r.X, r.Y, r.Doors, r.Role, r.ModuleId)),
                    replay.Rooms.Select(r => (r.X, r.Y, r.Doors, r.Role, r.ModuleId)), $"seed {seed}");
                var map = RoomDungeonGeometry.Build(grid, DemoGame.RadiusFor(size), new float3(0, 1, 0));
                Assert.That(TrialPlanner.TryPlan(seed, id, size, pool, LobbyPlanet.BossLevelForSize(size), out var plan),
                    Is.True, $"missing trial roster for {id} {size}");
                Assert.That(plan.Stage, Is.EqualTo(AdvancedTerrains.TrialStageFor(size)));
                Assert.That(plan.BossOverloads, Is.EqualTo(size == PlanetSize.Supergiant));
                var trial = new TrialProgress(plan);
                Assert.That(trial.Talk(), Is.True);
                foreach (bool revisit in new[] { false, true })
                {
                    Assert.That(trial.WaivesImmunity, Is.EqualTo(!revisit));
                    Assert.That(trial.OnArenaReached(), Is.False);
                    Assert.That(map.TryRoute(grid.EntranceRoom, grid.GuardRoom, trial.ArenaSealed, null, out _), Is.True);
                    Assert.That(map.TryRoute(grid.GuardRoom, grid.BossRoom, trial.ArenaSealed, null, out _), Is.False);
                    Assert.That(trial.OnGuardDefeated(), Is.True);
                    Assert.That(map.TryRoute(grid.GuardRoom, grid.BossRoom, trial.ArenaSealed, null, out _), Is.True);
                    Assert.That(trial.OnArenaReached(), Is.True);
                    if (revisit) Assert.That(trial.OnRegularBossDefeated(), Is.True);
                    else Assert.That(trial.OnFinalBattleEnded(true, false)?.FirstWin, Is.True);
                    Assert.That(map.TryRoute(grid.BossRoom, grid.EntranceRoom, trial.ArenaSealed, null, out _), Is.True);
                    Assert.That(trial.ResetAsRegularDungeon(), Is.True);
                }
                for (int players = 1; players <= 4; players++)
                    CheckAuthority(grid, seed, players);
            }
        }

        private static void CheckAuthority(RoomDungeon grid, ulong seed, int players)
        {
            const string room = "dungeon_main";
            string id = grid.TerrainId;
            var host = new AuthoritativeDungeonSyncHost(seed, RoomDungeonPlanner.GeneratorVersion);
            RunSession.RegisterDungeonRoom(host, grid, 0, 0, System.Array.Empty<DungeonDestructibleState>(), false, true);
            Assert.That(host.TryGetSnapshot(id, room, out var initial), Is.True);
            var boss = initial.Hazards.Single(h => h.HazardId == $"hazard_{id}_r{grid.BossRoom}");
            Assert.That(boss.TelegraphDurationMs, Is.GreaterThan(0));
            Assert.That(boss.RecoverDurationMs, Is.GreaterThan(0));
            var peers = new AuthoritativeDungeonSyncClient[players - 1];
            void Join(int i, DungeonSyncSnapshot snapshot)
            {
                peers[i] = new AuthoritativeDungeonSyncClient(seed, RoomDungeonPlanner.GeneratorVersion);
                Assert.That(peers[i].ApplySnapshotBytes(DungeonSyncDataRules.SerializeSnapshot(snapshot), out _),
                    Is.EqualTo(DungeonSyncApplyStatus.Applied));
            }
            for (int i = 0; i < peers.Length; i++) Join(i, initial);
            Assert.That(host.TrySetSwitchState(id, room, "arena_seal", true, true, out var gate, out _),
                Is.EqualTo(DungeonSyncApplyStatus.Applied));
            var diffs = new List<DungeonSyncDiff> { gate };
            // Start a fresh warning even if the seeded timer is already firing.
            long warning = boss.RemainingPhaseMs;
            if (boss.Phase == DungeonHazardPhase.Telegraph) warning += boss.TriggerDurationMs;
            if (boss.Phase is DungeonHazardPhase.Telegraph or DungeonHazardPhase.Trigger) warning += boss.RecoverDurationMs;
            if (boss.Phase != DungeonHazardPhase.Idle) warning += boss.IdleDurationMs;
            long trigger = warning + boss.TelegraphDurationMs;
            foreach (long time in new[] { warning, trigger - 1, trigger, trigger + boss.TriggerDurationMs })
            {
                host.AdvanceClock(time, time, diffs);
                if (time == trigger - 1 && peers.Length > 0)
                {
                    Assert.That(host.BuildCatchUpResponse(id, room, -1, string.Empty, out var mode,
                        out var snapshot, out _, out var reconcile), Is.True);
                    Assert.That(mode, Is.EqualTo(DungeonSyncCatchUpMode.FullSnapshot));
                    Assert.That(snapshot.ServerTimeMs, Is.EqualTo(time));
                    if (reconcile != null) diffs.Add(reconcile);
                    Join(peers.Length - 1, snapshot);
                }
                Assert.That(host.TryGetSnapshot(id, room, out var state), Is.True);
                var timer = state.Hazards.Single(h => h.HazardId == boss.HazardId);
                timer = DungeonSyncDataRules.ReconcileHazardTimer(timer, time - state.ServerTimeMs, time);
                if (time < trigger) Assert.That(timer.RemainingPhaseMs, Is.EqualTo(trigger - time));
                Assert.That(timer.Phase, Is.EqualTo(time < trigger ? DungeonHazardPhase.Telegraph :
                    time == trigger ? DungeonHazardPhase.Trigger : DungeonHazardPhase.Recover));
                foreach (var peer in peers)
                {
                    if (time != trigger - 1 || peer != peers[peers.Length - 1])
                    {
                        foreach (var diff in diffs)
                            Assert.That(peer.ApplyDiffBytes(DungeonSyncDataRules.SerializeDiff(diff), out _),
                                Is.EqualTo(DungeonSyncApplyStatus.Applied));
                    }
                    Assert.That(peer.GetLastKnownStateHash(id, room), Is.EqualTo(state.StateHash));
                }
                diffs.Clear();
                if (time != trigger) continue;
                for (int p = 0; p < players; p++)
                {
                    var hit = new DungeonHitEventKey(boss.HazardId, "player_" + p, 0, time);
                    Assert.That(host.TryAcceptHazardHit(id, room, hit), Is.True);
                    Assert.That(host.TryAcceptHazardHit(id, room, hit), Is.False);
                }
            }
        }

        [UnityTest]
        public IEnumerator PreBattle_RandomPreDungeonBoss_checkpoint_reload_keeps_route_open_and_enforces_save_boundaries()
        {
            Assert.That(SaveCheckpointPolicy.CanSaveCheckpoint(SaveWorldKind.LobbyPlanet, SaveCheckpointKind.OverworldAuto, insideDungeon: true), Is.False);
            Assert.That(SaveCheckpointPolicy.CanSaveCheckpoint(SaveWorldKind.CradlePlanet, SaveCheckpointKind.OverworldAuto, insideDungeon: true), Is.False);
            Assert.That(SaveCheckpointPolicy.CanSaveCheckpoint(SaveWorldKind.RandomPlanet, SaveCheckpointKind.RandomPreDungeonBoss, insideDungeon: true), Is.True);

            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var copy = LoadCopy();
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

        private (RunSession Session, ulong Seed, PlanetSize Size) CreateRoomDungeonSession(
            string name,
            string planetId = "mineral_planet",
            string terrainId = null,
            ulong? fixedSeed = null)
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var copy = LoadCopy();
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            CombatBalance balance = CombatBalance.FromJson(balanceJson);
            Progression progression = Progression.FromJson(balanceJson);

            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef planet = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c)
                {
                    (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                }
                else if (d is PlanetTypeDef t && t.Id == planetId)
                {
                    planet = t;
                }
            }

            Assert.That(planet, Is.Not.Null, planetId);
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            const CreatureStage stage = CreatureStage.Adolescent;
            PlanetSize size = BossDraw.SizeFor(stage);
            float radius = DemoGame.RadiusFor(size);

            ulong chosenSeed = 0UL;
            if (fixedSeed.HasValue)
            {
                chosenSeed = fixedSeed.Value;
            }
            else
            {
                for (ulong seed = 11UL; seed < 256UL; seed++)
                {
                    var elements = PlanetElementDraw.Draw(seed, size, planet.ElementBias);
                    if (DungeonEntrance.TryDraw(seed, size, elements, out AdvancedTerrainSpec entry) &&
                        entry.Form == AdvancedDungeonForm.Rooms &&
                        (terrainId == null || entry.Id == terrainId))
                    {
                        chosenSeed = seed;
                        break;
                    }
                }
            }

            Assert.That(chosenSeed, Is.GreaterThan(0UL), $"expected room-dungeon seed for {planetId}/{terrainId}");
            var session = new GameObject(name).AddComponent<RunSession>();
            _live.Add(session.gameObject);
            session.Configure(
                copy,
                balance,
                Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = planet,
                    Seed = chosenSeed,
                    Radius = radius,
                    IsLobbyPlanet = false,
                    BossStage = stage,
                    Party = party,
                    PartyIds = Enumerable.Range(1, party.Count).ToList(),
                    PartyExp = Enumerable.Repeat(progression.XpThreshold(60), party.Count).ToList(),
                    Progression = progression,
                    Materials = MaterialDrops.FromJson(balanceJson),
                },
                wild,
                _ => { },
                Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                null,
                null);
            Assert.That(session.HasTrialForTests, Is.True);
            return (session, chosenSeed, size);
        }

        [UnityTest]
        public IEnumerator Remote_client_RunSession_renders_host_synced_warning_target_refuge_and_clears_on_expiry()
        {
            var (host, seed, _) = CreateRoomDungeonSession("RunWarnHost");
            yield return WaitUntil(() => host.StartedForTests, 60f, "host landing");
            host.SuspendCameraForTests();
            host.PlaceOnCurrentGroundForTests(host.TrialMasterDirectionForTests);
            yield return null;
            Assert.That(host.InteractTrialForTests(), Is.True);
            yield return WaitUntil(() => !host.TrialTransitPendingForTests, 30f, "host entered interior");

            int port = host.StartListenServerForTests(RoomGameMode.CoOp);
            Assert.That(port, Is.GreaterThan(0));

            var (client, _, _) = CreateRoomDungeonSession("RunWarnClient", fixedSeed: seed);
            yield return WaitUntil(() => client.StartedForTests, 60f, "client landing");
            client.SuspendCameraForTests();
            client.PlaceOnCurrentGroundForTests(client.TrialMasterDirectionForTests);
            yield return null;
            Assert.That(client.InteractTrialForTests(), Is.True);
            yield return WaitUntil(() => !client.TrialTransitPendingForTests, 30f, "client entered interior");

            try
            {
                Assert.That(client.ConnectClientForTests("127.0.0.1", port, "RemoteP2", out string err), Is.True, err);
                yield return WaitUntil(() =>
                    client.NetClientForTests != null &&
                    client.NetClientForTests.HandshakeCompleted &&
                    client.NetClientForTests.Handshake.Accepted &&
                    client.DungeonSyncClientForTests != null &&
                    client.DungeonSyncClientForTests.GetLastKnownSequence(client.TrialTerrainForTests, "dungeon_main") >= 0L,
                    10f, "client dungeon sync handshake");

                RoomDungeonGeometry g = host.TrialGeometryForTests;
                int room = g.Dungeon.GuardRoom;
                float3 targetDir = math.normalize(g.RoomCenter(room) + PlanetFrame.FromUp(g.RoomCenter(room)).East * (1.2f / host.RadiusForTests));
                float3 expectedWorld = host.DirectionForTests(targetDir * host.RadiusForTests) * (host.RadiusForTests + host.GroundAltitudeForTests(targetDir) + 0.06f);
                host.PlaceOnCurrentGroundForTests(targetDir);
                client.PlaceOnCurrentGroundForTests(targetDir);
                host.WarnDungeonRoomForTests(room, targetDir, leadMs: 1500, durationMs: 2000);

                // Verify late-join clock offset: client clock may lag or lead host clock.
                client.AdvanceNowMsForTests(200L);
                yield return WaitUntil(() =>
                {
                    client.SyncViewsForTests();
                    return client.WindupTelegraphsForTests.Any(t => t.Terrain);
                }, 5f, "remote warning rendered");

                var telegraphs = client.WindupTelegraphsForTests.Where(t => t.Terrain).ToList();
                var primary = telegraphs.OrderByDescending(t => t.RadiusM).First();
                Assert.That(math.distance(primary.Center, expectedWorld), Is.LessThan(0.02f),
                    "remote warning ring world position must match host target");
                Assert.That(primary.RadiusM, Is.EqualTo(Encounter.DungeonPulseRadius).Within(0.02f));
                Assert.That(primary.Safe, Is.False);

                // Advance host past expiry and verify client clears warning cleanly.
                host.AdvanceNowMsForTests(4000L);
                yield return WaitUntil(() =>
                {
                    host.StepCombatForTests();
                    return host.DungeonSyncHostForTests.TryGetSnapshot(host.TrialTerrainForTests, "dungeon_main", out var hs) &&
                           hs.Warnings.Count == 0;
                }, 5f, "host warning expired");

                yield return WaitUntil(() =>
                {
                    client.SyncViewsForTests();
                    return client.DungeonSyncClientForTests.TryGetSnapshot(client.TrialTerrainForTests, "dungeon_main", out var cs) &&
                           cs.Warnings.Count == 0 &&
                           !client.WindupTelegraphsForTests.Any(t => t.Terrain);
                }, 5f, "client warning cleared");
            }
            finally
            {
                client.DisposeMultiplayerForTests();
                host.DisposeMultiplayerForTests();
            }
        }

        [UnityTest]
        public IEnumerator Coop_two_to_four_players_clear_all_ten_dungeons_with_synced_warning_targets_and_boss_defeat()
        {
            var affixes = LoadCopy().GenericAffixIds;
            var pool = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset").All.OfType<CreatureDef>()
                .Where(c => !c.LineId.StartsWith("starter_")).ToList();

            foreach (AdvancedTerrainSpec spec in AdvancedTerrains.All)
            {
                const ulong seed = 424242UL;
                PlanetSize size = spec.MinSize;
                RoomDungeon grid = spec.Form == AdvancedDungeonForm.SurfaceMaze
                    ? RoomDungeonPlanner.GenerateSurfaceMaze(seed, spec.Id, size, affixes, 0f)
                    : RoomDungeonPlanner.Generate(seed, spec.Id, size, affixes);
                var map = RoomDungeonGeometry.Build(grid, DemoGame.RadiusFor(size), new float3(0, 1, 0));
                Assert.That(TrialPlanner.TryPlan(seed, spec.Id, size, pool, LobbyPlanet.BossLevelForSize(size), out var plan),
                    Is.True, spec.Id);

                foreach (int playerCount in new[] { 2, 3, 4 })
                {
                    var go = new GameObject($"HeadlessCoop_{spec.Id}_{playerCount}P");
                    _live.Add(go);
                    HeadlessServerBootstrap server = go.AddComponent<HeadlessServerBootstrap>();
                    var cfg = new HeadlessServerConfig($"Coop_{spec.Id}", 0, 0, RoomGameMode.CoOp, "mineral_planet", seed, 4);
                    server.StartServer(cfg, "demo-v1");
                    RunSession.RegisterDungeonRoom(server.DungeonSyncHost, grid, 0L, 0L,
                        System.Array.Empty<DungeonDestructibleState>(), arenaOpen: false, outerOpen: true);

                    var setups = Enumerable.Range(1, playerCount)
                        .Select(p => new CoopParticipantSetup(p, 220, 48, 15))
                        .ToList();
                    var battle = new CoopBattleAuthority(seed, bossMaxHp: 460, bossDefense: 8, setups, commandCooldownTicks: 1);
                    server.Host.AttachCoopBattle(battle);

                    var clients = new NetRoomClient[playerCount];
                    var replicas = new AuthoritativeDungeonSyncClient[playerCount];
                    try
                    {
                        for (int i = 0; i < playerCount; i++)
                        {
                            var req = new HandshakeRequest("P" + (i + 1), NetRoomInfo.CurrentProtocolVersion,
                                RunPlanner.GeneratorVersion, "demo-v1");
                            Assert.That(NetRoomClient.TryConnect("127.0.0.1", server.Host.BoundPort, req,
                                out clients[i], out string err), Is.True, err);
                            replicas[i] = new AuthoritativeDungeonSyncClient(seed, RoomDungeonPlanner.GeneratorVersion);
                            var rep = replicas[i];
                            clients[i].DungeonSnapshotReceived += (s, r) => rep.ApplyFullSnapshot(s, r);
                            clients[i].DungeonDiffReceived += d => rep.ApplyDiff(d);
                        }

                        yield return WaitUntil(() =>
                        {
                            foreach (var c in clients) c.Poll();
                            return clients.All(c => c.HandshakeCompleted && c.Handshake.Accepted);
                        }, 5f, $"{spec.Id} {playerCount}P handshake");

                        for (int i = 0; i < playerCount; i++)
                        {
                            Assert.That(clients[i].SendDungeonSyncRequest(spec.Id, "dungeon_main", -1L, string.Empty), Is.True);
                        }

                        yield return WaitUntil(() =>
                        {
                            foreach (var c in clients) c.Poll();
                            return replicas.All(r => r.GetLastKnownSequence(spec.Id, "dungeon_main") >= 0L);
                        }, 5f, $"{spec.Id} {playerCount}P initial sync");

                        // Remote warning in guard room and boss room.
                        foreach (int room in new[] { grid.GuardRoom, grid.BossRoom })
                        {
                            float3 dir = map.RoomCenter(room);
                            var warn = new DungeonHazardWarningState(
                                $"hazard_{spec.Id}_r{room}",
                                room,
                                (int)math.round(dir.x * 1_000_000f),
                                (int)math.round(dir.y * 1_000_000f),
                                (int)math.round(dir.z * 1_000_000f),
                                (int)math.round(Encounter.DungeonPulseRadius * 1000f),
                                1500,
                                server.DungeonSyncHost.CurrentServerTimeMs + 1500L,
                                server.DungeonSyncHost.CurrentServerTimeMs + 3500L,
                                false,
                                spec.Id == "deep_sea" ? 1 : 0,
                                hasRefuge: true,
                                0, 1_000_000, 0,
                                server.DungeonSyncHost.CurrentServerTick);
                            Assert.That(server.DungeonSyncHost.TryUpsertHazardWarning(
                                spec.Id, "dungeon_main", warn, out DungeonSyncDiff wd, out _),
                                Is.EqualTo(DungeonSyncApplyStatus.Applied));
                            server.Host.BroadcastDungeonDiff(wd);

                            for (int p = 1; p <= playerCount; p++)
                            {
                                var hit = new DungeonHitEventKey(warn.HazardId, "player_" + p, 0, 100L + room);
                                Assert.That(server.DungeonSyncHost.TryAcceptHazardHit(spec.Id, "dungeon_main", hit), Is.True);
                                Assert.That(server.DungeonSyncHost.TryAcceptHazardHit(spec.Id, "dungeon_main", hit), Is.False);
                            }
                        }

                        // Defeat guard -> unseal arena.
                        Assert.That(server.DungeonSyncHost.TrySetSwitchState(
                            spec.Id, "dungeon_main", "arena_seal", true, true, out DungeonSyncDiff gd, out _),
                            Is.EqualTo(DungeonSyncApplyStatus.Applied));
                        server.Host.BroadcastDungeonDiff(gd);
                        Assert.That(map.TryRoute(grid.EntranceRoom, grid.BossRoom, arenaSealed: false, null, out _), Is.True, spec.Id);

                        // Full co-op boss fight over TCP.
                        int seq = 0;
                        int guard = 0;
                        while (battle.IsActive && guard++ < 40)
                        {
                            for (int i = 0; i < playerCount && battle.IsActive; i++)
                            {
                                int tick = battle.CurrentServerTick + 2;
                                var kind = i == 0 && guard == 1 ? CoopCommandKind.Skill : CoopCommandKind.Attack;
                                Assert.That(clients[i].SendCoopCommand(new CoopCombatCommand(
                                    ++seq, clients[i].Handshake.AssignedPeerId, -1, kind, tick, seq, 65)), Is.True);
                                yield return WaitUntil(() =>
                                {
                                    foreach (var c in clients) c.Poll();
                                    return battle.CurrentServerTick >= tick || battle.IsVictory;
                                }, 5f, $"{spec.Id} {playerCount}P coop turn");
                            }
                        }

                        Assert.That(battle.IsVictory, Is.True, $"{spec.Id} {playerCount}P boss defeated");
                        Assert.That(server.DungeonSyncHost.TrySetSwitchState(
                            spec.Id, "dungeon_main", "boss_cleared", true, true, out DungeonSyncDiff cd, out _),
                            Is.EqualTo(DungeonSyncApplyStatus.Applied));
                        server.Host.BroadcastDungeonDiff(cd);

                        yield return WaitUntil(() =>
                        {
                            foreach (var c in clients) c.Poll();
                            return replicas.All(r =>
                                r.TryGetSnapshot(spec.Id, "dungeon_main", out DungeonSyncSnapshot s) &&
                                s.Warnings.Count == 2 &&
                                s.Switches.Any(sw => sw.SwitchId == "arena_seal" && sw.IsActivated) &&
                                s.Switches.Any(sw => sw.SwitchId == "boss_cleared" && sw.IsActivated)) &&
                                clients.All(c => c.LastCoopSnapshot != null && c.LastCoopSnapshot.IsVictory);
                        }, 5f, $"{spec.Id} {playerCount}P clear converged");

                        Assert.That(map.TryRoute(grid.BossRoom, grid.EntranceRoom, arenaSealed: false, null, out _), Is.True, spec.Id);
                        var rewards = battle.DistributeRewards(new CoopRewardPool(800, 400, 4, 0.25f));
                        Assert.That(rewards.Sum(r => r.Exp), Is.EqualTo(800));
                        Assert.That(rewards.Sum(r => r.Currency), Is.EqualTo(400));
                        Assert.That(rewards.Sum(r => r.BonusItems), Is.EqualTo(4));
                    }
                    finally
                    {
                        foreach (var c in clients) c?.Dispose();
                        Object.Destroy(go);
                    }
                    yield return null;
                }
            }
        }

        [UnityTest]
        public IEnumerator ListenServer_RunSession_syncs_remote_warning_target_and_coop_boss_clear()
        {
            var (host, seed, _) = CreateRoomDungeonSession("RunListen4P");
            yield return WaitUntil(() => host.StartedForTests, 60f, "host landing");
            host.SuspendCameraForTests();
            host.PlaceOnCurrentGroundForTests(host.TrialMasterDirectionForTests);
            yield return null;
            Assert.That(host.InteractTrialForTests(), Is.True);
            yield return WaitUntil(() => !host.TrialTransitPendingForTests, 30f, "host entered interior");

            int port = host.StartListenServerForTests(RoomGameMode.CoOp);
            var clients = new NetRoomClient[3];
            var replicas = new AuthoritativeDungeonSyncClient[3];
            string dId = host.TrialTerrainForTests;
            try
            {
                for (int i = 0; i < 3; i++)
                {
                    var req = new HandshakeRequest("Remote" + (i + 2), NetRoomInfo.CurrentProtocolVersion,
                        RunPlanner.GeneratorVersion, "demo-v1");
                    Assert.That(NetRoomClient.TryConnect("127.0.0.1", port, req, out clients[i], out string err), Is.True, err);
                    replicas[i] = new AuthoritativeDungeonSyncClient(seed, RoomDungeonPlanner.GeneratorVersion);
                    var rep = replicas[i];
                    clients[i].DungeonSnapshotReceived += (s, r) => rep.ApplyFullSnapshot(s, r);
                    clients[i].DungeonDiffReceived += d => rep.ApplyDiff(d);
                }

                yield return WaitUntil(() =>
                {
                    foreach (var c in clients) c.Poll();
                    return clients.All(c => c.HandshakeCompleted && c.Handshake.Accepted) &&
                           host.NetHostForTests.Peers.Count == 4;
                }, 5f, "4P listen server handshake");

                for (int i = 0; i < 3; i++)
                {
                    Assert.That(clients[i].SendDungeonSyncRequest(dId, "dungeon_main", -1L, string.Empty), Is.True);
                }

                yield return WaitUntil(() =>
                {
                    foreach (var c in clients) c.Poll();
                    return replicas.All(r => r.GetLastKnownSequence(dId, "dungeon_main") >= 0L);
                }, 5f, "4P initial sync");

                // Warning targets remote peer standing in guard room.
                RoomDungeonGeometry g = host.TrialGeometryForTests;
                float3 guardDir = g.RoomCenter(g.Dungeon.GuardRoom);
                float3 guardWorld = guardDir * host.RadiusForTests;
                Assert.That(clients[0].SendPeerPose(new NetPeerPoseSnapshot(
                    clients[0].Handshake.AssignedPeerId,
                    (int)math.round(guardWorld.x * 1000f),
                    (int)math.round(guardWorld.y * 1000f),
                    (int)math.round(guardWorld.z * 1000f),
                    0, 0, 100, 100, 0, 1)), Is.True);
                yield return WaitUntil(() => host.NetHostForTests.RemotePoses.ContainsKey(clients[0].Handshake.AssignedPeerId),
                    5f, "peer pose arrived");

                host.WarnDungeonRoomForTests(g.Dungeon.GuardRoom, guardDir);
                yield return WaitUntil(() =>
                {
                    foreach (var c in clients) c.Poll();
                    return replicas.All(r =>
                        r.TryGetSnapshot(dId, "dungeon_main", out DungeonSyncSnapshot s) && s.Warnings.Count == 1);
                }, 5f, "warning synced to 3 remotes");

                // Clear guard and enter boss arena so RunSession starts live CoopBattleAuthority.
                Assert.That(host.TrialProgressForTests.OnGuardDefeated(), Is.True);
                host.PlaceOnCurrentGroundForTests(g.RoomCenter(g.Dungeon.BossRoom));
                yield return WaitUntil(() => host.NetCoopBattleForTests != null, 15f, "live coop boss authority started");

                var battle = host.NetCoopBattleForTests;
                int seq = 0;
                int guard = 0;
                while (battle.IsActive && guard++ < 80)
                {
                    for (int i = 0; i < 3 && battle.IsActive; i++)
                    {
                        int tick = battle.CurrentServerTick + 2;
                        Assert.That(clients[i].SendCoopCommand(new CoopCombatCommand(
                            ++seq, clients[i].Handshake.AssignedPeerId, -1, CoopCommandKind.Skill, tick, seq, 250)), Is.True);
                        yield return WaitUntil(() =>
                        {
                            foreach (var c in clients) c.Poll();
                            return battle.CurrentServerTick >= tick || battle.IsVictory;
                        }, 5f, "live coop boss turn");
                    }
                }

                Assert.That(battle.IsVictory, Is.True);
                yield return WaitUntil(() =>
                {
                    foreach (var c in clients) c.Poll();
                    return host.TrialStepForTests == TrialStep.Won &&
                           replicas.All(r =>
                               r.TryGetSnapshot(dId, "dungeon_main", out DungeonSyncSnapshot s) &&
                               s.Switches.Any(sw => sw.SwitchId == "boss_cleared" && sw.IsActivated));
                }, 10f, "4P trial won and boss_cleared synced");
            }
            finally
            {
                foreach (var c in clients) c?.Dispose();
                host.DisposeMultiplayerForTests();
            }
        }
    }
}
#endif
