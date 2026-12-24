# SPDX-License-Identifier: GPL-2.0-only
# check-update.ps1 -Setup <setup.exe>: real updates from the public releases,
# through the helper, on a Windows on ARM machine that calls itself a
# TaishanPi 3M for this test. For CI only: it installs drivers.
param([Parameter(Mandatory = $true)][string]$Setup, [Parameter(Mandatory = $true)][string]$Old)
. "$PSScriptRoot\check-common.ps1"
Install-App $Setup
$rktool = "$dir\versions\$((Get-Content "$dir\app.json" -Raw | ConvertFrom-Json).current)\rktool.exe"
$log = "$dir\logs\update.log"

function Invoke-Tool([string[]]$Words) {
    Write-Host "> rktool $Words"
    $o = & $rktool @Words
    Write-Host $o
    $r = $o | ConvertFrom-Json
    if ($r.error.code -eq 'rate_limited') { Write-Host 'GitHub asks this runner to wait; nothing was tested.'; exit 0 }
    $r
}
function Get-Item2($r, [string]$id) { $r.data.updates | Where-Object id -eq $id }

Write-Host '--- a computer that is no board'
$r = Invoke-Tool update, check
if ((Get-Item2 $r drivers).note -ne 'unknown_board') { throw 'drivers for an unknown board' }
if (Get-Item2 $r firmware) { throw 'firmware for an unknown board' }
$r = Invoke-Tool update, install, drivers
if ($r.ok) { throw 'installed drivers on an unknown board' }

Write-Host '--- as a TaishanPi 3M'
Set-Product 'JLCLab (LCKFB) TaishanPi 3M'
Set-ItemProperty $Bios BIOSVersion 'rk3576-TaishanPi3M-0.6.3'
$r = Invoke-Tool update, check
if (Get-Item2 $r tools) { throw 'the old bundle is offered beside the program' }
if ((Get-Item2 $r drivers).status -ne 'Available') { throw 'no drivers for the board' }
if ((Get-Item2 $r firmware).status -ne 'Manual') { throw 'the firmware is not left to the PC' }
$before = @(Get-ChildItem "$env:SystemRoot\INF\oem*.inf").Count
$r = Invoke-Tool update, install, drivers
if (-not $r.ok) { Get-Content $log; throw 'drivers' }
Write-Host "$(@(Get-ChildItem "$env:SystemRoot\INF\oem*.inf").Count - $before) driver packages added"
$r = Invoke-Tool update, check
Write-Host 'update.log:'
Get-Content $log -Tail 15
if ((Get-Item2 $r drivers).status -notin 'UpToDate', 'RestartPending') { throw 'drivers are not up to date after the update' }
# Staged only: a driver of the running desktop must not change before the restart.
$calls = Select-String -LiteralPath "$Dir\packages\drivers\install-online.ps1" -Pattern '^\s*[^#\s].*/add-driver'
if (-not $calls -or ($calls | Where-Object { $_.Line -match '/install' })) { throw "the driver package installs live: $calls" }
Assert-Installed (Split-Path (Split-Path $rktool) -Leaf) $false $false
$r = Invoke-Tool update, install, firmware
if ($r.ok) { throw 'firmware was written' }

Write-Host '--- the Wi-Fi fix, on a machine without a Wi-Fi chip'
foreach ($w in @('fix', 'wifi', 'check'), @('fix', 'wifi')) {
    $r = Invoke-Tool $w
    if ($r.data.status -ne 'no-chip') { Get-Content $log -Tail 5; throw 'the Wi-Fi script did not say no-chip' }
}

Write-Host '--- the program itself: 0.0.1 takes the newest pre-release'
$user = Join-Path $env:LOCALAPPDATA 'Rockchip Tools'
Copy-Item "$dir\versions\$((Get-Content "$dir\app.json" -Raw | ConvertFrom-Json).current)" "$dir\versions\0.0.1" -Recurse
Copy-Item "$Old\*.exe" "$dir\versions\0.0.1" -Force
'{"current":"0.0.1","previous":null,"id":"test"}' | Set-Content "$dir\app.json" -Encoding ascii
'{"pre_releases":true}' | Set-Content "$user\update-options.json" -Encoding ascii
$rktool = "$dir\versions\0.0.1\rktool.exe"
$r = Invoke-Tool update, check
if (-not (Get-Item2 $r app).available) {
    # Only until the first build of main with the new file names is out.
    Write-Host '::warning::no release has a file for this program yet; the update of the program itself was not tested'
    exit 0
}
$r = Invoke-Tool update, install, app
if (-not $r.ok) { Get-Content $log -Tail 40; throw 'app' }
$state = Get-Content "$dir\app.json" -Raw | ConvertFrom-Json
if ($state.current -ne $r.data.installed -or $state.previous -ne '0.0.1') { throw "app.json: $state" }
# A board now: the update brings the monitor, the NPU tools and the entry too.
Assert-Installed $r.data.installed $true $true
Stop-Process -Name rk-monitor -Force -ErrorAction SilentlyContinue
# The new version shows its window, or the starter goes back to the old one.
$s = Start-Process "$dir\RockchipTools.exe" -PassThru
if (-not $s.WaitForExit(120000)) { throw 'the starter does not end' }
Start-Sleep -Seconds 5
$run = @(Get-Process RockchipTools | ForEach-Object Path)
Write-Host "running: $run"
if ($run.Count -ne 1) { throw 'not one window' }

Write-Host '--- a new version that does not start'
Stop-Process -Name RockchipTools -Force
$bad = "$dir\versions\9.9.9"
New-Item -ItemType Directory $bad | Out-Null
Copy-Item "$env:SystemRoot\System32\where.exe" "$bad\RockchipTools.exe"
'{"current":"9.9.9","previous":"0.0.1","id":"bad"}' | Set-Content "$dir\app.json" -Encoding ascii
$s = Start-Process "$dir\RockchipTools.exe" -PassThru
if (-not $s.WaitForExit(120000)) { throw 'the starter does not end' }
Start-Sleep -Seconds 5
$run = @(Get-Process RockchipTools | ForEach-Object Path)
if ("$run" -ne "$dir\versions\0.0.1\RockchipTools.exe") { throw "after a bad version runs: $run" }
Write-Host 'the starter went back to the old version'
Uninstall-App
Assert-Gone
exit 0
