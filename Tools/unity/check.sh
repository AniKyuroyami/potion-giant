#!/usr/bin/env bash
# Offline compile check of the three game assemblies with Unity's own Roslyn compiler: no editor needed, a few seconds.
# Usage: bash Tools/unity/check.sh     Prints errors (or "OK") per assembly. Writes only to Temp/pgcheck.
# Needs Library/Bee response files, i.e. the project must have been opened in Unity at least once.
cd "$(dirname "$0")/../.." || exit 1
DATA="${UNITY_DATA:-/c/Program Files/Unity/Hub/Editor/6000.3.29f1/Editor/Data}"
OUT=Temp/pgcheck; mkdir -p "$OUT"
one() {   # name, source find-expression result on stdin
  local name=$1 rsp src="$OUT/$1.rsp"
  rsp=$(ls -t Library/Bee/artifacts/*/"$name.rsp" 2>/dev/null | head -1)
  [ -z "$rsp" ] && { echo "$name: no response file (open the project in Unity once)"; return 1; }
  grep -vE '^"?Assets[/\\]|^-out:|^-refout:|^/?-?analyzer:|^-additionalfile:|PotionGiant(\.Editor|\.Tests)?\.ref\.dll' "$rsp" > "$src"
  echo "-out:\"$OUT/$name.dll\"" >> "$src"
  [ "$name" != PotionGiant ] && echo "-r:\"$OUT/PotionGiant.dll\"" >> "$src"
  while IFS= read -r f; do echo "\"$f\"" >> "$src"; done
  "$DATA/NetCoreRuntime/dotnet.exe" "$DATA/DotNetSdkRoslyn/csc.dll" -nologo -noconfig "@$src" 2>&1 | grep -E "error|warning CS06(18|19)" | sort -u > "$OUT/$name.log"
  local n; n=$(grep -c "error" "$OUT/$name.log")
  if [ "$n" -eq 0 ]; then echo "$name: OK"; else echo "$name: $n error(s)"; grep error "$OUT/$name.log" | cut -c1-260 | head -${MAX:-40}; fi
  grep "warning" "$OUT/$name.log" | cut -c1-220 | head -10
  return 0
}
find Assets/Game/Scripts -name "*.cs" -not -path "*/Editor/*" | one PotionGiant
find Assets/Game/Scripts/Editor -name "*.cs" | one PotionGiant.Editor
find Assets/Game/Tests -name "*.cs" | one PotionGiant.Tests
