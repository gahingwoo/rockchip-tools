# SPDX-License-Identifier: GPL-2.0-only
# check-install.ps1 -Setup <setup.exe>: install without questions, start the
# window, look at what it loaded, uninstall, and look for what is left.
# For CI only: it installs on the machine it runs on.
param([Parameter(Mandatory = $true)][string]$Setup)
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:ProgramW6432 'Rockchip Tools App'
$lnk = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\Rockchip Tools.lnk'
$arp = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\RockchipToolsApp'

$p = Start-Process -FilePath $Setup -ArgumentList '/S' -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "setup exit $($p.ExitCode)" }
foreach ($f in "$dir\RockchipTools.exe", "$dir\rktool-helper.exe", "$dir\uninstall.exe", $lnk) {
    if (-not (Test-Path -LiteralPath $f)) { throw "missing after the install: $f" }
}
Get-ItemProperty $arp | Format-List DisplayName, DisplayVersion, EstimatedSize

# The helper starts, and refuses what it does not know (exit 2).
& "$dir\rktool-helper.exe" no such command
if ($LASTEXITCODE -ne 2) { throw "helper: exit $LASTEXITCODE" }

$app = Start-Process -FilePath "$dir\RockchipTools.exe" -PassThru
Start-Sleep -Seconds 10
$app.Refresh()
if ($app.HasExited) {
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 2; StartTime = (Get-Date).AddMinutes(-2) } -ErrorAction SilentlyContinue | Format-List ProviderName, Message
    throw "the window ended by itself, exit $($app.ExitCode)"
}
Write-Host "Running after 10 s, window title: '$($app.MainWindowTitle)'"
if ($app.MainWindowHandle -eq 0) { throw 'no window' }

# A fresh Windows has no .NET, no Windows App runtime and no Visual C++
# runtime: every library has to be the app's own or part of Windows.
$bad = @()
foreach ($m in $app.Modules) {
    $own = $m.FileName.StartsWith("$dir\", [StringComparison]::OrdinalIgnoreCase)
    $win = $m.FileName.StartsWith("$env:SystemRoot\", [StringComparison]::OrdinalIgnoreCase)
    $vc = $m.ModuleName -match '^(vcruntime|msvcp|concrt|vccorlib|mfc)\d+'
    if (-not $own -and (-not $win -or $vc)) { $bad += $m.FileName }
}
if ($bad) { $bad | Write-Host; throw 'the window uses libraries a fresh Windows does not have' }

# Uninstall while it runs: that has to close it.
Start-Process -FilePath "$dir\uninstall.exe" -ArgumentList '/S' -Wait
for ($n = 0; $n -lt 60 -and ((Test-Path -LiteralPath $dir) -or (Test-Path $arp)); $n++) { Start-Sleep -Seconds 1 }
$left = @()
foreach ($f in $dir, $lnk, $arp) { if (Test-Path -LiteralPath $f) { $left += $f } }
if (Get-Process -Name RockchipTools -ErrorAction SilentlyContinue) { $left += 'the running window' }
if ($left) { Get-ChildItem -LiteralPath $dir -Recurse -ErrorAction SilentlyContinue | Select-Object -First 20 | Out-Host; throw "left after the uninstall: $($left -join ', ')" }
Write-Host 'Uninstalled, nothing left.'
