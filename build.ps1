# Builds HallowUpdates.exe with the C# compiler that ships with Windows (.NET Framework 4.8, C# 5) - nothing to install.
#   .\build.ps1          the app
#   .\build.ps1 -Tests   also tests\UpdatesTests.exe: the winget table parser on real and hand-made fixtures (truncated names, unicode /
#                        wide characters, explicit-targeting / pins / unknown sections, no updates, errors), agreement detection (never
#                        accepted by itself), result classification from exit codes / messages, the update queue (one at a time,
#                        pause / cancel between apps, waits for games), the ignore list, the Hallow-apps section from a fake Setup JSON,
#                        the daily-check rules, pipe / status (counts only). Everything runs on FAKE runners - winget is never started.
param([switch]$Tests)
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$src = Join-Path $PSScriptRoot 'src'
$out = Join-Path $PSScriptRoot 'HallowUpdates.exe'
$refs = "$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll", "$wpf\UIAutomationProvider.dll", "$wpf\UIAutomationTypes.dll", "$fw\System.Xaml.dll",
    "$fw\System.Drawing.dll", "$fw\System.Runtime.Serialization.dll", "$fw\System.Core.dll", "$fw\Microsoft.CSharp.dll",
    "$fw\System.IO.Compression.dll", "$fw\System.IO.Compression.FileSystem.dll", "$fw\System.Web.Extensions.dll", "$fw\System.Windows.Forms.dll"
# app.manifest: per-monitor DPI aware v2, runs as the user (asInvoker) - Hallow Updates never asks for admin; winget does, per installer
$common = @('/nologo', '/optimize+', '/langversion:5', '/codepage:65001', "/win32icon:$src\hallow.ico", "/win32manifest:$src\app.manifest",
    "/resource:$src\Theme.xaml,HallowUpdates.Theme.xaml", "/resource:$src\hallow.ico,HallowUpdates.hallow.ico") + ($refs | ForEach-Object { "/reference:$_" })
$files = Get-ChildItem $src -Filter *.cs | ForEach-Object FullName
& "$fw\csc.exe" @($common + @('/target:winexe', "/out:$out", '/main:HallowUpdates.Program') + $files)
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
"Built $out ($([math]::Round((Get-Item $out).Length / 1KB)) KB)"
if ($Tests) {
    $t = Join-Path $PSScriptRoot 'tests\UpdatesTests.exe'
    $testFiles = @(Get-ChildItem (Join-Path $PSScriptRoot 'tests') -Filter *.cs | ForEach-Object FullName)
    & "$fw\csc.exe" @($common + @('/target:exe', "/out:$t", '/main:HallowUpdates.Tests.Run') + $files + $testFiles)
    if ($LASTEXITCODE -ne 0) { throw "Test build failed" }
    "Built $t"
}
