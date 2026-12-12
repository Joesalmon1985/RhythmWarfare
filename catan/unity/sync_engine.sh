#!/bin/sh
# Build the engines in Release and copy them into the Unity viewer. Run from the catan/ folder.
# Optional: sh unity/sync_engine.sh [catan_network.bin] [outbreak_network.bin] [combined_network.bin] [cradle_network.bin] installs
# trained networks as the viewer's "nn" AIs (pass "" to skip one).
set -e
dotnet build src/Combined.Engine -c Release
dotnet build src/World.Layout -c Release
B=src/Combined.Engine/bin/Release/netstandard2.1
cp $B/Catan.Engine.dll unity/CatanViewer/Assets/Plugins/Catan.Engine.dll
cp $B/Outbreak.Engine.dll unity/CatanViewer/Assets/Plugins/Outbreak.Engine.dll
cp $B/CatanOutbreak.Engine.dll unity/CatanViewer/Assets/Plugins/CatanOutbreak.Engine.dll
cp src/World.Layout/bin/Release/netstandard2.1/CatanOutbreak.World.dll unity/CatanViewer/Assets/Plugins/CatanOutbreak.World.dll
dotnet build src/Cradle.Engine -c Release
cp src/Cradle.Engine/bin/Release/netstandard2.1/Cradle.Engine.dll unity/CatanViewer/Assets/Plugins/Cradle.Engine.dll
echo "Copied Cradle.Engine.dll"
dotnet build src/Trio.Engine -c Release
cp src/Trio.Engine/bin/Release/netstandard2.1/Trio.Engine.dll unity/CatanViewer/Assets/Plugins/Trio.Engine.dll
echo "Copied Trio.Engine.dll (CATAN + Outbreak + Cradle)"
echo "Copied Catan.Engine.dll, Outbreak.Engine.dll, CatanOutbreak.Engine.dll and CatanOutbreak.World.dll (3D world layout) into unity/CatanViewer/Assets/Plugins"
if [ -n "$1" ]; then
  mkdir -p unity/CatanViewer/Assets/StreamingAssets
  cp "$1" unity/CatanViewer/Assets/StreamingAssets/catan_nn.bin
  echo "Installed $1 as Assets/StreamingAssets/catan_nn.bin"
fi
if [ -n "$2" ]; then
  mkdir -p unity/CatanViewer/Assets/StreamingAssets
  cp "$2" unity/CatanViewer/Assets/StreamingAssets/outbreak_nn.bin
  echo "Installed $2 as Assets/StreamingAssets/outbreak_nn.bin"
fi
if [ -n "$3" ]; then
  mkdir -p unity/CatanViewer/Assets/StreamingAssets
  cp "$3" unity/CatanViewer/Assets/StreamingAssets/combined_nn.bin
  echo "Installed $3 as Assets/StreamingAssets/combined_nn.bin"
fi
if [ -n "$4" ]; then
  mkdir -p unity/CatanViewer/Assets/StreamingAssets
  cp "$4" unity/CatanViewer/Assets/StreamingAssets/cradle_nn.bin
  echo "Installed $4 as Assets/StreamingAssets/cradle_nn.bin"
fi
