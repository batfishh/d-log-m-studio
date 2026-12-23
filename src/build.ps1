# Rebuilds the app with the C# compiler that ships with Windows. package.ps1 passes -FFmpegZip to make the single-file version.
param([string]$Out = "$PSScriptRoot\..\D-Log M Studio.exe", [string]$FFmpegZip, [string]$FFmpegId)
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$extra = if ($FFmpegZip) { "/resource:$FFmpegZip,ffmpeg.zip", "/resource:$FFmpegId,ffmpeg.id" } else { @() }
& "$net\csc.exe" /nologo /target:winexe /unsafe /platform:x64 /optimize+ "/win32icon:$PSScriptRoot\app.ico" "/out:$Out" "/lib:$net\WPF" `
  /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:UIAutomationTypes.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll `
  "/resource:$PSScriptRoot\Window.xaml,window.xaml" "/resource:$PSScriptRoot\app.ico,app.ico" "/resource:$PSScriptRoot\..\LICENSE,license.txt" @extra `
  "$PSScriptRoot\Engine.cs" "$PSScriptRoot\Bundle.cs" "$PSScriptRoot\Lut.cs" "$PSScriptRoot\Renderer.cs" "$PSScriptRoot\Player.cs" "$PSScriptRoot\Preview.cs" "$PSScriptRoot\App.cs"
exit $LASTEXITCODE
