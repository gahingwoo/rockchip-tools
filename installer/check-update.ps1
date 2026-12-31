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

$r = Invoke-Tool board
if (-not $r.ok -or $r.data.other_board -or $r.data.open) { throw 'an RK3588 board on this computer, or that is open' }
if ((Invoke-Tool board, setup).error.code -ne 'closed') { throw 'open without being opened' }
Open-Feature 'other-rk3588'
if ((Invoke-Tool board, setup).error.code -ne 'unknown_board') { throw 'set up on a computer that is no RK3588' }
if ((Invoke-Tool board, remove).error.code -ne 'unknown_board') { throw 'removed on a computer that is no RK3588' }
Remove-Item 'HKLM:\SOFTWARE\Rockchip Tools' -Recurse

Write-Host '--- an RK3576 board that is none of ours: closed until opened'
Invoke-AsSystem 'reg add HKLM\SYSTEM\CurrentControlSet\Enum\ACPI\RKCP7402\0 /v DeviceDesc /d x /f || exit /b 1'
Set-Product 'Some Board'
if ((Get-Item2 (Invoke-Tool update, check) drivers).note -ne 'unknown_board') { throw 'drivers for a board of others while that is closed' }
if ((Invoke-Tool update, install, drivers).error.code -ne 'unknown_board') { throw 'not refused as an unknown board' }
if ((Invoke-Tool status).data.chip -ne 'unknown') { throw 'another chip than before while it is closed' }
Open-Feature 'other-rk3576'
$r = Invoke-Tool update, check
if (Get-Item2 $r firmware) { throw 'firmware for a board of others' }
if ((Get-Item2 $r drivers).note -eq 'no_board_in_package') {
    # The released package is from before the list of rk3576.
    if ((Get-Item2 $r drivers).available -or (Invoke-Tool update, install, drivers).error.code -ne 'no_board_in_package') { throw 'offered a package without this board' }
}
elseif ((Get-Item2 $r drivers).status -ne 'Available') { throw 'no drivers for a board of others' }
if ((Invoke-Tool status).data.chip -ne 'rk3576') { throw 'the chip of a board of others' }
Remove-Item 'HKLM:\SOFTWARE\Rockchip Tools' -Recurse
Invoke-AsSystem 'reg delete HKLM\SYSTEM\CurrentControlSet\Enum\ACPI\RKCP7402 /f || exit /b 1'

