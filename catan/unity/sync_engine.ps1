# Build the engine in Release and copy it into the Unity viewer. Run from the catan/ folder.
dotnet build src/Catan.Engine -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item src/Catan.Engine/bin/Release/netstandard2.1/Catan.Engine.dll unity/CatanViewer/Assets/Plugins/Catan.Engine.dll -Force
Write-Output "Copied Catan.Engine.dll into unity/CatanViewer/Assets/Plugins"
