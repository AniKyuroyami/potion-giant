#!/usr/bin/env bash
# Drive the open Unity editor through Assets/Game/Scripts/Editor/Bridge/AgentBridge.cs (no window focus needed).
# usage: bridge.sh <timeout_seconds> <command...>
#   bridge.sh 180 refresh                 -> recompile; prints "OK ..." or "COMPILE_ERRORS n" + the errors
#   bridge.sh 600 call PotionGiant.EditorTools.SceneBuilder.BuildAll
#   bridge.sh 300 tests                   -> run EditMode tests
#   bridge.sh 60 play | stop | status | ping
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"; DIR="$ROOT/Temp/AgentBridge"; mkdir -p "$DIR"
T=$1; shift
ID="c$(date +%s)$RANDOM"
printf '%s\n%s\n' "$ID" "$*" > "$DIR/cmd.tmp" && mv "$DIR/cmd.tmp" "$DIR/cmd.txt"
for i in $(seq 1 $((T*2))); do
  if [ -f "$DIR/result_$ID.txt" ]; then cat "$DIR/result_$ID.txt"; echo; exit 0; fi
  sleep 0.5
done
echo "TIMEOUT after ${T}s (bridge last alive: $(head -1 "$DIR/alive.txt" 2>/dev/null))"; exit 2
