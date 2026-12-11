# Build the engines in Release and copy them into the Unity viewer. Run from the catan/ folder.
# Optional: -Network path\to\network.bin installs a trained CATAN network as the viewer's "nn" AI;
#           -OutbreakNetwork path\to\outbreak.bin installs a trained Outbreak network.
param([string]$Network = "", [string]$OutbreakNetwork = "")
dotnet build src/Outbreak.Engine -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item src/Outbreak.Engine/bin/Release/netstandard2.1/Catan.Engine.dll unity/CatanViewer/Assets/Plugins/Catan.Engine.dll -Force
Copy-Item src/Outbreak.Engine/bin/Release/netstandard2.1/Outbreak.Engine.dll unity/CatanViewer/Assets/Plugins/Outbreak.Engine.dll -Force
Write-Output "Copied Catan.Engine.dll and Outbreak.Engine.dll into unity/CatanViewer/Assets/Plugins"
if ($Network -ne "") {
  New-Item -ItemType Directory -Force unity/CatanViewer/Assets/StreamingAssets | Out-Null
  Copy-Item $Network unity/CatanViewer/Assets/StreamingAssets/catan_nn.bin -Force
  Write-Output "Installed $Network as Assets/StreamingAssets/catan_nn.bin"
}
if ($OutbreakNetwork -ne "") {
  New-Item -ItemType Directory -Force unity/CatanViewer/Assets/StreamingAssets | Out-Null
  Copy-Item $OutbreakNetwork unity/CatanViewer/Assets/StreamingAssets/outbreak_nn.bin -Force
  Write-Output "Installed $OutbreakNetwork as Assets/StreamingAssets/outbreak_nn.bin"
}
