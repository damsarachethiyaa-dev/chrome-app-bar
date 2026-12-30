# Builds Chrome App Bar and its installer with the C# compiler that ships with Windows.
#   app\ChromeAppBar.exe            the program
#   dist\Chrome App Bar Setup.exe   the installer (the program packed inside)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$fw = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
$out = Join-Path $here 'ChromeAppBar.exe'
$ico = Join-Path $here 'icon.ico'

& (Join-Path $here 'icons.ps1')

$wpf = "/r:$fw\WPF\PresentationFramework.dll", "/r:$fw\WPF\PresentationCore.dll", "/r:$fw\WPF\WindowsBase.dll", "/r:$fw\WPF\UIAutomationTypes.dll",
    '/r:System.Xaml.dll', '/r:Microsoft.CSharp.dll', '/r:System.Core.dll'
$sources = 'Program.cs', 'Bars.cs', 'Cover.cs', 'Native.cs', 'Prefs.cs', 'Icons.cs', 'SettingsWindow.cs' | ForEach-Object { Join-Path $here $_ }
& "$fw\csc.exe" /nologo /target:winexe /optimize+ "/out:$out" "/win32icon:$ico" "/win32manifest:$here\app.manifest" `
    "/resource:$here\tray-white.ico,tray-white.ico" "/resource:$here\tray-black.ico,tray-black.ico" `
    @wpf /r:System.Windows.Forms.dll /r:System.Drawing.dll @sources
if ($LASTEXITCODE -ne 0) { throw "compile failed ($LASTEXITCODE)" }
"built $out"

if ($args -contains '-AppOnly') { return }
$setup = Join-Path $here 'ChromeAppBarSetup.exe'
& "$fw\csc.exe" /nologo /target:winexe /optimize+ "/out:$setup" "/win32icon:$ico" "/win32manifest:$here\setup.manifest" `
    "/resource:$out,app.exe" "/resource:$ico,icon.ico" `
    @wpf "$here\Setup.cs" "$here\Prefs.cs" "$here\Icons.cs"
if ($LASTEXITCODE -ne 0) { throw "setup compile failed ($LASTEXITCODE)" }
$dist = Join-Path (Split-Path $here) 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
Copy-Item $setup (Join-Path $dist 'Chrome App Bar Setup.exe') -Force
"built $(Join-Path $dist 'Chrome App Bar Setup.exe')"
