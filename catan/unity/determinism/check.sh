#!/bin/sh
# Runs the determinism report under Unity's own Mono runtime (the runtime the Unity Editor uses)
# and under .NET (the CLI), then compares them line by line. No Unity licence is needed.
# Usage (from catan/):  sh unity/determinism/check.sh <path to the Unity Editor's Data folder> [gamesPerPlayerCount]
#   e.g. sh unity/determinism/check.sh "C:/Program Files/Unity/Hub/Editor/6000.3.28f1/Editor/Data" 250
set -e
DATA=${1:?give the path to the Unity Editor Data folder}
GAMES=${2:-250}
M="$DATA/MonoBleedingEdge"
MONO="$M/bin/mono"; [ -f "$M/bin/mono.exe" ] && MONO="$M/bin/mono.exe"
OUT=out/determinism
mkdir -p "$OUT"
dotnet build src/Catan.Cli -c Release -v q
cp src/Catan.Engine/bin/Release/netstandard2.1/Catan.Engine.dll "$OUT/"
"$MONO" "$M/lib/mono/4.5/csc.exe" -nologo -langversion:9 -out:"$OUT/MonoHashes.exe" \
  -r:"$OUT/Catan.Engine.dll" -r:"$M/lib/mono/4.5/Facades/netstandard.dll" unity/determinism/MonoHashes.cs
"$MONO" "$OUT/MonoHashes.exe" "$OUT/mono.txt" "$GAMES"
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll hashes --games "$GAMES" --out "$OUT/dotnet.txt"
if diff -q "$OUT/mono.txt" "$OUT/dotnet.txt" >/dev/null; then
  echo "IDENTICAL: $(($(wc -l < "$OUT/dotnet.txt") - 1)) games, Unity Mono vs .NET"
else
  echo "DIFFERENT - see $OUT/mono.txt and $OUT/dotnet.txt"; exit 1
fi
