# SPDX-License-Identifier: GPL-2.0-only
# check-update.ps1 -Setup <setup.exe>: real updates from the public releases,
# through the helper, on a Windows on ARM machine that calls itself a
# TaishanPi 3M for this test. For CI only: it installs drivers.
param([Parameter(Mandatory = $true)][string]$Setup)
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:ProgramW6432 'Rockchip Tools App'
$p = Start-Process -FilePath $Setup -ArgumentList '/S' -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "setup exit $($p.ExitCode)" }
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

Write-Host '--- the tools bundle'
$r = Invoke-Tool update, install, tools
if (-not $r.ok) { Get-Content $log; throw 'tools' }
$r = Invoke-Tool update, check
if ((Get-Item2 $r tools).status -ne 'UpToDate') { throw 'tools are not up to date after the update' }

Write-Host '--- as a TaishanPi 3M'
$bios = 'HKLM:\HARDWARE\DESCRIPTION\System\BIOS'
Set-ItemProperty $bios SystemProductName 'JLCLab (LCKFB) TaishanPi 3M'
Set-ItemProperty $bios BIOSVersion 'rk3576-TaishanPi3M-0.6.3'
$r = Invoke-Tool update, check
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
$r = Invoke-Tool update, install, firmware
if ($r.ok) { throw 'firmware was written' }
exit 0
