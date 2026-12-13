using System;
using Cosmimera.Net;
using Cosmimera.WorldGen;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Launches an authoritative headless dedicated server when the binary is started with <c>-dedicatedServer</c>
    /// (P6-02, ADR-0002, multiplayer.md).
    /// </summary>
    /// <remarks>
    /// Pre: invoked by Unity runtime initialization or manually in tests.
    /// Post: opens a <see cref="NetRoomHost"/> and <see cref="LanDiscoveryHost"/> broadcasting the configured room.
    /// Side effects: creates a persistent GameObject and binds TCP/UDP sockets when <c>-dedicatedServer</c> is present.
    /// </remarks>
    public sealed class HeadlessServerBootstrap : MonoBehaviour
    {
        private const float BeaconIntervalS = 1.0f;

        private NetRoomHost _host;
        private LanDiscoveryHost _beacon;
        private float _beaconTimer;

        /// <summary>Active headless room host (null when not running as dedicated server).</summary>
        /// <remarks>Pre: none. Post: valid host while active. Side effects: none.</remarks>
        public NetRoomHost Host => _host;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStartIfHeadless()
        {
            if (!HeadlessServerConfig.TryParseArgs(Environment.GetCommandLineArgs(), out HeadlessServerConfig cfg))
            {
                return;
            }

            var go = new GameObject("CosmimeraHeadlessServer");
            DontDestroyOnLoad(go);
            HeadlessServerBootstrap runner = go.AddComponent<HeadlessServerBootstrap>();
            runner.StartServer(cfg, "demo-v1");
        }

        /// <summary>Starts the dedicated server host and LAN beacon with <paramref name="config"/>.</summary>
        /// <remarks>
        /// Pre: config != null; dataHash non-null; not already started.
        /// Post: <see cref="Host"/> is listening on config.Port.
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
            if (config.DiscoveryPort > 0)
            {
                _beacon = new LanDiscoveryHost(config.DiscoveryPort);
            }

            Debug.Log($"[HeadlessServer] Listening on TCP {_host.BoundPort} (room='{config.RoomName}', mode={config.Mode}, planet={config.PlanetTypeId}, seed={config.PlanetSeed})");
        }

        private void Update()
        {
            if (_host == null)
            {
                return;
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
