# Makes the two downloads in "dist": a single .exe with FFmpeg inside, and a zip with app + FFmpeg + source + licenses. Usage: package.ps1 [-Version 1.0.0]
param([string]$Version = '1.0.0')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
& "$PSScriptRoot\build.ps1"; if ($LASTEXITCODE) { throw 'Build failed. Close the app if it is open, then try again.' }

$bin = Split-Path (Get-Command ffmpeg.exe).Source; $ff = Split-Path $bin
foreach ($f in "$bin\ffmpeg.exe", "$bin\ffprobe.exe", "$ff\LICENSE", "$ff\README.txt") { if (!(Test-Path -LiteralPath $f)) { throw "Missing $f. Install FFmpeg with: winget install Gyan.FFmpeg" } }

$dist = "$root\dist"; $name = "D-Log M Studio"; $out = "$dist\$name"; $zip = "$dist\D-Log-M-Studio-$Version.zip"
if (Test-Path $out) { Remove-Item -Recurse -Force $out }; if (Test-Path $zip) { Remove-Item $zip }
New-Item -ItemType Directory -Force "$out\ffmpeg", "$out\src" | Out-Null
Copy-Item "$root\D-Log M Studio.exe", "$root\LICENSE", "$PSScriptRoot\START HERE.txt" $out
Copy-Item "$PSScriptRoot\*.cs", "$PSScriptRoot\*.ps1", "$PSScriptRoot\Window.xaml", "$PSScriptRoot\app.ico", "$PSScriptRoot\START HERE.txt" "$out\src"
Copy-Item "$bin\ffmpeg.exe", "$bin\ffprobe.exe", "$ff\LICENSE", "$ff\README.txt" "$out\ffmpeg"

# DJI's LUT is not ours to share, so refuse to ship any LUT.
if (Get-ChildItem $out -Recurse -Filter *.cube) { throw 'A .cube file got into the package.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem

# Single file. The compressed FFmpeg is kept in dist, so later builds are quick.
$id = (Get-FileHash "$bin\ffmpeg.exe").Hash.Substring(0, 12); $inner = "$dist\ffmpeg-$id.zip"; $one = "$dist\D-Log-M-Studio.exe"
if (!(Test-Path $inner)) { [IO.Compression.ZipFile]::CreateFromDirectory("$out\ffmpeg", "$inner.tmp", 'Optimal', $false); Move-Item "$inner.tmp" $inner }
[IO.File]::WriteAllText("$dist\ffmpeg.id", $id)
& "$PSScriptRoot\build.ps1" -Out $one -FFmpegZip $inner -FFmpegId "$dist\ffmpeg.id"; if ($LASTEXITCODE) { throw 'Single-file build failed.' }

[IO.Compression.ZipFile]::CreateFromDirectory($out, $zip, 'Optimal', $true)
Remove-Item -Recurse -Force $out
foreach ($f in $one, $zip) { "$f  $([math]::Round((Get-Item $f).Length / 1MB)) MB  SHA-256 $((Get-FileHash $f).Hash)" }
