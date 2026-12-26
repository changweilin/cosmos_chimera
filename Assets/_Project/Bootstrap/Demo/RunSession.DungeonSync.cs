using System;
using System.Collections.Generic;
using Cosmimera.Core.Random;
using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private const string DungeonSyncRoomId = "dungeon_main";
        private const string PreDungeonCheckpointId = "pre_dungeon";
        private const string PreBossCheckpointId = "pre_boss";
        private const string DungeonPropPrefix = "dprop_";
        private const string ArenaSealSwitchId = "arena_seal";
        private const string OuterSealSwitchId = "outer_seal";
        private const string TrialGateRelaySwitchId = "trial_gate_relay";

        private AuthoritativeDungeonSyncHost _dungeonSyncHost;
        private AuthoritativeDungeonSyncClient _dungeonSyncClient;
        private readonly List<DungeonSyncDiff> _dungeonSyncDiffScratch = new List<DungeonSyncDiff>(8);
        private bool _dungeonSyncClientHooked;
        private bool _dungeonSyncRequestedForCurrentTrial;
        private bool _applyingDungeonSync;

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

            RoomDungeon grid = _trial.Geometry.Dungeon;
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

                var rng = new Pcg32(_setup.Seed, (ulong)r);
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

            bool arenaOpen = !_trial.Progress.ArenaSealed;
            bool outerOpen = _trial.Progress.Step != TrialStep.NotStarted && CanEnterTrialDungeon(_trial);
            var switches = new[]
            {
                new DungeonSwitchState(ArenaSealSwitchId, arenaOpen, true, arenaOpen ? tick : -1L),
                new DungeonSwitchState(OuterSealSwitchId, outerOpen, true, outerOpen ? tick : -1L),
                new DungeonSwitchState(TrialGateRelaySwitchId, outerOpen, true, outerOpen ? tick : -1L),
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
                _setup.Seed,
                dungeonId,
                DungeonSyncRoomId,
                serverTick: tick,
                sequence: 0L,
                serverTimeMs: timeMs,
                destructibles: destructibles,
                hazards: hazards,
                switches: switches);

            _dungeonSyncHost.RegisterRoom(snapshot, entryNode, arenaNode, exitNode, edges);
            _dungeonSyncHost.CapturePreBattleCheckpoint(PreDungeonCheckpointId, dungeonId, DungeonSyncRoomId);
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
                }

                SyncTrialSeals();
                if (isReload)
                {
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
