using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.Net;
using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    internal enum SpaceStage { Outside, HighAltitude, RotatingCabin, Orbit, Arena }

    internal static class SpaceRoute
    {
        // Room indices follow generation order. Branches at equal travel distance share a stage.
        internal static SpaceStage[] Build(RoomDungeon dungeon)
        {
            int count = dungeon.Rooms.Count;
            var depth = new int[count];
            Array.Fill(depth, -1);
            var queue = new Queue<int>();
            depth[dungeon.EntranceRoom] = 0;
            queue.Enqueue(dungeon.EntranceRoom);
            while (queue.Count > 0)
            {
                int room = queue.Dequeue();
                for (int side = RoomDungeon.North; side <= RoomDungeon.West; side <<= 1)
                {
                    int next = dungeon.Neighbour(room, side);
                    if (next < 0 || depth[next] >= 0) continue;
                    depth[next] = depth[room] + 1;
                    queue.Enqueue(next);
                }
            }

            int span = Math.Max(1, depth[dungeon.GuardRoom]);
            var stages = new SpaceStage[count];
            for (int i = 0; i < count; i++)
            {
                stages[i] = i == dungeon.BossRoom ? SpaceStage.Arena :
                    depth[i] * 3 < span ? SpaceStage.HighAltitude :
                    depth[i] * 3 < span * 2 ? SpaceStage.RotatingCabin : SpaceStage.Orbit;
            }
            return stages;
        }
    }

    public sealed partial class RunSession
    {
        private const string DungeonSyncRoomId = "dungeon_main";
        private const string PreDungeonCheckpointId = "pre_dungeon";
        private const string PreBossCheckpointId = "pre_boss";
        private const string DungeonPropPrefix = "dprop_";
        private const string ArenaSealSwitchId = "arena_seal";
        private const string OuterSealSwitchId = "outer_seal";
        private const string TrialGateRelaySwitchId = "trial_gate_relay";
        private const string BossClearedSwitchId = "boss_cleared";
        private const float MicroScale = 1_000_000f;

        private AuthoritativeDungeonSyncHost _dungeonSyncHost;
        private AuthoritativeDungeonSyncClient _dungeonSyncClient;
        private readonly List<DungeonSyncDiff> _dungeonSyncDiffScratch = new List<DungeonSyncDiff>(8);
        private readonly List<(int PeerId, float3 Dir)> _warningTargetCandidates = new List<(int, float3)>(4);
        private readonly Dictionary<int, long> _remoteRoomLastWarningMs = new Dictionary<int, long>(4);
        private bool _dungeonSyncClientHooked;
        private bool _dungeonSyncRequestedForCurrentTrial;
        private bool _applyingDungeonSync;
        private long _dungeonSyncClientAnchorLocalMs;
        private bool _hasPublishedDungeonWarning;
        private DungeonHazardWarningState _lastPublishedDungeonWarning;
        private string _lastRemoteDepthCueHazardId;
        private long _lastRemoteDepthCueTriggerMs = -1L;
        private int _coopBossUnitId = -1;
        private int _coopLastSyncedBossHp;
        private int _coopLastSynergyTick = -1;

        private void EnsureLocalDungeonSyncHost()
        {
            if (_dungeonSyncHost == null)
            {
                _dungeonSyncHost = new AuthoritativeDungeonSyncHost(
                    _setup.Seed,
                    RoomDungeonPlanner.GeneratorVersion,
                    initialServerTick: _netTickCounter,
                    initialServerTimeMs: Math.Max(0L, _nowMs));
            }

            if (_netHost != null && _netHost.DungeonSyncHost != _dungeonSyncHost)
            {
                _netHost.AttachDungeonSyncHost(_dungeonSyncHost);
            }
        }

        private void RegisterActiveTrialDungeonSync()
        {
            if (_trial == null || _trial.Geometry == null)
            {
                return;
            }

            EnsureLocalDungeonSyncHost();
            string dungeonId = _trial.Spec.Id;
            if (_dungeonSyncHost.TryGetSnapshot(dungeonId, DungeonSyncRoomId, out _))
            {
                return;
            }

            long tick = Math.Max(_netTickCounter, _dungeonSyncHost.CurrentServerTick);
            long timeMs = Math.Max(Math.Max(0L, _nowMs), _dungeonSyncHost.CurrentServerTimeMs);

            var destructibles = new List<DungeonDestructibleState>(_trial.Props != null ? _trial.Props.Count : 0);
            if (_trial.Props != null)
            {
                for (int i = 0; i < _trial.Props.Count; i++)
                {
                    bool destroyed = _worldObjects != null && _worldObjects.IsPropDestroyed(i);
                    destructibles.Add(new DungeonDestructibleState(
                        DungeonPropPrefix + i,
                        isDestroyed: destroyed,
                        isPermanentBlocker: false,
                        replacesWithOpenPassage: false,
                        destroyedAtTick: destroyed ? tick : -1L));
                }
            }

            RegisterDungeonRoom(_dungeonSyncHost, _trial.Geometry.Dungeon, tick, timeMs, destructibles,
                !_trial.Progress.ArenaSealed, _trial.Progress.Step != TrialStep.NotStarted && CanEnterTrialDungeon(_trial));
        }

        internal static void RegisterDungeonRoom(AuthoritativeDungeonSyncHost host, RoomDungeon grid, long tick,
            long timeMs, IReadOnlyList<DungeonDestructibleState> destructibles, bool arenaOpen, bool outerOpen)
        {
            string dungeonId = grid.TerrainId;
            var hazards = new List<DungeonHazardTimerState>(grid.Rooms.Count);
            const int idleMs = 4000;
            const int telegraphMs = 1500;
            const int triggerMs = 2000;
            const int recoverMs = 2500;
            long totalCycleMs = idleMs + telegraphMs + triggerMs + recoverMs;
            for (int r = 0; r < grid.Rooms.Count; r++)
            {
                if (grid.Rooms[r].Role == DungeonRoomRole.Entrance)
                {
                    continue;
                }

                var rng = new Pcg32(host.PlanetSeed, (ulong)r);
                int offsetMs = (int)rng.NextUInt((uint)totalCycleMs);
                var baseTimer = new DungeonHazardTimerState(
                    "hazard_" + dungeonId + "_r" + r,
                    DungeonHazardPhase.Idle,
                    idleMs,
                    telegraphMs,
                    triggerMs,
                    recoverMs,
                    idleMs,
                    deferCount: 0,
                    lastUpdatedTick: tick);
                hazards.Add(DungeonSyncDataRules.ReconcileHazardTimer(baseTimer, offsetMs, tick));
            }

            var switches = new[]
            {
                new DungeonSwitchState(ArenaSealSwitchId, arenaOpen, true, arenaOpen ? tick : -1L),
                new DungeonSwitchState(OuterSealSwitchId, outerOpen, true, outerOpen ? tick : -1L),
                new DungeonSwitchState(TrialGateRelaySwitchId, outerOpen, true, outerOpen ? tick : -1L),
                new DungeonSwitchState(BossClearedSwitchId, false, true, -1L),
            };

            var edges = new List<DungeonRouteEdge>(grid.Rooms.Count * 2 + 1);
            for (int r = 0; r < grid.Rooms.Count; r++)
            {
                string from = "room_" + r;
                for (int side = RoomDungeon.North; side <= RoomDungeon.West; side <<= 1)
                {
                    int nb = grid.Neighbour(r, side);
                    if (nb > r)
                    {
                        edges.Add(new DungeonRouteEdge(from, "room_" + nb, blockerElementId: null, bidirectional: true));
                    }
                }
            }

            string entryNode = "room_" + grid.EntranceRoom;
            string arenaNode = "room_" + grid.BossRoom;
            const string exitNode = "exit";
            edges.Add(new DungeonRouteEdge(entryNode, exitNode, blockerElementId: null, bidirectional: true));

            var snapshot = new DungeonSyncSnapshot(
                DungeonSyncDataRules.CodecVersion,
                RoomDungeonPlanner.GeneratorVersion,
                host.PlanetSeed,
                dungeonId,
                DungeonSyncRoomId,
                serverTick: tick,
                sequence: 0L,
                serverTimeMs: timeMs,
                destructibles: destructibles,
                hazards: hazards,
                switches: switches);

            host.RegisterRoom(snapshot, entryNode, arenaNode, exitNode, edges);
            host.CapturePreBattleCheckpoint(PreDungeonCheckpointId, dungeonId, DungeonSyncRoomId);
        }

        private string _pulseTerrain;
        private string _pulseId;
        private int _pulseRoom = -1;
        private long _lastWarningMs = -1;

        private RoomDungeon _spaceDungeon;
        private SpaceStage[] _spaceRoute;
        private SpaceStage _spaceStage;
        private bool _arenaDriftWarning;
        private bool _cabinVacuum;
        private bool _leaking;
        private float3? _recoveryAnchor;
        private bool InVacuum => _cabinVacuum || _spaceStage == SpaceStage.Orbit || _spaceStage == SpaceStage.Arena;

        private int UpdateSpaceMotion(float3 dir)
        {
            var geometry = TrialInside && _trial.Spec.Id == "space" ? _trial.Geometry : null;
            int room = geometry?.RoomAt(dir) ?? -1;
            if (room < 0 && _spaceStage == SpaceStage.Outside) return 0;
            if (geometry != null && _spaceDungeon != geometry.Dungeon)
            {
                _spaceDungeon = geometry.Dungeon;
                _spaceRoute = SpaceRoute.Build(_spaceDungeon);
            }

            SpaceStage previous = _spaceStage;
            _spaceStage = room < 0 ? SpaceStage.Outside : _spaceRoute[room];
            bool cabin = _spaceStage == SpaceStage.RotatingCabin;
            float radius = room < 0 ? 0f : math.distance(dir, geometry.RoomCenter(room)) * _rig.Config.Radius;
            float gravity = _spaceStage == SpaceStage.RotatingCabin
                ? SpaceEnvironmentStateMachine.ComputeApparentGravityMmPerSec2(1000, (int)(radius * 100f)) * 0.001f : -1f;
            bool drift = _spaceStage == SpaceStage.Orbit;
            bool warning = false;
            bool breach = false;
            if ((cabin || _spaceStage == SpaceStage.Arena) && TryRoomTimer(room, out var timer))
            {
                warning = timer.Phase == DungeonHazardPhase.Telegraph;
                breach = cabin && timer.Phase == DungeonHazardPhase.Trigger;
                drift = !cabin && timer.Phase == DungeonHazardPhase.Trigger;
                if (!cabin && _encounter.SupportLostAt >= 0)
                {
                    long elapsed = _nowMs - _encounter.SupportLostAt;
                    warning = elapsed < timer.TelegraphDurationMs;
                    drift = !warning;
                }
            }
            var air = _encounter.SetSpaceRoom(_spaceStage == SpaceStage.HighAltitude ? -1 : room, cabin, drift, breach);
            bool wasVacuum = _cabinVacuum;
            _cabinVacuum = air?.IsVacuum == true;
            bool leaking = air?.OutwardThrustPermille > 0;
            if (leaking && !_leaking) Toast("破艙失壓｜逆向移動，避開破口");
            if (_cabinVacuum && !wasVacuum) Toast("壓差消失｜艙內真空");
            _leaking = leaking;
            if (_dungeonAudio != null) _dungeonAudio.InVacuum = InVacuum;
            _recoveryAnchor = null;
            if (drift)
            {
                for (int k = 0; k < 8; k++)
                {
                    float3 anchor = geometry.SpawnPoint(room, k);
                    if (_surface.IsBlocked(anchor, Cosmimera.Combat.Encounter.PlayerBodyRadiusM)) continue;
                    _recoveryAnchor = anchor;
                    break;
                }
            }
            if (cabin && warning && !_cabinVacuum && !leaking && !_arenaDriftWarning) Toast("艙壁即將破裂｜遠離破口");
            if (!cabin && warning && !_arenaDriftWarning) Toast("支撐即將解除，蹲下抓附地面");
            else if (previous != _spaceStage && drift) Toast("軌道漂移｜反向推進減速，貼地蹲下抓附");
            else if (previous != _spaceStage && _spaceStage == SpaceStage.HighAltitude) Toast("高空平台｜中央上升流可起飛滑翔");
            _arenaDriftWarning = warning;
            _rig.Character.SetOrbitalMotion(drift, gravity);
            return _spaceStage == SpaceStage.HighAltitude && radius < _spaceDungeon.CellSizeM * 0.2f ? 1000 : 0;
        }

        private long EstimatedDungeonServerTimeMs(DungeonSyncSnapshot snapshot)
        {
            if (_netClient != null && _netHost == null)
            {
                return snapshot.ServerTimeMs + Math.Max(0L, _nowMs - _dungeonSyncClientAnchorLocalMs);
            }

            return Math.Max(snapshot.ServerTimeMs, Math.Max(0L, _nowMs));
        }

        private bool TryRoomTimer(int room, out DungeonHazardTimerState timer)
        {
            timer = default;
            DungeonSyncSnapshot snapshot;
            if (_netClient != null && _netHost == null)
            {
                if (_dungeonSyncClient == null ||
                    !_dungeonSyncClient.TryGetSnapshot(_trial.Spec.Id, DungeonSyncRoomId, out snapshot)) return false;
            }
            else if (_dungeonSyncHost == null ||
                !_dungeonSyncHost.TryGetSnapshot(_trial.Spec.Id, DungeonSyncRoomId, out snapshot)) return false;
            if (_pulseRoom != room || _pulseId == null || _pulseTerrain != _trial.Spec.Id)
            {
                _pulseRoom = room;
                _pulseTerrain = _trial.Spec.Id;
                _pulseId = "hazard_" + _pulseTerrain + "_r" + room;
            }
            long elapsedMs = _netClient != null && _netHost == null
                ? Math.Max(0L, _nowMs - _dungeonSyncClientAnchorLocalMs)
                : Math.Max(0L, _nowMs - snapshot.ServerTimeMs);
            for (int i = 0; i < snapshot.Hazards.Count; i++)
            {
                timer = snapshot.Hazards[i];
                if (timer.HazardId != _pulseId) continue;
                timer = DungeonSyncDataRules.ReconcileHazardTimer(timer, elapsedMs, snapshot.ServerTick);
                return true;
            }
            return false;
        }

        private void WarnActiveRoom(float3 player)
        {
            if (_trial == null || (!TrialInside && !_trial.Maze) || (_netClient != null && _netHost == null) ||
                _trial.Spec.Id == "space") return;
            float3 hostDir = _rig.Config.ToDirection(player);
            int hostRoom = _trial.Geometry.RoomAt(hostDir);
            PlanetSize size = _setup.IsLobbyPlanet ? _trial.Spec.MinSize : CurrentPlanetSize();
            if (hostRoom >= 0 && TryRoomTimer(hostRoom, out var timer) && timer.Phase == DungeonHazardPhase.Telegraph)
            {
                long start = _nowMs + timer.RemainingPhaseMs - timer.TelegraphDurationMs;
                // Never deal a partial warning to a late arrival or replay a warning on another room's diff.
                if (start > _lastWarningMs && _nowMs - start <= TickMs && start <= _nowMs)
                {
                    _lastWarningMs = start;
                    float3 targetDir = SelectWarningTargetForRoom(hostRoom, hostDir, start, timer.TotalCycleDurationMs);
                    _encounter.WarnDungeonRoom(hostRoom, targetDir, _nowMs, timer.TelegraphDurationMs,
                        timer.TriggerDurationMs, size);
                    if (_encounter.DungeonDepthCue != 0)
                        Toast(_encounter.DungeonDepthCue > 0 ? "↑ 上升流｜下潛或離開流區" : "↓ 下沉流｜上浮或離開流區");
                }
            }

            if (_netHost != null)
            {
                WarnRemoteOccupiedRooms(hostRoom);
            }
        }

        private float3 SelectWarningTargetForRoom(int room, float3 fallbackDir, long startMs, long totalCycleMs)
        {
            _warningTargetCandidates.Clear();
            _warningTargetCandidates.Add((1, fallbackDir));
            if (_netHost != null && _netHost.RemotePoses.Count > 0)
            {
                foreach (KeyValuePair<int, NetPeerPoseSnapshot> kv in _netHost.RemotePoses)
                {
                    if (!TryResolveRemotePeerDirection(kv.Value, out float3 peerDir)) continue;
                    if (_trial.Geometry.RoomAt(peerDir) == room)
                    {
                        _warningTargetCandidates.Add((kv.Key, peerDir));
                    }
                }
            }

            if (_warningTargetCandidates.Count > 1)
            {
                _warningTargetCandidates.Sort((a, b) => a.PeerId.CompareTo(b.PeerId));
            }

            long cycle = Math.Abs(startMs / Math.Max(1L, totalCycleMs) + room);
            float3 chosen = _warningTargetCandidates[(int)(cycle % _warningTargetCandidates.Count)].Dir;
            if (_trial.Spec.Id != "temple" && _surface.IsBlocked(chosen, Encounter.DungeonPulseRadius))
            {
                chosen = !_surface.IsBlocked(fallbackDir, Encounter.DungeonPulseRadius)
                    ? fallbackDir
                    : _trial.Geometry.RoomCenter(room);
            }

            return chosen;
        }

        private void WarnRemoteOccupiedRooms(int hostRoom)
        {
            if (_dungeonSyncHost == null || _netHost.RemotePoses.Count == 0) return;
            RoomDungeon grid = _trial.Geometry.Dungeon;
            string terrain = _trial.Spec.Id;
            bool arenaSealed = _trial.Maze ? _surface.MazeSealed : _trial.Progress.ArenaSealed;
            long serverNow = Math.Max(Math.Max(0L, _nowMs), _dungeonSyncHost.CurrentServerTimeMs);
            long tick = Math.Max(_netTickCounter, _dungeonSyncHost.CurrentServerTick);
            int radiusMm = Math.Max(1, (int)Math.Round(Encounter.DungeonPulseRadius * 1000f));

            foreach (KeyValuePair<int, NetPeerPoseSnapshot> kv in _netHost.RemotePoses)
            {
                if (!TryResolveRemotePeerDirection(kv.Value, out float3 peerDir)) continue;
                int room = _trial.Geometry.RoomAt(peerDir);
                if (room < 0 || room == hostRoom) continue;
                if (room == grid.EntranceRoom && !grid.IsCrater) continue;
                if (room == grid.BossRoom && arenaSealed) continue;
                if (!TryRoomTimer(room, out DungeonHazardTimerState timer) ||
                    timer.Phase != DungeonHazardPhase.Telegraph) continue;

                long triggerAt = serverNow + timer.RemainingPhaseMs;
                if (_remoteRoomLastWarningMs.TryGetValue(room, out long lastTrigger) && lastTrigger == triggerAt)
                    continue;
                _remoteRoomLastWarningMs[room] = triggerAt;

                float3 targetDir = terrain != "temple" && _surface.IsBlocked(peerDir, Encounter.DungeonPulseRadius)
                    ? _trial.Geometry.RoomCenter(room)
                    : peerDir;
                long endAt = triggerAt + Math.Max(0, timer.TriggerDurationMs);
                var warning = BuildWarningState(
                    timer.HazardId, room, targetDir, radiusMm,
                    Math.Max(1, timer.TelegraphDurationMs), triggerAt, endAt,
                    isSafe: false, depthCueSign: 0, refugeDir: null, tick);

                if (_dungeonSyncHost.TryUpsertHazardWarning(terrain, DungeonSyncRoomId, warning,
                        out DungeonSyncDiff diff, out _) == DungeonSyncApplyStatus.Applied && diff != null)
                {
                    _netHost.BroadcastDungeonDiff(diff);
                }
            }
        }

        private bool TryResolveRemotePeerDirection(in NetPeerPoseSnapshot pose, out float3 dir)
        {
            dir = default;
            if (_rig == null) return false;
            float3 world = new float3(pose.PosXMm * 0.001f, pose.PosYMm * 0.001f, pose.PosZMm * 0.001f);
            float3 delta = world - _rig.Config.Center;
            if (math.lengthsq(delta) < 1f) return false;
            dir = math.normalize(delta);
            return true;
        }

        private static DungeonHazardWarningState BuildWarningState(
            string hazardId,
            int roomIndex,
            float3 targetDir,
            int radiusMm,
            int leadMs,
            long triggerAtServerMs,
            long endAtServerMs,
            bool isSafe,
            int depthCueSign,
            float3? refugeDir,
            long tick)
        {
            QuantizeDirection(targetDir, out int tx, out int ty, out int tz);
            bool hasRefuge = refugeDir.HasValue && math.lengthsq(refugeDir.Value) > 1e-6f;
            int rx = 0, ry = 0, rz = 0;
            if (hasRefuge)
            {
                QuantizeDirection(refugeDir.Value, out rx, out ry, out rz);
            }

            return new DungeonHazardWarningState(
                hazardId,
                roomIndex,
                tx, ty, tz,
                Math.Max(1, radiusMm),
                Math.Max(1, leadMs),
                Math.Max(0L, triggerAtServerMs),
                Math.Max(Math.Max(0L, triggerAtServerMs), endAtServerMs),
                isSafe,
                Math.Clamp(depthCueSign, -1, 1),
                hasRefuge,
                rx, ry, rz,
                Math.Max(0L, tick));
        }

        private static void QuantizeDirection(float3 raw, out int x, out int y, out int z)
        {
            float3 u = math.normalize(raw);
            x = (int)math.round(u.x * MicroScale);
            y = (int)math.round(u.y * MicroScale);
            z = (int)math.round(u.z * MicroScale);
            if (x == 0 && y == 0 && z == 0)
            {
                y = (int)MicroScale;
            }
        }

        private static float3 DequantizeDirection(int x, int y, int z)
        {
            float3 v = new float3(x, y, z);
            return math.lengthsq(v) > 0f ? math.normalize(v) : new float3(0f, 1f, 0f);
        }

        private void SyncActiveDungeonWarningToHost()
        {
            if (_netClient != null && _netHost == null) return;
            if (_trial == null || _dungeonSyncHost == null)
            {
                ClearPublishedDungeonWarning();
                return;
            }

            if (_encounter != null && _encounter.TryGetActiveDungeonWarning(out Encounter.DungeonWarningSnapshot active))
            {
                string dungeonId = _trial.Spec.Id;
                string hazardId = "hazard_" + dungeonId + "_r" + active.Room;
                long clockOffset = Math.Max(0L, _dungeonSyncHost.CurrentServerTimeMs - Math.Max(0L, _nowMs));
                long tick = Math.Max(_netTickCounter, _dungeonSyncHost.CurrentServerTick);
                var nextState = BuildWarningState(
                    hazardId,
                    active.Room,
                    active.Direction,
                    Math.Max(1, (int)Math.Round(active.RadiusM * 1000f)),
                    Math.Max(1, active.LeadMs),
                    active.StartMs + clockOffset,
                    active.EndMs + clockOffset,
                    active.IsSafe,
                    active.DepthCueSign,
                    active.RefugeDirection,
                    tick);

                if (_hasPublishedDungeonWarning && _lastPublishedDungeonWarning.SemanticEquals(nextState))
                {
                    return;
                }

                if (_hasPublishedDungeonWarning &&
                    !string.Equals(_lastPublishedDungeonWarning.HazardId, nextState.HazardId, StringComparison.Ordinal))
                {
                    ClearPublishedDungeonWarning();
                }

                if (_dungeonSyncHost.TryUpsertHazardWarning(dungeonId, DungeonSyncRoomId, nextState,
                        out DungeonSyncDiff diff, out _) == DungeonSyncApplyStatus.Applied && diff != null)
                {
                    _netHost?.BroadcastDungeonDiff(diff);
                }

                _lastPublishedDungeonWarning = nextState;
                _hasPublishedDungeonWarning = true;
            }
            else
            {
                ClearPublishedDungeonWarning();
            }
        }

        private void ClearPublishedDungeonWarning()
        {
            if (!_hasPublishedDungeonWarning) return;
            if (_trial != null && _dungeonSyncHost != null)
            {
                if (_dungeonSyncHost.TryClearHazardWarning(_trial.Spec.Id, DungeonSyncRoomId,
                        _lastPublishedDungeonWarning.HazardId, out DungeonSyncDiff diff, out _) ==
                    DungeonSyncApplyStatus.Applied && diff != null)
                {
                    _netHost?.BroadcastDungeonDiff(diff);
                }
            }

            _hasPublishedDungeonWarning = false;
            _lastPublishedDungeonWarning = default;
        }

        private void AppendSyncedRemoteDungeonWarnings(List<CombatFeedback.WindupTelegraphSnapshot> buffer)
        {
            if (_trial == null || _dungeonSyncClient == null || _rig == null || _surface == null) return;
            if (!_dungeonSyncClient.TryGetSnapshot(_trial.Spec.Id, DungeonSyncRoomId, out DungeonSyncSnapshot snapshot)) return;
            if (snapshot.Warnings.Count == 0) return;

            long serverNow = EstimatedDungeonServerTimeMs(snapshot);
            for (int i = 0; i < snapshot.Warnings.Count; i++)
            {
                DungeonHazardWarningState w = snapshot.Warnings[i];
                if (serverNow >= w.EndAtServerTimeMs) continue;

                float3 targetDir = DequantizeDirection(w.TargetDirXMicro, w.TargetDirYMicro, w.TargetDirZMicro);
                float3 ground = _rig.Config.ToWorld(targetDir, _surface.GroundAltitude(targetDir));
                float radius = w.RadiusMm * 0.001f;
                float phase = math.saturate(1f - (w.TriggerAtServerTimeMs - serverNow) / (float)w.LeadDurationMs);
                buffer.Add(new CombatFeedback.WindupTelegraphSnapshot(
                    ground + targetDir * 0.06f, targetDir, radius, phase, true, true, w.IsSafe));

                if (!w.IsSafe && Math.Abs(radius - Encounter.DungeonPulseRadius) <= 0.02f &&
                    _trial.Spec.Id is "tower" or "laboratory")
                {
                    buffer.Add(new CombatFeedback.WindupTelegraphSnapshot(
                        ground + targetDir * 0.08f, targetDir, Encounter.DungeonPulseRadius * 0.5f, phase, false, terrain: true));
                }

                if (w.HasRefuge)
                {
                    float3 refugeDir = DequantizeDirection(w.RefugeDirXMicro, w.RefugeDirYMicro, w.RefugeDirZMicro);
                    float3 refugeGround = _rig.Config.ToWorld(refugeDir, _surface.GroundAltitude(refugeDir));
                    buffer.Add(new CombatFeedback.WindupTelegraphSnapshot(
                        refugeGround + refugeDir * 0.06f, refugeDir, 0.65f, 1f, false, terrain: true, safe: true));
                }

                if (w.DepthCueSign != 0 &&
                    (!string.Equals(_lastRemoteDepthCueHazardId, w.HazardId, StringComparison.Ordinal) ||
                     _lastRemoteDepthCueTriggerMs != w.TriggerAtServerTimeMs))
                {
                    _lastRemoteDepthCueHazardId = w.HazardId;
                    _lastRemoteDepthCueTriggerMs = w.TriggerAtServerTimeMs;
                    Toast(w.DepthCueSign > 0 ? "↑ 上升流｜下潛或離開流區" : "↓ 下沉流｜上浮或離開流區");
                }
            }
        }

        private void StartCoopDungeonBossAuthority(EncounterUnit bossUnit)
        {
            if (_netHost == null || bossUnit == null || _netHost.BuildRoomInfo().Mode != RoomGameMode.CoOp)
            {
                return;
            }

            var participants = new List<CoopParticipantSetup>(_netHost.Peers.Count);
            int maxHp = _vitals != null && _vitals.MaxHp > 0 ? _vitals.MaxHp : 200;
            int atk = Math.Max(20, bossUnit.Level + 15);
            int def = Math.Max(10, bossUnit.Level / 3 + 5);
            for (int i = 0; i < _netHost.Peers.Count; i++)
            {
                participants.Add(new CoopParticipantSetup(_netHost.Peers[i].PeerId, maxHp, atk, def));
            }

            if (participants.Count == 0)
            {
                return;
            }

            int activeCount = Math.Clamp(participants.Count, 1, CoopTuning.PartySizeCount);
            _encounter.SetCoopPlayerCount(activeCount);
            int baseBossMaxHp = Math.Max(1, bossUnit.Combatant.SoloMaxHp);
            CoopBattleRulesConfig rules = _balance != null
                ? CoopBattleRulesConfig.FromBalance(_balance)
                : CoopBattleRulesConfig.Default;

            _netCoopBattle = new CoopBattleAuthority(
                _setup.Seed,
                baseBossMaxHp,
                Math.Max(5, bossUnit.Level / 2),
                participants,
                rules,
                commandCooldownTicks: 1);
            _coopBossUnitId = bossUnit.Id;
            _coopLastSyncedBossHp = _netCoopBattle.BossHp;
            _coopLastSynergyTick = -1;
            _netHost.AttachCoopBattle(_netCoopBattle);
            _netHost.BroadcastCoopBattleState();
        }

        private void SyncCoopDungeonBossAuthority()
        {
            if (_netHost == null || _netCoopBattle == null || _coopBossUnitId < 0)
            {
                return;
            }

            if (_coopBossUnitId >= _encounter.Units.Count)
            {
                DetachCoopBossAuthority();
                return;
            }

            EncounterUnit bossUnit = _encounter.Units[_coopBossUnitId];
            int connectedCount = 0;
            for (int p = 0; p < _netHost.Peers.Count; p++)
            {
                NetPeerInfo peer = _netHost.Peers[p];
                if (peer.PeerId <= 0) continue;
                connectedCount++;
                if (!_netCoopBattle.HasParticipant(peer.PeerId))
                {
                    _netCoopBattle.TryAddParticipant(new CoopParticipantSetup(peer.PeerId, 1000, 100, 100));
                }
                else
                {
                    _netCoopBattle.SetParticipantConnected(peer.PeerId, true);
                }
            }
            int activePeers = Math.Clamp(connectedCount, 1, CoopTuning.PartySizeCount);
            if (_netCoopBattle.DynamicScalingEnabled && _netCoopBattle.ActivePlayerCount != activePeers)
            {
                _netCoopBattle.SetActivePlayerCount(activePeers);
                _encounter.SetCoopPlayerCount(activePeers);
                _coopLastSyncedBossHp = _netCoopBattle.BossHp;
                _netHost.BroadcastCoopBattleState();
                int pct = (_balance != null ? _balance.Coop : CoopTuning.Default).BossHpPermille(activePeers) / 10;
                Toast(_copy.Ui("ui.net.boss_scaled")
                    .Replace("{count}", activePeers.ToString())
                    .Replace("{pct}", pct.ToString()));
            }

            int delta = _coopLastSyncedBossHp - _netCoopBattle.BossHp;
            if (delta > 0 && !bossUnit.Combatant.IsFainted)
            {
                _encounter.ApplyAuthoritativeBossDamage(_coopBossUnitId, delta, _nowMs);
                _coopLastSyncedBossHp = _netCoopBattle.BossHp;
            }

            if (_netCoopBattle.HasSynergy && _netCoopBattle.LastSynergy.ServerTick > _coopLastSynergyTick)
            {
                CoopSynergyEvent syn = _netCoopBattle.LastSynergy;
                _coopLastSynergyTick = syn.ServerTick;
                Toast(_copy.Ui("ui.net.synergy_prompt")
                    .Replace("{primer}", syn.PrimerPeerId.ToString())
                    .Replace("{trigger}", syn.TriggerPeerId.ToString())
                    .Replace("{reaction}", syn.Reaction.ToString())
                    .Replace("{gain}", syn.OverloadGainPerPlayer.ToString()));
                if (_feedback != null && _rig != null)
                {
                    _feedback.ShowAilmentReaction(
                        bossUnit.Position, bossUnit.Forward, _rig.Config.ToDirection(bossUnit.Position),
                        bossUnit.BodyRadiusM, syn.Reaction, syn.BonusDamage);
                }

                if (syn.PrimerPeerId == 1 || syn.TriggerPeerId == 1)
                {
                    _encounter?.PlayerOverloadGauge.Add(syn.OverloadGainPerPlayer);
                }
            }

            if (_netCoopBattle.IsVictory)
            {
                if (_trial != null)
                {
                    foreach (int id in _trial.FinalUnits)
                    {
                        if (id >= 0 && id < _encounter.Units.Count && !_encounter.Units[id].Combatant.IsFainted)
                        {
                            _encounter.Units[id].Combatant.ApplyAuthoritativeDamage(
                                _encounter.Units[id].Combatant.Hp, _nowMs);
                        }
                    }
                }

                NotifyDungeonSwitchState(BossClearedSwitchId, true, true);
                DetachCoopBossAuthority();
            }
            else if (!_netCoopBattle.IsActive)
            {
                DetachCoopBossAuthority();
            }
        }

        private void DetachCoopBossAuthority()
        {
            _netCoopBattle = null;
            _coopBossUnitId = -1;
            _coopLastSyncedBossHp = 0;
            _coopLastSynergyTick = -1;
            _netHost?.AttachCoopBattle(null);
        }

        private void TickDungeonSync()
        {
            if (_dungeonSyncHost != null && (_netHost != null || _trial != null))
            {
                long targetTick = Math.Max(_netTickCounter, _dungeonSyncHost.CurrentServerTick);
                long targetTimeMs = Math.Max(Math.Max(0L, _nowMs), _dungeonSyncHost.CurrentServerTimeMs);
                _dungeonSyncDiffScratch.Clear();
                _dungeonSyncHost.AdvanceClock(targetTick, targetTimeMs, _dungeonSyncDiffScratch);
                if (_netHost != null)
                {
                    for (int i = 0; i < _dungeonSyncDiffScratch.Count; i++)
                    {
                        _netHost.BroadcastDungeonDiff(_dungeonSyncDiffScratch[i]);
                    }
                }
            }

            if (_netClient != null && _netClient.HandshakeCompleted && _netClient.Handshake.Accepted)
            {
                if (!_dungeonSyncClientHooked)
                {
                    _dungeonSyncClient = new AuthoritativeDungeonSyncClient(
                        _netClient.Handshake.PlanetSeed,
                        RoomDungeonPlanner.GeneratorVersion);
                    _netClient.DungeonSnapshotReceived += OnDungeonSnapshotReceived;
                    _netClient.DungeonDiffReceived += OnDungeonDiffReceived;
                    _dungeonSyncClientHooked = true;
                }

                if (_trial != null && !_dungeonSyncRequestedForCurrentTrial)
                {
                    string dId = _trial.Spec.Id;
                    _netClient.SendDungeonSyncRequest(
                        dId,
                        DungeonSyncRoomId,
                        _dungeonSyncClient.GetLastKnownSequence(dId, DungeonSyncRoomId),
                        _dungeonSyncClient.GetLastKnownStateHash(dId, DungeonSyncRoomId));
                    _dungeonSyncRequestedForCurrentTrial = true;
                }
            }
        }

        private void OnDungeonSnapshotReceived(DungeonSyncSnapshot snapshot, bool isReload)
        {
            if (_dungeonSyncClient == null || snapshot == null)
            {
                return;
            }

            if (_dungeonSyncClient.ApplyFullSnapshot(snapshot, isReload) == DungeonSyncApplyStatus.Applied)
            {
                _dungeonSyncClientAnchorLocalMs = Math.Max(0L, _nowMs);
                ApplySyncedDungeonStateToRuntime(snapshot, isReload);
            }
        }

        private void OnDungeonDiffReceived(DungeonSyncDiff diff)
        {
            if (_dungeonSyncClient == null || diff == null)
            {
                return;
            }

            DungeonSyncApplyStatus status = _dungeonSyncClient.ApplyDiff(diff);
            if (status == DungeonSyncApplyStatus.Applied &&
                _dungeonSyncClient.TryGetSnapshot(diff.DungeonId, diff.RoomId, out DungeonSyncSnapshot updated))
            {
                _dungeonSyncClientAnchorLocalMs = Math.Max(0L, _nowMs);
                ApplySyncedDungeonStateToRuntime(updated, isReload: false);
            }
            else if (status == DungeonSyncApplyStatus.SequenceGapRequiresResync ||
                     status == DungeonSyncApplyStatus.HashMismatchRolledBack)
            {
                _netClient?.SendDungeonSyncRequest(diff.DungeonId, diff.RoomId, -1L, string.Empty);
            }
        }

        private void NotifyDungeonPropDestroyed(long objectId)
        {
            if (_applyingDungeonSync || _trial == null || !WorldObjects.IsDungeonProp(objectId))
            {
                return;
            }

            string elementId = DungeonPropPrefix + (objectId - WorldObjects.DungeonPropIdBase);
            if (_netClient != null && _netHost == null)
            {
                _netClient.SendDungeonDestroyCommand(_trial.Spec.Id, DungeonSyncRoomId, elementId, false, false);
                return;
            }

            if (_dungeonSyncHost == null)
            {
                return;
            }

            if (_dungeonSyncHost.TrySetDestructibleState(
                    _trial.Spec.Id, DungeonSyncRoomId, elementId,
                    isDestroyed: true, isPermanentBlocker: false, replacesWithOpenPassage: false,
                    out DungeonSyncDiff diff, out _) == DungeonSyncApplyStatus.Applied &&
                diff != null)
            {
                _netHost?.BroadcastDungeonDiff(diff);
            }
        }

        private void NotifyDungeonSwitchState(string switchId, bool isActivated, bool isPowered = true)
        {
            if (_applyingDungeonSync || _trial == null || string.IsNullOrWhiteSpace(switchId))
            {
                return;
            }

            if (_netClient != null && _netHost == null)
            {
                _netClient.SendDungeonSwitchCommand(_trial.Spec.Id, DungeonSyncRoomId, switchId, isActivated, isPowered);
                return;
            }

            if (_dungeonSyncHost == null)
            {
                return;
            }

            if (_dungeonSyncHost.TrySetSwitchState(
                    _trial.Spec.Id, DungeonSyncRoomId, switchId, isActivated, isPowered,
                    out DungeonSyncDiff diff, out _) == DungeonSyncApplyStatus.Applied &&
                diff != null)
            {
                _netHost?.BroadcastDungeonDiff(diff);
            }
        }

        private void CaptureDungeonPreBattleCheckpoint(string checkpointId)
        {
            if (_trial == null || _dungeonSyncHost == null || string.IsNullOrWhiteSpace(checkpointId))
            {
                return;
            }

            if (!_dungeonSyncHost.TryGetSnapshot(_trial.Spec.Id, DungeonSyncRoomId, out _))
            {
                RegisterActiveTrialDungeonSync();
            }

            if (_dungeonSyncHost.TryGetSnapshot(_trial.Spec.Id, DungeonSyncRoomId, out _))
            {
                _dungeonSyncHost.CapturePreBattleCheckpoint(checkpointId, _trial.Spec.Id, DungeonSyncRoomId);
            }
        }

        private void RestoreDungeonPreBattleCheckpoint(string checkpointId)
        {
            if (_trial == null || _dungeonSyncHost == null || string.IsNullOrWhiteSpace(checkpointId))
            {
                return;
            }

            long reloadTick = Math.Max(_netTickCounter, _dungeonSyncHost.CurrentServerTick);
            long reloadTimeMs = Math.Max(Math.Max(0L, _nowMs), _dungeonSyncHost.CurrentServerTimeMs);
            DungeonSyncSnapshot restored;
            DungeonSyncApplyStatus status = _netHost != null
                ? _netHost.RestoreAndBroadcastDungeonCheckpoint(checkpointId, _trial.Spec.Id, DungeonSyncRoomId, reloadTick, reloadTimeMs, out restored)
                : _dungeonSyncHost.RestorePreBattleCheckpoint(checkpointId, _trial.Spec.Id, DungeonSyncRoomId, reloadTick, reloadTimeMs, out restored);

            if (status == DungeonSyncApplyStatus.Applied && restored != null)
            {
                ApplySyncedDungeonStateToRuntime(restored, isReload: true);
            }
        }

        private void ApplySyncedDungeonStateToRuntime(DungeonSyncSnapshot snapshot, bool isReload)
        {
            if (snapshot == null || _trial == null || !string.Equals(snapshot.DungeonId, _trial.Spec.Id, StringComparison.Ordinal))
            {
                return;
            }

            _applyingDungeonSync = true;
            try
            {
                for (int i = 0; i < snapshot.Destructibles.Count; i++)
                {
                    DungeonDestructibleState d = snapshot.Destructibles[i];
                    if (!d.ElementId.StartsWith(DungeonPropPrefix, StringComparison.Ordinal) ||
                        !int.TryParse(d.ElementId.Substring(DungeonPropPrefix.Length), out int propIdx) ||
                        propIdx < 0)
                    {
                        continue;
                    }

                    long objectId = WorldObjects.DungeonPropIdBase + propIdx;
                    if (d.IsDestroyed)
                    {
                        _objectTable?.MarkDestroyedAuthoritatively(objectId);
                    }
                    else
                    {
                        _objectTable?.RestoreAuthoritatively(objectId);
                    }

                    if (_trial.PropRoots != null && propIdx < _trial.PropRoots.Length && _trial.PropRoots[propIdx] != null)
                    {
                        _trial.PropRoots[propIdx].SetActive(!d.IsDestroyed);
                    }
                }

                for (int i = 0; i < snapshot.Switches.Count; i++)
                {
                    DungeonSwitchState sw = snapshot.Switches[i];
                    if (string.Equals(sw.SwitchId, OuterSealSwitchId, StringComparison.Ordinal) && sw.IsActivated)
                    {
                        _trial.Progress.Talk();
                    }
                    else if (string.Equals(sw.SwitchId, ArenaSealSwitchId, StringComparison.Ordinal) && sw.IsActivated)
                    {
                        _trial.Progress.Talk();
                        _trial.Progress.OnGuardDefeated();
                    }
                    else if (string.Equals(sw.SwitchId, BossClearedSwitchId, StringComparison.Ordinal) && sw.IsActivated)
                    {
                        _trial.Progress.Talk();
                        _trial.Progress.OnGuardDefeated();
                        _trial.Progress.OnArenaReached();
                        if (_trial.Progress.Step == TrialStep.FinalBattle)
                        {
                            if (_trial.Progress.Mode == DungeonBossMode.RegularDungeonBoss)
                            {
                                _trial.Progress.OnRegularBossDefeated();
                            }
                            else
                            {
                                _trial.Progress.OnFinalBattleEnded(true, _trial.BadgeHeld);
                            }
                        }

                        _dungeonBossDefeated = true;
                    }
                }

                SyncTrialSeals();
                if (isReload)
                {
                    _hasPublishedDungeonWarning = false;
                    _lastPublishedDungeonWarning = default;
                    _encounter?.BeginTerrainDoorGrace(Math.Max(0L, _nowMs));
                }
            }
            finally
            {
                _applyingDungeonSync = false;
            }
        }
    }
}
