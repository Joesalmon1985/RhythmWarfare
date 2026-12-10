# Build the engine in Release and copy it into the Unity viewer. Run from the catan/ folder.
# Optional: -Network path\to\network.bin also installs a trained network as the viewer's "nn" AI.
param([string]$Network = "")
dotnet build src/Catan.Engine -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item src/Catan.Engine/bin/Release/netstandard2.1/Catan.Engine.dll unity/CatanViewer/Assets/Plugins/Catan.Engine.dll -Force
Write-Output "Copied Catan.Engine.dll into unity/CatanViewer/Assets/Plugins"
if ($Network -ne "") {
  New-Item -ItemType Directory -Force unity/CatanViewer/Assets/StreamingAssets | Out-Null
  Copy-Item $Network unity/CatanViewer/Assets/StreamingAssets/catan_nn.bin -Force
  Write-Output "Installed $Network as Assets/StreamingAssets/catan_nn.bin"
}
