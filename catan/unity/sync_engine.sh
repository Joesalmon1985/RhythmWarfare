#!/bin/sh
# Build the engine in Release and copy it into the Unity viewer. Run from the catan/ folder.
set -e
dotnet build src/Catan.Engine -c Release
cp src/Catan.Engine/bin/Release/netstandard2.1/Catan.Engine.dll unity/CatanViewer/Assets/Plugins/Catan.Engine.dll
echo "Copied Catan.Engine.dll into unity/CatanViewer/Assets/Plugins"
