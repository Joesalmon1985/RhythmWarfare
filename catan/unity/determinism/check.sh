#!/bin/sh
# Runs the determinism report under Unity's own Mono runtime (the runtime the Unity Editor uses)
# and under .NET (the CLI), then compares them line by line. No Unity licence is needed.
# Usage (from catan/):  sh unity/determinism/check.sh <path to the Unity Editor's Data folder> [gamesPerPlayerCount] [catan|outbreak|combined]
#   e.g. sh unity/determinism/check.sh "C:/Program Files/Unity/Hub/Editor/6000.3.28f1/Editor/Data" 250 outbreak
set -e
DATA=${1:?give the path to the Unity Editor Data folder}
GAMES=${2:-250}
GAME=${3:-catan}
M="$DATA/MonoBleedingEdge"
MONO="$M/bin/mono"; [ -f "$M/bin/mono.exe" ] && MONO="$M/bin/mono.exe"
OUT=out/determinism
mkdir -p "$OUT"
dotnet build src/Catan.Cli -c Release -v q
cp src/Catan.Engine/bin/Release/netstandard2.1/Catan.Engine.dll "$OUT/"
cp src/Outbreak.Engine/bin/Release/netstandard2.1/Outbreak.Engine.dll "$OUT/"
cp src/Combined.Engine/bin/Release/netstandard2.1/CatanOutbreak.Engine.dll "$OUT/"
"$MONO" "$M/lib/mono/4.5/csc.exe" -nologo -langversion:9 -out:"$OUT/MonoHashes.exe" \
  -r:"$OUT/Catan.Engine.dll" -r:"$OUT/Outbreak.Engine.dll" -r:"$OUT/CatanOutbreak.Engine.dll" -r:"$M/lib/mono/4.5/Facades/netstandard.dll" unity/determinism/MonoHashes.cs
"$MONO" "$OUT/MonoHashes.exe" "$OUT/mono_$GAME.txt" "$GAMES" "$GAME"
CMD=hashes; [ "$GAME" = "outbreak" ] && CMD=outbreak-hashes; [ "$GAME" = "combined" ] && CMD=combined-hashes
dotnet src/Catan.Cli/bin/Release/net10.0/catan.dll $CMD --games "$GAMES" --out "$OUT/dotnet_$GAME.txt"
if diff -q "$OUT/mono_$GAME.txt" "$OUT/dotnet_$GAME.txt" >/dev/null; then
  echo "IDENTICAL: $(($(wc -l < "$OUT/dotnet_$GAME.txt") - 1)) $GAME games, Unity Mono vs .NET"
else
  echo "DIFFERENT - see $OUT/mono_$GAME.txt and $OUT/dotnet_$GAME.txt"; exit 1
fi
