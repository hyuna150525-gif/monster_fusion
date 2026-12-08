# Builds Builds/MonsterFusion.exe = launcher stub + Builds/MonsterFusion_Windows.zip appended.
# Usage: powershell -ExecutionPolicy Bypass -File Launcher/build_launcher.ps1
$ErrorActionPreference = "Stop"
$here = $PSScriptRoot
$proj = Split-Path $here -Parent
$zip = Join-Path $proj "Builds\MonsterFusion_Windows.zip"
$out = Join-Path $proj "Builds\MonsterFusion.exe"
$stub = Join-Path $here "obj\stub.exe"
$ico = Join-Path $here "obj\icon.ico"
$logo = Join-Path $here "logo.png"
New-Item -ItemType Directory -Force (Join-Path $here "obj") | Out-Null
if (-not (Test-Path $zip)) { throw "zip not found: $zip (run Monster Fusion/7. Build Windows first)" }

# icon: 256/64/48/32/16 PNG entries in one .ico
Add-Type -AssemblyName System.Drawing
$src = [System.Drawing.Image]::FromFile($logo)
$sizes = 256, 64, 48, 32, 16
$pngs = foreach ($s in $sizes) {
  $bmp = New-Object System.Drawing.Bitmap $s, $s
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.InterpolationMode = "HighQualityBicubic"; $g.DrawImage($src, 0, 0, $s, $s); $g.Dispose()
  $ms = New-Object System.IO.MemoryStream; $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
  , $ms.ToArray()
}
$src.Dispose()
$fs = [System.IO.File]::Create($ico); $w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
  $s = $sizes[$i]; $b = if ($s -ge 256) { 0 } else { $s }
  $w.Write([byte]$b); $w.Write([byte]$b); $w.Write([byte]0); $w.Write([byte]0)
  $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$off)
  $off += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Close()

# compile stub with the csc.exe that ships with Windows (.NET Framework 4)
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /platform:x64 /optimize+ "/out:$stub" "/win32icon:$ico" `
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll `
  (Join-Path $here "Launcher.cs")
if ($LASTEXITCODE -ne 0) { throw "csc failed" }

# stub + zip + [int64 zip offset] + "MFPAYLD1"
$o = [System.IO.File]::Create($out)
$sb = [System.IO.File]::ReadAllBytes($stub); $o.Write($sb, 0, $sb.Length)
$z = [System.IO.File]::OpenRead($zip); $z.CopyTo($o, 4MB); $z.Close()
$tail = [BitConverter]::GetBytes([int64]$sb.Length) + [System.Text.Encoding]::ASCII.GetBytes("MFPAYLD1")
$o.Write([byte[]]$tail, 0, 16); $o.Close()
"OK $out  $([math]::Round((Get-Item $out).Length / 1MB)) MB"
