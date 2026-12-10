#!/bin/sh
# Build the engine in Release and copy it into the Unity viewer. Run from the catan/ folder.
# Optional: sh unity/sync_engine.sh path/to/network.bin  also installs a trained network as the viewer's "nn" AI.
set -e
dotnet build src/Catan.Engine -c Release
cp src/Catan.Engine/bin/Release/netstandard2.1/Catan.Engine.dll unity/CatanViewer/Assets/Plugins/Catan.Engine.dll
echo "Copied Catan.Engine.dll into unity/CatanViewer/Assets/Plugins"
if [ -n "$1" ]; then
  mkdir -p unity/CatanViewer/Assets/StreamingAssets
  cp "$1" unity/CatanViewer/Assets/StreamingAssets/catan_nn.bin
  echo "Installed $1 as Assets/StreamingAssets/catan_nn.bin"
fi
