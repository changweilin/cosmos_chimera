#!/usr/bin/env bash
set -euo pipefail

BIN="${COSMIMERA_SERVER_BIN:-./CosmimeraServer.x86_64}"
CFG="${1:-./server.cfg}"
LOG="${COSMIMERA_SERVER_LOG:-./server.log}"

if [[ ! -x "$BIN" ]]; then
  echo "Error: Linux headless binary not found or not executable: $BIN" >&2
  exit 1
fi

if [[ ! -f "$CFG" ]]; then
  echo "Error: server config not found: $CFG (copy from server.cfg.example)" >&2
  exit 1
fi

exec "$BIN" -batchmode -nographics -dedicatedServer -config "$CFG" -logFile "$LOG"
