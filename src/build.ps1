# Rebuilds the app with the C# compiler that ships with Windows.
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$net\csc.exe" /nologo /target:winexe /unsafe /platform:x64 /optimize+ "/win32icon:$PSScriptRoot\app.ico" "/out:$PSScriptRoot\..\D-Log M Studio.exe" "/lib:$net\WPF" `
  /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:UIAutomationTypes.dll /r:System.Windows.Forms.dll `
  "/resource:$PSScriptRoot\Window.xaml,window.xaml" "/resource:$PSScriptRoot\app.ico,app.ico" `
  "$PSScriptRoot\Engine.cs" "$PSScriptRoot\Lut.cs" "$PSScriptRoot\Renderer.cs" "$PSScriptRoot\Player.cs" "$PSScriptRoot\Preview.cs" "$PSScriptRoot\App.cs"
exit $LASTEXITCODE
