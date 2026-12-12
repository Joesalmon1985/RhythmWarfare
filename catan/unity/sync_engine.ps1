# Build the engines in Release and copy them into the Unity viewer. Run from the catan/ folder.
# Optional: -Network path\to\network.bin installs a trained CATAN network as the viewer's "nn" AI;
#           -OutbreakNetwork path\to\outbreak.bin installs a trained Outbreak network;
#           -CombinedNetwork path\to\combined.bin installs a trained CATAN + Outbreak network;
#           -CradleNetwork path\to\cradle.bin installs a trained Cradle network.
param([string]$Network = "", [string]$OutbreakNetwork = "", [string]$CombinedNetwork = "", [string]$CradleNetwork = "")
dotnet build src/Combined.Engine -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
dotnet build src/World.Layout -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$B = "src/Combined.Engine/bin/Release/netstandard2.1"
Copy-Item $B/Catan.Engine.dll unity/CatanViewer/Assets/Plugins/Catan.Engine.dll -Force
Copy-Item $B/Outbreak.Engine.dll unity/CatanViewer/Assets/Plugins/Outbreak.Engine.dll -Force
Copy-Item $B/CatanOutbreak.Engine.dll unity/CatanViewer/Assets/Plugins/CatanOutbreak.Engine.dll -Force
Copy-Item src/World.Layout/bin/Release/netstandard2.1/CatanOutbreak.World.dll unity/CatanViewer/Assets/Plugins/CatanOutbreak.World.dll -Force
Write-Output "Copied Catan.Engine.dll, Outbreak.Engine.dll, CatanOutbreak.Engine.dll and CatanOutbreak.World.dll (3D world layout) into unity/CatanViewer/Assets/Plugins"
dotnet build src/Cradle.Engine -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item src/Cradle.Engine/bin/Release/netstandard2.1/Cradle.Engine.dll unity/CatanViewer/Assets/Plugins/Cradle.Engine.dll -Force
Write-Output "Copied Cradle.Engine.dll"
dotnet build src/Trio.Engine -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item src/Trio.Engine/bin/Release/netstandard2.1/Trio.Engine.dll unity/CatanViewer/Assets/Plugins/Trio.Engine.dll -Force
Write-Output "Copied Trio.Engine.dll (CATAN + Outbreak + Cradle)"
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
if ($CombinedNetwork -ne "") {
  New-Item -ItemType Directory -Force unity/CatanViewer/Assets/StreamingAssets | Out-Null
  Copy-Item $CombinedNetwork unity/CatanViewer/Assets/StreamingAssets/combined_nn.bin -Force
  Write-Output "Installed $CombinedNetwork as Assets/StreamingAssets/combined_nn.bin"
}
if ($CradleNetwork -ne "") {
  New-Item -ItemType Directory -Force unity/CatanViewer/Assets/StreamingAssets | Out-Null
  Copy-Item $CradleNetwork unity/CatanViewer/Assets/StreamingAssets/cradle_nn.bin -Force
  Write-Output "Installed $CradleNetwork as Assets/StreamingAssets/cradle_nn.bin"
}