Write-Host '--- as a TaishanPi 3M'
Set-Product 'JLCLab (LCKFB) TaishanPi 3M'
Set-ItemProperty $Bios BIOSVersion 'rk3576-TaishanPi3M-0.6.3'
$r = Invoke-Tool update, check
if (Get-Item2 $r tools) { throw 'the old bundle is offered beside the program' }
if ((Get-Item2 $r drivers).status -ne 'Available') { throw 'no drivers for the board' }
if ((Get-Item2 $r firmware).status -ne 'Manual') { throw 'the firmware is not left to the PC' }
$before = @(Get-ChildItem "$env:SystemRoot\INF\oem*.inf").Count
$r = Invoke-Tool update, install, drivers
# A package that looks at the chip first does not go into this computer. Then
# nothing may have changed, and what needs the drivers cannot be tested here.
$refused = $r.error.code -eq 'package_refused' -and (Select-String -LiteralPath $log -Pattern 'This computer has no RK3576' -Quiet)
if ($refused) {
    Write-Host '::notice::the driver package refused this computer; the steps with its drivers were left out'
    if (@(Get-ChildItem "$env:SystemRoot\INF\oem*.inf").Count -ne $before) { throw 'a refused package left drivers' }
    if (Test-Path "$dir\packages\drivers") { throw 'a refused package was kept' }
}
elseif (-not $r.ok) { Get-Content $log; throw 'drivers' }
else {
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

Write-Host '--- devices: closed until opened, then for the next restart only'
foreach ($w in @('drivers', 'list'), @('drivers', 'reinstall'), @('drivers', 'off', 'ACPI\RKCP7402\0')) {
    if ((Invoke-Tool $w).error.code -ne 'closed') { throw 'open without being opened' }
}
Open-Feature 'driver-reinstall', 'driver-off'
# Two devices as the firmware of the board would have them, with the drivers just installed.
$enum = 'HKLM\SYSTEM\CurrentControlSet\Enum\ACPI'
$class = 'HKLM\SYSTEM\CurrentControlSet\Control\Class'
$lines = foreach ($d in @('RKCP7402', 'maliwddm', '{4d36e968-e325-11ce-bfc1-08002be10318}'), @('RKCP0D40', 'dwcsdhc', '{4d36e97b-e325-11ce-bfc1-08002be10318}')) {
    $oem = (Select-String -Path "$env:SystemRoot\INF\oem*.inf" -Pattern "ACPI\\$($d[0])\b" -List | Select-Object -First 1).Filename
    if (-not $oem) { throw "no driver for $($d[0])" }
    "reg add `"$class\$($d[2])\9990`" /v InfPath /d $oem /f || exit /b 1"
    "reg add `"$enum\$($d[0])\0`" /v Driver /d `"$($d[2])\9990`" /f || exit /b 1"
    "reg add `"$enum\$($d[0])\0`" /v ClassGUID /d `"$($d[2])`" /f || exit /b 1"
    "reg add `"$enum\$($d[0])\0`" /v ConfigFlags /t REG_DWORD /d 0 /f || exit /b 1"
}
Invoke-AsSystem $lines
function Get-Flags([string]$Id) { (Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Enum\ACPI\$Id\0").ConfigFlags }
$gpu = 'ACPI\RKCP7402\0'
$r = Invoke-Tool drivers, off, $gpu
if (-not $r.ok -or (Get-Flags RKCP7402) -ne 1) { Get-Content $log -Tail 20; throw 'the graphics adapter was not turned off' }
if ((Invoke-Tool drivers, guard).data.off.by -ne 'user') { throw 'not noted as turned off by hand' }
$r = Invoke-Tool drivers, off, 'ACPI\RKCP0D40\0'
if ($r.error.code -ne 'not_allowed' -or (Get-Flags RKCP0D40) -ne 0) { throw 'the host of the disk can be turned off' }
$r = Invoke-Tool drivers, on, $gpu
if (-not $r.ok -or (Get-Flags RKCP7402) -ne 0) { throw 'the graphics adapter was not turned on' }
$r = Invoke-Tool drivers, reinstall, $gpu
if (-not $r.ok -or (Get-Flags RKCP7402) -ne 0x20) { Get-Content $log -Tail 40; throw 'not marked for a reinstall' }
if (-not (Select-String -LiteralPath $log -Pattern 'again, from .*\\packages\\drivers' -Quiet)) { throw 'the package on the disk was not used' }
if (Get-ScheduledTask -TaskName rockchip-tools-devices -ErrorAction SilentlyContinue) { throw 'the task of the devices is left' }
}

Write-Host '--- the graphics guard reads the events of a desktop that ends'
if ((Invoke-Tool drivers, guard).data.dwm_burst) { throw 'a burst on a healthy machine' }
if (-not [Diagnostics.EventLog]::SourceExists('Dwminit')) { [Diagnostics.EventLog]::CreateEventSource('Dwminit', 'Application') }
foreach ($n in 1..5) { [Diagnostics.EventLog]::WriteEntry('Dwminit', "The Desktop Window Manager process has exited. (Process exit code: 0xc00001ad, Restart count: $n, Primary display device ID: made up)", 'Warning', 0) }
$g = (Invoke-Tool drivers, guard).data
if (-not $g.dwm_burst -or $g.open) { throw "guard: $g" }
# Really run, by the setup's own task: this machine has no such adapter, so it only looks.
Open-Feature 'graphics-guard'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$(Split-Path $rktool)\tools\setup\app-setup.ps1" -Do Apply -KeepClosed | Out-Host
$guardLog = "$dir\logs\graphics-guard.log"
for ($n = 0; $n -lt 60 -and -not (Test-Path $guardLog); $n++) { Start-Sleep -Seconds 1 }
Get-Content $guardLog
if (-not (Select-String -LiteralPath $guardLog -Pattern 'start: driver none' -Quiet)) { throw 'the guard did not run' }
if ((Get-ScheduledTask -TaskPath '\Rockchip Tools\' -TaskName 'Graphics guard').Triggers.Count -ne 2) { throw 'the guard has not two triggers' }
# Below, an older version comes, which knows nothing of all this.
Stop-ScheduledTask -TaskPath '\Rockchip Tools\' -TaskName 'Graphics guard'
Unregister-ScheduledTask -TaskPath '\Rockchip Tools\' -TaskName 'Graphics guard' -Confirm:$false
Remove-Item 'HKLM:\SOFTWARE\Rockchip Tools' -Recurse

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
