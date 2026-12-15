# COSMIMERA Dedicated Server & LAN Operations (P6-02 / P6-08)

## Build Linux Headless Server
Requires Unity 6000.3.28f1 with **Linux Build Support (Dedicated Server)** installed:
```powershell
"$UNITY" -batchmode -nographics -projectPath . `
  -executeMethod Cosmimera.EditorTools.DedicatedServerBuild.BuildLinuxHeadless `
  -quit -logFile Logs/build-linux-server.log
```
Artifact: `Builds/DedicatedServerLinux/CosmimeraServer.x86_64`.

## Run on Linux
```bash
cp tools/dedicated-server/server.cfg.example server.cfg
chmod +x Builds/DedicatedServerLinux/CosmimeraServer.x86_64 tools/dedicated-server/run-linux-server.sh
COSMIMERA_SERVER_BIN=./Builds/DedicatedServerLinux/CosmimeraServer.x86_64 \
  ./tools/dedicated-server/run-linux-server.sh ./server.cfg
```

## Two-PC LAN Verification Checklist (P6-02)
1. Ensure Windows Defender Firewall allows inbound TCP `27777` and UDP `27778` on Private networks.
2. PC-A: Open Star Portal → Multiplayer Room tab → Create Room (Co-Op or Arena PvP). Note the displayed LAN IPv4 address (`<IP>:27777`).
3. PC-B (same subnet): Open Star Portal → Multiplayer Room tab → Click **Scan LAN** (should list PC-A's room via UDP `27778`), or enter `<PC-A IP>:27777` in Direct Connect.
4. Confirm PC-A roster shows 2 players; click **Launch Room** and verify both PCs load the same planet seed.
5. Negative test: mismatch `GeneratorVersion` or `DataHash` and confirm PC-B displays explicit handshake rejection code.
