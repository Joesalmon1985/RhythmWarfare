#!/bin/sh
# Build the engines in Release and copy them into the Unity viewer. Run from the catan/ folder.
# Optional: sh unity/sync_engine.sh [catan_network.bin] [outbreak_network.bin]  installs trained networks
# as the viewer's "nn" AIs (pass "" to skip the first).
set -e
dotnet build src/Outbreak.Engine -c Release
cp src/Outbreak.Engine/bin/Release/netstandard2.1/Catan.Engine.dll unity/CatanViewer/Assets/Plugins/Catan.Engine.dll
cp src/Outbreak.Engine/bin/Release/netstandard2.1/Outbreak.Engine.dll unity/CatanViewer/Assets/Plugins/Outbreak.Engine.dll
echo "Copied Catan.Engine.dll and Outbreak.Engine.dll into unity/CatanViewer/Assets/Plugins"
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
