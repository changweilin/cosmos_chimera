# P6 Multiplayer

**Exit Criteria**: 1–4P co-op finishes a planet on both LAN and dedicated server; arena mode playable; version mismatch rejected.
Docs: `../design/multiplayer.md`, `../architecture/netcode.md`, `../decisions/ADR-0002-netcode-framework.md`

| ID | Item | Acceptance Criteria | Status |
|---|---|---|---|
| P6-01 | Netcode framework ADR-0002 (pure C# `Cosmimera.Net` TCP framing + UDP LAN broadcast) | ADR accepted (mandatory review) | 🟨 |
| P6-02 | Transport (`NetRoomHost`, `DedicatedServerBuild`, LAN discovery, direct connect). Pending: physical 2-PC LAN test | 2 physical PCs connect over LAN | 🟨 |
| P6-03 | Handshake (version, data hash, seed, `WORLD_HASH`/`WORLD_SYNC` authoritative fallback for float edge cases) | Mismatches rejected clearly; host plan aligns drift | 🟨 |
| P6-04 | Co-op (`POSE` 10 Hz quantized relay, `COOP_CMD`/`COOP_SNAP`, `CoopBattleAuthority`, per-player loot) | Playable under 100 ms simulated latency | 🟨 |
| P6-05 | Arena mode (`ArenaMatch4P` 2v2 / FFA, `ARENA_*` messages) | Complete 4-player match | 🟨 |
| P6-06 | Room UI in lobby (create, LAN scan, direct IP:port, errors, LAN IPv4, auto-launch, Arena/JIP status) | Create/join room from lobby | 🟨 |
| P6-07 | Reconnect & Join-in-Progress snapshots (`JIP_*`, integer permille cooldowns) | World matches host; no ghost/duplicate pickups (mandatory review: netcode) | 🟨 |
| P6-08 | Dedicated server ops & packet hardening (Linux64 headless, fail-closed `-config`, admin commands, fuzz limits) | Runs standalone; malformed packet fuzzing safe (mandatory review: security/netcode) | 🟨 |
