using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Net;
using Cosmimera.Net.Api;
using Cosmimera.Net.Runtime.Model;
using Cosmimera.WorldGen;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Launches an authoritative headless dedicated server when the binary is started with <c>-dedicatedServer</c>
    /// (P6-02, P6-08, ADR-0002, multiplayer.md). Supports optional <c>-config &lt;path&gt;</c> validated fail-closed via
    /// <see cref="DedicatedServerConfigParser"/> and operator commands via <see cref="ServerAdminCommandMachine"/>.
    /// </summary>
    /// <remarks>
    /// Pre: invoked by Unity runtime initialization or manually in tests.
    /// Post: opens a <see cref="NetRoomHost"/>, optional <see cref="LanDiscoveryHost"/>, <see cref="ReconnectSnapshotHostStore"/>,
    ///       and <see cref="ServerAdminCommandMachine"/> with configured rate/size/access limits.
    /// Side effects: creates a persistent GameObject and binds TCP/UDP sockets when <c>-dedicatedServer</c> is present.
    /// </remarks>
    public sealed class HeadlessServerBootstrap : MonoBehaviour
    {
        private const float BeaconIntervalS = 1.0f;

        private NetRoomHost _host;
        private LanDiscoveryHost _beacon;
        private ServerAdminCommandMachine _adminMachine;
        private ReconnectSnapshotHostStore _reconnectStore;
        private AuthoritativeDungeonSyncHost _dungeonSyncHost;
        private readonly List<DungeonSyncDiff> _dungeonDiffBuffer = new List<DungeonSyncDiff>(8);
        private long _serverTick;
        private long _serverTimeMs;
        private float _beaconTimer;

        /// <summary>Active headless room host (null when not running as dedicated server).</summary>
        /// <remarks>Pre: none. Post: valid host while active. Side effects: none.</remarks>
        public NetRoomHost Host => _host;

        /// <summary>Active dedicated server admin command machine (non-null when started from a validated config).</summary>
        /// <remarks>Pre: none. Post: non-null after StartServerFromConfig. Side effects: none.</remarks>
        public ServerAdminCommandMachine AdminMachine => _adminMachine;

        /// <summary>Active JIP/reconnect authoritative snapshot store.</summary>
        /// <remarks>Pre: none. Post: non-null while server is running. Side effects: none.</remarks>
        public ReconnectSnapshotHostStore ReconnectStore => _reconnectStore;

        /// <summary>Active P3-62 authoritative dungeon sync host.</summary>
        /// <remarks>Pre: none. Post: non-null while server is running. Side effects: none.</remarks>
        public AuthoritativeDungeonSyncHost DungeonSyncHost => _dungeonSyncHost;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStartIfHeadless()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (!HeadlessServerConfig.TryParseArgs(args, out HeadlessServerConfig cliCfg))
            {
                return;
            }

            var go = new GameObject("CosmimeraHeadlessServer");
            DontDestroyOnLoad(go);
            HeadlessServerBootstrap runner = go.AddComponent<HeadlessServerBootstrap>();

            string configPath = TryGetConfigPathArg(args);
            if (!string.IsNullOrEmpty(configPath))
            {
                if (!File.Exists(configPath))
                {
                    Debug.LogError($"[HeadlessServer] Config file not found: {configPath}");
                    if (Application.isBatchMode) Application.Quit(1);
                    return;
                }

                string raw = File.ReadAllText(configPath);
                DedicatedServerConfigValidationResult res = DedicatedServerConfigParser.ParseAndValidate(raw);
                if (!res.IsValid)
                {
                    Debug.LogError($"[HeadlessServer] Invalid config ({res.ErrorCode} on '{res.ErrorKey}'): {res.Reason}");
                    if (Application.isBatchMode) Application.Quit(1);
                    return;
                }

                runner.StartServerFromConfig(res.Config, "demo-v1");
                return;
            }

            runner.StartServer(cliCfg, "demo-v1");
        }

        /// <summary>Starts the dedicated server host and LAN beacon with <paramref name="config"/>.</summary>
        /// <remarks>
        /// Pre: config != null; dataHash non-null; not already started.
        /// Post: <see cref="Host"/> is listening on config.Port; <see cref="ReconnectStore"/> attached.
        /// Side effects: opens TCP and UDP sockets.
        /// </remarks>
        public void StartServer(HeadlessServerConfig config, string dataHash)
        {
            _host = new NetRoomHost(
                NetSessionRole.DedicatedServer,
                config.RoomName,
                "Dedicated",
                config.Port,
                config.Mode,
                config.PlanetTypeId,
                config.PlanetSeed,
                config.MaxPlayers,
                RunPlanner.GeneratorVersion,
                dataHash ?? string.Empty);
            _reconnectStore = new ReconnectSnapshotHostStore(config.PlanetSeed);
            _host.AttachReconnectStore(_reconnectStore);
            _dungeonSyncHost = new AuthoritativeDungeonSyncHost(config.PlanetSeed, RoomDungeonPlanner.GeneratorVersion);
            _host.AttachDungeonSyncHost(_dungeonSyncHost);

            if (config.DiscoveryPort > 0)
            {
                _beacon = new LanDiscoveryHost(config.DiscoveryPort);
            }

            Debug.Log($"[HeadlessServer] Listening on TCP {_host.BoundPort} (room='{config.RoomName}', mode={config.Mode}, planet={config.PlanetTypeId}, seed={config.PlanetSeed})");
        }

        /// <summary>
        /// Starts the dedicated server from a fail-closed validated <see cref="DedicatedServerConfig"/> (P6-08),
        /// wiring packet/bandwidth guards, password/ban/whitelist enforcement, tick rate, and admin command machine.
        /// </summary>
        /// <remarks>
        /// Pre: config != null; dataHash non-null.
        /// Post: Host, AdminMachine, and ReconnectStore are initialized and bound to config.Port.
        /// Side effects: sets Application.targetFrameRate and opens TCP/UDP sockets.
        /// </remarks>
        public void StartServerFromConfig(DedicatedServerConfig config, string dataHash)
        {
            _adminMachine = new ServerAdminCommandMachine(config);
            _host = new NetRoomHost(
                NetSessionRole.DedicatedServer,
                config.RoomName,
                "Dedicated",
                config.Port,
                config.Mode,
                config.PlanetTypeId,
                config.SeedRotation.InitialSeed,
                config.MaxPlayers,
                RunPlanner.GeneratorVersion,
                dataHash ?? string.Empty);

            _host.ConfigureSecurityLimits(config.MaxPacketBytes, config.MaxPacketsPerSecond, config.MaxBytesPerSecond);
            _host.ConfigureAccessControl(
                config.PasswordHash,
                account => _adminMachine.IsAccountBanned(account),
                account => !_adminMachine.WhitelistEnabled || _adminMachine.IsAccountWhitelisted(account));

            _reconnectStore = new ReconnectSnapshotHostStore(config.SeedRotation.InitialSeed);
            _host.AttachReconnectStore(_reconnectStore);
            _dungeonSyncHost = new AuthoritativeDungeonSyncHost(config.SeedRotation.InitialSeed, RoomDungeonPlanner.GeneratorVersion);
            _host.AttachDungeonSyncHost(_dungeonSyncHost);

            if (config.DiscoveryPort > 0)
            {
                _beacon = new LanDiscoveryHost(config.DiscoveryPort);
            }

            Application.targetFrameRate = config.TickRateHz;
            Debug.Log($"[HeadlessServer] Ops config active on TCP {_host.BoundPort} (tick={config.TickRateHz}Hz, maxPkt={config.MaxPacketBytes}B, pwd={config.RequiresPassword}, wl={config.WhitelistEnabled})");
        }

        /// <summary>Executes an operator command against <see cref="AdminMachine"/> and applies kicks/seed changes to <see cref="Host"/>.</summary>
        /// <remarks>
        /// Pre: AdminMachine and Host initialized; rawCommand non-null.
        /// Post: returns command result; kicks/bans disconnect matching peers and seed updates propagate to Host.
        /// Side effects: mutates AdminMachine and live Host connections/seed.
        /// </remarks>
        public ServerAdminCommandResult ExecuteAdminCommand(string actorAccountId, ServerAdminRole role, string rawCommand)
        {
            if (_adminMachine == null || _host == null)
            {
                return default;
            }

            ServerAdminCommandResult result = _adminMachine.Execute(actorAccountId, role, rawCommand);
            if (result.Status == ServerAdminCommandStatus.Succeeded)
            {
                if (result.CommandType == ServerAdminCommandType.Seed && _adminMachine.ActiveSeed > 0UL)
                {
                    _host.UpdatePlanetSeed(_adminMachine.ActiveSeed);
                }
                else if (result.CommandType == ServerAdminCommandType.Kick || result.CommandType == ServerAdminCommandType.Ban)
                {
                    for (int i = _host.Peers.Count - 1; i >= 0; i--)
                    {
                        NetPeerInfo p = _host.Peers[i];
                        if (!_adminMachine.IsPeerConnected(p.PeerId) || _adminMachine.IsAccountBanned(p.PlayerName))
                        {
                            _host.KickPeer(p.PeerId);
                        }
                    }
                }
            }

            return result;
        }

        private static string TryGetConfigPathArg(string[] args)
        {
            if (args == null) return null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "-config", StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }

            return null;
        }

        private void Update()
        {
            if (_host == null)
            {
                return;
            }

            long deltaMs = Math.Max(1L, (long)Math.Round(Time.unscaledDeltaTime * 1000f));
            if (_dungeonSyncHost != null)
            {
                _serverTick = Math.Max(_serverTick + 1L, _dungeonSyncHost.CurrentServerTick);
                _serverTimeMs = Math.Max(_serverTimeMs + deltaMs, _dungeonSyncHost.CurrentServerTimeMs);
                _dungeonDiffBuffer.Clear();
                _dungeonSyncHost.AdvanceClock(_serverTick, _serverTimeMs, _dungeonDiffBuffer);
                for (int i = 0; i < _dungeonDiffBuffer.Count; i++)
                {
                    _host.BroadcastDungeonDiff(_dungeonDiffBuffer[i]);
                }
            }
            else
            {
                _serverTick++;
                _serverTimeMs += deltaMs;
            }

            _host.Poll();
            _beaconTimer += Time.unscaledDeltaTime;
            if (_beacon != null && _beaconTimer >= BeaconIntervalS)
            {
                _beaconTimer = 0f;
                _beacon.Broadcast(_host.BuildRoomInfo());
            }
        }

        private void OnDestroy()
        {
            _beacon?.Dispose();
            _host?.Dispose();
        }
    }
}
