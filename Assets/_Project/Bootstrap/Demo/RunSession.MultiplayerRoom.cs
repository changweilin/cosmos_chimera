using System;
using System.Collections.Generic;
using System.Text;
using Cosmimera.Combat;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Net;
using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private const string RoomDataHash = "demo-v1";
        private const float RoomBeaconIntervalS = 1.0f;
        private const float RoomPoseSyncIntervalS = 0.1f;

        private NetRoomHost _netHost;
        private LanDiscoveryHost _netBeacon;
        private LanDiscoveryScanner _netScanner;
        private NetRoomClient _netClient;
        private AuthoritativeWorldPlanHost _netWorldPlanHost;
        private ReconnectSnapshotHostStore _netReconnectHost;
        private ReconnectSnapshotClientReplicator _netReconnectClient;
        private CoopBattleAuthority _netCoopBattle;
        private ArenaMatch4P _netArenaMatch;
        private RoomGameMode _roomCreateMode = RoomGameMode.CoOp;
        private string _roomDirectAddress = "127.0.0.1:27777";
        private string _roomStatusMsg = string.Empty;
        private float _roomBeaconTimer;
        private float _roomPoseTimer;
        private bool _netLaunchHandled;
        private bool _netArenaReadyLocal;
        private bool _coopClientSynergyHooked;
        private int _coopClientLastSynergyTick = -1;
        private long _netTickCounter;

        private void TickMultiplayerRoom()
        {
            _netTickCounter++;

            if (_netHost != null)
            {
                _netHost.Poll();
                if (_netArenaMatch != null)
                {
                    _netArenaMatch.Tick(_nowMs);
                }

                _roomBeaconTimer += Time.unscaledDeltaTime;
                if (_netBeacon != null && _roomBeaconTimer >= RoomBeaconIntervalS)
                {
                    _roomBeaconTimer = 0f;
                    _netBeacon.Broadcast(_netHost.BuildRoomInfo());
                }

                _roomPoseTimer += Time.unscaledDeltaTime;
                if (_roomPoseTimer >= RoomPoseSyncIntervalS)
                {
                    _roomPoseTimer = 0f;
                    if (TryCaptureLocalPoseSnapshot(peerId: 1, out NetPeerPoseSnapshot hostPose))
                    {
                        _netHost.BroadcastPeerPose(hostPose);
                    }
                }
            }

            if (_netScanner != null)
            {
                _netScanner.Poll(_nowMs);
            }

            if (_netClient != null)
            {
                _netClient.Poll();
                if (_netClient.HandshakeCompleted && !_netClient.Handshake.Accepted && string.IsNullOrEmpty(_roomStatusMsg))
                {
                    _roomStatusMsg = _copy.Ui("ui.net.rejected").Replace("{reason}", _netClient.Handshake.RejectReason.ToString());
                }

                if (_netClient.HandshakeCompleted && _netClient.Handshake.Accepted)
                {
                    // P6-07: Apply incoming full/delta reconnect packages into local replicator.
                    if (_netReconnectClient == null)
                    {
                        _netReconnectClient = new ReconnectSnapshotClientReplicator(_netClient.Handshake.PlanetSeed);
                        _netClient.ReconnectPackageReceived += pkg => _netReconnectClient?.ApplySyncPackage(pkg);
                        _netClient.ReconnectDeltaReceived += delta => _netReconnectClient?.ApplyDelta(delta);
                        _netClient.SendReconnectSyncRequest(-1L, string.Empty);
                    }

                    if (!_coopClientSynergyHooked)
                    {
                        _coopClientSynergyHooked = true;
                        _netClient.CoopSnapshotReceived += OnCoopBattleSnapshotReceived;
                    }

                    // P6-04: Replicate local pose to host at 10 Hz.
                    _roomPoseTimer += Time.unscaledDeltaTime;
                    if (_roomPoseTimer >= RoomPoseSyncIntervalS)
                    {
                        _roomPoseTimer = 0f;
                        if (TryCaptureLocalPoseSnapshot(_netClient.Handshake.AssignedPeerId, out NetPeerPoseSnapshot clientPose))
                        {
                            _netClient.SendPeerPose(clientPose);
                        }
                    }

                    // P6-06: Transition client into launched planet when host signals launch.
                    if (_netClient.LaunchReceived && !_netLaunchHandled)
                    {
                        _netLaunchHandled = true;
                        string targetPlanet = string.IsNullOrEmpty(_netClient.LaunchPlanetTypeId)
                            ? _netClient.Handshake.PlanetTypeId
                            : _netClient.LaunchPlanetTypeId;
                        ulong targetSeed = _netClient.LaunchPlanetSeed > 0UL
                            ? _netClient.LaunchPlanetSeed
                            : _netClient.Handshake.PlanetSeed;
                        TryLaunchMultiplayerPlanet(targetPlanet, targetSeed);
                    }
                }
            }

            TickDungeonSync();
        }

        private void OnCoopBattleSnapshotReceived(NetCoopBattleSnapshot snap)
        {
            if (snap == null)
            {
                return;
            }

            // Reset synergy dedup cursor when a new co-op battle starts at a lower server tick.
            if (snap.ServerTick < _coopClientLastSynergyTick)
            {
                _coopClientLastSynergyTick = -1;
            }

            if (_encounter != null)
            {
                int scaledPlayers = Math.Clamp(snap.ActivePlayerCount, 1, CoopTuning.PartySizeCount);
                if (_encounter.CoopPlayerCount != scaledPlayers)
                {
                    _encounter.SetCoopPlayerCount(scaledPlayers);
                }

                int bossId = BossUnit();
                if (bossId >= 0 && bossId < _encounter.Units.Count)
                {
                    EncounterUnit bossUnit = _encounter.Units[bossId];
                    if (!bossUnit.Combatant.IsFainted && snap.BossMaxHp > 0)
                    {
                        int desiredHp = (int)Math.Clamp(((long)snap.BossHp * bossUnit.Combatant.MaxHp + snap.BossMaxHp / 2L) / snap.BossMaxHp, 0L, bossUnit.Combatant.MaxHp);
                        int dmgDelta = bossUnit.Combatant.Hp - desiredHp;
                        if (dmgDelta > 0)
                        {
                            _encounter.ApplyAuthoritativeBossDamage(bossId, dmgDelta, _nowMs);
                        }
                    }
                }
            }

            if (!snap.HasSynergy || snap.LastSynergy.ServerTick <= _coopClientLastSynergyTick)
            {
                return;
            }

            NetCoopSynergySnapshot syn = snap.LastSynergy;
            _coopClientLastSynergyTick = syn.ServerTick;
            Toast(_copy.Ui("ui.net.synergy_prompt")
                .Replace("{primer}", syn.PrimerPeerId.ToString())
                .Replace("{trigger}", syn.TriggerPeerId.ToString())
                .Replace("{reaction}", syn.Reaction.ToString())
                .Replace("{gain}", syn.OverloadGainPerPlayer.ToString()));

            int localPeerId = _netClient != null && _netClient.HandshakeCompleted ? _netClient.Handshake.AssignedPeerId : -1;
            if (localPeerId > 0 && (syn.PrimerPeerId == localPeerId || syn.TriggerPeerId == localPeerId))
            {
                _encounter?.PlayerOverloadGauge.Add(syn.OverloadGainPerPlayer);
            }
        }

        private void DisposeMultiplayerRoom()
        {
            _netBeacon?.Dispose();
            _netBeacon = null;
            _netHost?.Dispose();
            _netHost = null;
            _netScanner?.Dispose();
            _netScanner = null;
            _netClient?.Dispose();
            _netClient = null;
            _netWorldPlanHost = null;
            _netReconnectHost = null;
            _netReconnectClient = null;
            _netCoopBattle = null;
            _netArenaMatch = null;
            _coopBossUnitId = -1;
            _coopLastSyncedBossHp = 0;
            _coopLastSynergyTick = -1;
            _coopClientSynergyHooked = false;
            _coopClientLastSynergyTick = -1;
            _dungeonSyncClient = null;
            _dungeonSyncClientHooked = false;
            _dungeonSyncRequestedForCurrentTrial = false;
            _dungeonSyncClientAnchorLocalMs = 0L;
            _hasPublishedDungeonWarning = false;
            _lastPublishedDungeonWarning = default;
            _lastRemoteDepthCueHazardId = null;
            _lastRemoteDepthCueTriggerMs = -1L;
            _remoteRoomLastWarningMs.Clear();
            _netLaunchHandled = false;
            _netArenaReadyLocal = false;
        }

        /// <summary>Records a destroyed scene object on the authoritative host and broadcasts a P6-07 delta.</summary>
        internal void NotifyMultiplayerDestroyedObject(string objectId)
        {
            if (_netHost == null || _netReconnectHost == null || string.IsNullOrWhiteSpace(objectId)) return;
            if (_netReconnectHost.TryRecordDestroyedObject(objectId, _netTickCounter, out ReconnectSnapshotDelta delta))
            {
                _netHost.BroadcastReconnectDelta(delta);
            }
        }

        /// <summary>Records a harvested crop on the authoritative host and broadcasts a P6-07 delta (P3-21-O4).</summary>
        internal void NotifyMultiplayerHarvestedCrop(string cropId)
        {
            if (_netHost == null || _netReconnectHost == null || string.IsNullOrWhiteSpace(cropId)) return;
            if (_netReconnectHost.TryRecordHarvestedCrop(cropId, _netTickCounter, out ReconnectSnapshotDelta delta))
            {
                _netHost.BroadcastReconnectDelta(delta);
            }
        }

        /// <summary>Records a harvested ore vein on the authoritative host and broadcasts a P6-07 delta (P3-21-O4).</summary>
        internal void NotifyMultiplayerHarvestedOre(string oreVeinId)
        {
            if (_netHost == null || _netReconnectHost == null || string.IsNullOrWhiteSpace(oreVeinId)) return;
            if (_netReconnectHost.TryRecordHarvestedOreVein(oreVeinId, _netTickCounter, out ReconnectSnapshotDelta delta))
            {
                _netHost.BroadcastReconnectDelta(delta);
            }
        }

        /// <summary>Computes authoritative integer permille roll cooldown multiplier (P6-07, D0-U1-O2).</summary>
        internal int ComputeAuthoritativeRollCooldownPermille()
        {
            int modPercent = math.clamp(_foodBuffs.GetRollCooldownModPercent(_nowMs) + _geothermalRollCdPercent + _winterSnowRollCdPercent, -90, 900);
            return AuthoritativeCooldownPermille.ClampMultiplierPermille(AuthoritativeCooldownPermille.BasePermille + modPercent * 10);
        }

        private bool TryCaptureLocalPoseSnapshot(int peerId, out NetPeerPoseSnapshot pose)
        {
            pose = default;
            if (peerId <= 0 || _rig == null || _rig.Character == null)
            {
                return false;
            }

            Vector3 p = _rig.Character.transform.position;
            int yawMillideg = (int)math.round(_rig.Character.transform.eulerAngles.y * 1000f);
            int maxHp = _vitals != null && _vitals.MaxHp > 0 ? _vitals.MaxHp : 100;
            int hp = _vitals != null ? math.clamp(_vitals.Hp, 0, maxHp) : maxHp;
            int activeSlot = 0;
            int rollCdPermille = math.clamp(ComputeAuthoritativeRollCooldownPermille(), 0, 1000);
            pose = new NetPeerPoseSnapshot(
                peerId,
                (int)math.round(p.x * 1000f),
                (int)math.round(p.y * 1000f),
                (int)math.round(p.z * 1000f),
                yawMillideg,
                activeSlot,
                hp,
                maxHp,
                rollCdPermille,
                _netTickCounter);
            return true;
        }

        private void AttachHostAuthoritativeSubsystems(string planetTypeId, ulong planetSeed, RoomGameMode mode)
        {
            if (_netHost == null) return;

            // P6-03: Authoritative discrete run plan & settlement layout host.
            var regions = new List<AuthoritativeRegionEntry>
            {
                new AuthoritativeRegionEntry(0, "landing", string.Empty, 0, 0),
            };
            var spawns = new List<AuthoritativeSpawnEntry>();
            var authPlan = new AuthoritativeDiscreteRunPlan(
                planetSeed == 0UL ? 1UL : planetSeed,
                RunPlanner.GeneratorVersion,
                planetTypeId,
                "coop_main",
                0,
                0,
                new[] { 0 },
                regions,
                spawns);
            var authSettlement = new AuthoritativeSettlementLayout(
                SettlementPlanner.GeneratorVersion,
                0,
                40000,
                allowPvpInSafeZone: true,
                Array.Empty<AuthoritativeSettlementPiece>());
            _netWorldPlanHost = new AuthoritativeWorldPlanHost(authPlan, authSettlement);
            _netHost.AttachWorldPlanHost(_netWorldPlanHost);

            // P6-07: Authoritative JIP/reconnect snapshot store.
            _netReconnectHost = new ReconnectSnapshotHostStore(planetSeed);
            _netHost.AttachReconnectStore(_netReconnectHost);

            // P3-62: Authoritative dungeon hazard/destructible/switch sync host.
            EnsureLocalDungeonSyncHost();
            _netHost.AttachDungeonSyncHost(_dungeonSyncHost);

            // P6-05: 4-player Arena PvP match state machine (allowed even inside settlement safe zones per multiplayer.md).
            if (mode == RoomGameMode.ArenaPvp)
            {
                var participants = new[]
                {
                    new Arena4PParticipantSpec(1, 0, 100, 10),
                    new Arena4PParticipantSpec(2, 1, 100, 10),
                    new Arena4PParticipantSpec(3, 0, 100, 10),
                    new Arena4PParticipantSpec(4, 1, 100, 10),
                };
                _netArenaMatch = new ArenaMatch4P(new Arena4PConfig(ArenaMode.Teams2v2, planetSeed), participants);
                _netHost.AttachArenaMatch(_netArenaMatch);
            }
            else
            {
                _netArenaMatch = null;
                _netHost.AttachArenaMatch(null);
            }
        }

        private void TryLaunchMultiplayerPlanet(string planetTypeId, ulong planetSeed)
        {
            if (_setup == null || _setup.Services == null || string.IsNullOrWhiteSpace(planetTypeId))
            {
                return;
            }

            PlanetTypeDef planetType = _setup.Services.FindPlanetType(planetTypeId);
            if (planetType == null)
            {
                return;
            }

            if (!StarRiftRules.TryBuildCustomSeedRift(
                    planetSeed == 0UL ? 1UL : planetSeed,
                    planetType,
                    PlanetSize.Asteroid,
                    CreatureStage.Adult,
                    out StarRiftEntry rift))
            {
                return;
            }
            _outcome.PendingStarRiftLaunch = rift;
            _outcome.PendingStarRiftPlanetType = planetType;
            _outcome.NewRiftRefreshEpoch = _riftRefreshEpoch;
            CloseServiceOverlay();
            End(true, false);
        }

        private void DrawPortalMultiplayerTab(LobbySave save)
        {
            string playerName = _setup != null && !string.IsNullOrEmpty(_setup.PlayerCharacterId)
                ? _copy.Name(_setup.PlayerCharacterId)
                : "Player";

            if (!string.IsNullOrEmpty(_roomStatusMsg))
            {
                _serviceOverlay.AddCard(_copy.Ui("ui.net.status_title"), _roomStatusMsg);
            }

            if (_netHost != null)
            {
                NetRoomInfo info = _netHost.BuildRoomInfo();
                var roster = new StringBuilder();
                roster.Append(_copy.Ui("ui.net.hosting_body")
                    .Replace("{port}", info.HostAddress + ":" + info.Port)
                    .Replace("{mode}", info.Mode == RoomGameMode.ArenaPvp ? _copy.Ui("ui.net.mode_pvp") : _copy.Ui("ui.net.mode_coop"))
                    .Replace("{planet}", _copy.Planet(info.PlanetTypeId))
                    .Replace("{seed}", info.PlanetSeed.ToString())
                    .Replace("{count}", info.PlayerCount.ToString())
                    .Replace("{max}", info.MaxPlayers.ToString()));
                for (int i = 0; i < _netHost.Peers.Count; i++)
                {
                    NetPeerInfo p = _netHost.Peers[i];
                    roster.Append("\n• ").Append(p.PlayerName).Append(p.IsHost ? " [Host]" : string.Empty);
                }

                if (_netArenaMatch != null)
                {
                    roster.Append("\nArena: ").Append(_netArenaMatch.Phase).Append(" (R").Append(_netArenaMatch.CurrentRound).Append(')');
                }

                _serviceOverlay.AddChoiceDialog(
                    _copy.Ui("ui.net.hosting_title").Replace("{room}", info.RoomName),
                    roster.ToString(),
                    null,
                    (_copy.Ui("ui.net.launch_room"), () =>
                    {
                        _netHost.BroadcastLaunch();
                        _roomStatusMsg = _copy.Ui("ui.net.launched");
                        TryLaunchMultiplayerPlanet(info.PlanetTypeId, info.PlanetSeed);
                    }, true, true),
                    (_copy.Ui("ui.net.close_room"), () =>
                    {
                        DisposeMultiplayerRoom();
                        _roomStatusMsg = string.Empty;
                        OpenStarPortalOverlay();
                    }, true, false));
                return;
            }

            if (_netClient != null)
            {
                string state = !_netClient.HandshakeCompleted
                    ? _copy.Ui("ui.net.handshaking")
                    : _netClient.Handshake.Accepted
                        ? _copy.Ui("ui.net.connected_body")
                            .Replace("{peer}", _netClient.Handshake.AssignedPeerId.ToString())
                            .Replace("{planet}", _copy.Planet(_netClient.Handshake.PlanetTypeId))
                            .Replace("{seed}", _netClient.Handshake.PlanetSeed.ToString())
                            .Replace("{count}", _netClient.Peers.Count.ToString())
                        : _copy.Ui("ui.net.rejected").Replace("{reason}", _netClient.Handshake.RejectReason.ToString());

                if (_netClient.HandshakeCompleted && _netClient.Handshake.Accepted && _netReconnectClient != null && _netReconnectClient.HasSynchronized)
                {
                    state += "\nSync #" + _netReconnectClient.CurrentSequence + " (" + _netReconnectClient.CurrentStateHash + ")";
                }

                if (_netClient.HandshakeCompleted && _netClient.Handshake.Accepted && _netClient.Handshake.Mode == RoomGameMode.ArenaPvp)
                {
                    _serviceOverlay.AddChoiceDialog(
                        _copy.Ui("ui.net.client_title"),
                        state,
                        null,
                        (_netArenaReadyLocal ? "Arena Ready ✓" : "Arena Ready", () =>
                        {
                            _netArenaReadyLocal = !_netArenaReadyLocal;
                            _netClient.SendArenaReady(_netArenaReadyLocal);
                            OpenStarPortalOverlay();
                        }, true, true),
                        (_copy.Ui("ui.net.disconnect"), () =>
                        {
                            DisposeMultiplayerRoom();
                            _roomStatusMsg = string.Empty;
                            OpenStarPortalOverlay();
                        }, true, false));
                    return;
                }

                _serviceOverlay.AddChoiceDialog(
                    _copy.Ui("ui.net.client_title"),
                    state,
                    null,
                    (_copy.Ui("ui.net.refresh"), () =>
                    {
                        _netClient.Poll();
                        OpenStarPortalOverlay();
                    }, true, false),
                    (_copy.Ui("ui.net.disconnect"), () =>
                    {
                        DisposeMultiplayerRoom();
                        _roomStatusMsg = string.Empty;
                        OpenStarPortalOverlay();
                    }, true, false));
                return;
            }

            // Host a LAN Listen Server room (P6-02 + P6-06).
            List<PlanetTypeDef> selectable = _setup.Services != null
                ? _setup.Services.SelectablePlanetTypes()
                : BuildFallbackSelectableTypes();
            string hostPlanet = selectable.Count > 0
                ? selectable[Mathf.Clamp(_customPlanetTypeIndex, 0, selectable.Count - 1)].Id
                : "verdant_planet";
            ulong hostSeed = ulong.TryParse((_customSeedInput ?? string.Empty).Trim(), out ulong parsed) && parsed > 0UL
                ? parsed
                : _setup.Seed;
            string modeLabel = _roomCreateMode == RoomGameMode.ArenaPvp
                ? _copy.Ui("ui.net.mode_pvp")
                : _copy.Ui("ui.net.mode_coop");

            _serviceOverlay.AddChoiceDialog(
                _copy.Ui("ui.net.create_title"),
                _copy.Ui("ui.net.create_body")
                    .Replace("{mode}", modeLabel)
                    .Replace("{planet}", _copy.Planet(hostPlanet))
                    .Replace("{seed}", hostSeed.ToString()),
                null,
                (_copy.Ui("ui.net.toggle_mode"), () =>
                {
                    _roomCreateMode = _roomCreateMode == RoomGameMode.CoOp ? RoomGameMode.ArenaPvp : RoomGameMode.CoOp;
                    OpenStarPortalOverlay();
                }, true, false),
                (_copy.Ui("ui.net.create_button"), () =>
                {
                    try
                    {
                        _netHost = new NetRoomHost(
                            NetSessionRole.ListenServer,
                            playerName + "'s Room",
                            playerName,
                            NetRoomInfo.DefaultPort,
                            _roomCreateMode,
                            hostPlanet,
                            hostSeed,
                            NetRoomInfo.MaxSupportedPlayers,
                            RunPlanner.GeneratorVersion,
                            RoomDataHash);
                        AttachHostAuthoritativeSubsystems(hostPlanet, hostSeed, _roomCreateMode);
                        _netBeacon = new LanDiscoveryHost(NetRoomInfo.DefaultDiscoveryPort);
                        _netBeacon.Broadcast(_netHost.BuildRoomInfo());
                        _roomStatusMsg = string.Empty;
                    }
                    catch (Exception ex)
                    {
                        DisposeMultiplayerRoom();
                        _roomStatusMsg = ex.Message;
                    }

                    OpenStarPortalOverlay();
                }, true, true));

            // Direct IP:port join (dedicated server or LAN IP).
            _serviceOverlay.AddSeedInputCard(
                _copy.Ui("ui.net.direct_title"),
                _copy.Ui("ui.net.direct_body"),
                _roomDirectAddress,
                val => _roomDirectAddress = val,
                _copy.Ui("ui.net.scan_lan"),
                () =>
                {
                    EnsureLanScanner();
                    _netScanner?.Poll(_nowMs);
                    OpenStarPortalOverlay();
                },
                _copy.Ui("ui.net.join_direct"),
                () =>
                {
                    ConnectToAddress(_roomDirectAddress, playerName);
                    OpenStarPortalOverlay();
                });

            // Discovered LAN rooms list.
            EnsureLanScanner();
            _netScanner?.Poll(_nowMs);
            if (_netScanner != null && _netScanner.Rooms.Count > 0)
            {
                for (int i = 0; i < _netScanner.Rooms.Count; i++)
                {
                    NetRoomInfo r = _netScanner.Rooms[i];
                    string addr = r.HostAddress + ":" + r.Port;
                    _serviceOverlay.AddChoiceDialog(
                        $"{r.RoomName} ({r.PlayerCount}/{r.MaxPlayers})",
                        $"{addr} · {_copy.Planet(r.PlanetTypeId)} · Seed {r.PlanetSeed}",
                        null,
                        (_copy.Ui("ui.net.join_direct"), () =>
                        {
                            ConnectToAddress(addr, playerName);
                            OpenStarPortalOverlay();
                        }, r.PlayerCount < r.MaxPlayers, true));
                }
            }
            else
            {
                _serviceOverlay.AddCard(_copy.Ui("ui.net.lan_title"), _copy.Ui("ui.net.lan_empty"));
            }
        }

        private void EnsureLanScanner()
        {
            if (_netScanner != null) return;
            try
            {
                _netScanner = new LanDiscoveryScanner(NetRoomInfo.DefaultDiscoveryPort);
            }
            catch (Exception ex)
            {
                _roomStatusMsg = ex.Message;
            }
        }

        private void ConnectToAddress(string rawAddress, string playerName)
        {
            string trimmed = (rawAddress ?? string.Empty).Trim();
            string host = trimmed;
            int port = NetRoomInfo.DefaultPort;
            int colon = trimmed.LastIndexOf(':');
            if (colon > 0 && int.TryParse(trimmed.Substring(colon + 1), out int parsedPort) &&
                parsedPort >= 1 && parsedPort <= 65535)
            {
                host = trimmed.Substring(0, colon);
                port = parsedPort;
            }

            if (string.IsNullOrWhiteSpace(host))
            {
                _roomStatusMsg = _copy.Ui("ui.net.invalid_address");
                return;
            }

            var req = new HandshakeRequest(playerName, NetRoomInfo.CurrentProtocolVersion,
                RunPlanner.GeneratorVersion, RoomDataHash);
            if (NetRoomClient.TryConnect(host, port, req, out NetRoomClient client, out string err))
            {
                _netClient = client;
                _netLaunchHandled = false;
                _netReconnectClient = null;
                _netClient.Poll();
                _roomStatusMsg = string.Empty;
            }
            else
            {
                _roomStatusMsg = err;
            }
        }
    }
}
