using System;
using System.Collections.Generic;
using System.Text;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Net;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private const string RoomDataHash = "demo-v1";
        private const float RoomBeaconIntervalS = 1.0f;

        private NetRoomHost _netHost;
        private LanDiscoveryHost _netBeacon;
        private LanDiscoveryScanner _netScanner;
        private NetRoomClient _netClient;
        private RoomGameMode _roomCreateMode = RoomGameMode.CoOp;
        private string _roomDirectAddress = "127.0.0.1:27777";
        private string _roomStatusMsg = string.Empty;
        private float _roomBeaconTimer;

        private void TickMultiplayerRoom()
        {
            if (_netHost != null)
            {
                _netHost.Poll();
                _roomBeaconTimer += Time.unscaledDeltaTime;
                if (_netBeacon != null && _roomBeaconTimer >= RoomBeaconIntervalS)
                {
                    _roomBeaconTimer = 0f;
                    _netBeacon.Broadcast(_netHost.BuildRoomInfo());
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
                    .Replace("{port}", info.Port.ToString())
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

                _serviceOverlay.AddChoiceDialog(
                    _copy.Ui("ui.net.hosting_title").Replace("{room}", info.RoomName),
                    roster.ToString(),
                    null,
                    (_copy.Ui("ui.net.launch_room"), () =>
                    {
                        _netHost.BroadcastLaunch();
                        _roomStatusMsg = _copy.Ui("ui.net.launched");
                        OpenStarPortalOverlay();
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
                        _netClient.Dispose();
                        _netClient = null;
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
