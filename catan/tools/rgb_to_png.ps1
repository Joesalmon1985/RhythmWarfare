# Converts the raw picture written by the explicit test WorldMapPicture.Picture (geography.rgb + geography.size) to PNG.
# Usage: powershell -File tools/rgb_to_png.ps1 <folder with geography.rgb> <out.png> [cropX cropY cropW cropH cropOut.png]
param([string]$Dir, [string]$Out, [int]$CX = -1, [int]$CY = 0, [int]$CW = 0, [int]$CH = 0, [string]$CropOut = "")
Add-Type -AssemblyName System.Drawing
$size = (Get-Content "$Dir\geography.size").Split(" "); $w = [int]$size[0]; $h = [int]$size[1]
$bytes = [IO.File]::ReadAllBytes("$Dir\geography.rgb")
$bmp = New-Object System.Drawing.Bitmap $w, $h, ([System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
$data = $bmp.LockBits((New-Object System.Drawing.Rectangle 0, 0, $w, $h), [System.Drawing.Imaging.ImageLockMode]::WriteOnly, $bmp.PixelFormat)
$row = New-Object byte[] $data.Stride
for ($y = 0; $y -lt $h; $y++) {
  for ($x = 0; $x -lt $w; $x++) { $k = ($y * $w + $x) * 3; $row[$x*3] = $bytes[$k+2]; $row[$x*3+1] = $bytes[$k+1]; $row[$x*3+2] = $bytes[$k] }
  [Runtime.InteropServices.Marshal]::Copy($row, 0, [IntPtr]($data.Scan0.ToInt64() + $y * $data.Stride), $data.Stride)
}
$bmp.UnlockBits($data)
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
if ($CX -ge 0) { $bmp.Clone((New-Object System.Drawing.Rectangle $CX, $CY, $CW, $CH), $bmp.PixelFormat).Save($CropOut, [System.Drawing.Imaging.ImageFormat]::Png) }
