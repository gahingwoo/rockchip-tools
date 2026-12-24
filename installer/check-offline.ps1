# SPDX-License-Identifier: GPL-2.0-only
# check-offline.ps1 -Zip <zip>: offline-install.cmd against a stand-in Windows,
# then the same files on this machine with the first-boot step as SYSTEM.
# For CI only.
param([Parameter(Mandatory = $true)][string]$Zip, [Parameter(Mandatory = $true)][string]$Version, [bool]$Npu)
. "$PSScriptRoot\check-common.ps1"
$work = Join-Path $env:RUNNER_TEMP 'offline'
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
Expand-Archive $Zip "$work\zip"
$top = @(Get-ChildItem "$work\zip")
if ($top.Count -ne 1 -or -not (Test-Path "$($top[0].FullName)\offline-install.cmd")) { throw "the zip has no single folder with offline-install.cmd: $top" }
$cmd = "$($top[0].FullName)\offline-install.cmd"

$root = "$work\img"
& $cmd | Out-Host
if ($LASTEXITCODE -ne 1) { throw "no arguments: exit $LASTEXITCODE" }
& $cmd $root | Out-Host
if ($LASTEXITCODE -ne 2) { throw "no Windows: exit $LASTEXITCODE" }
New-Item -ItemType Directory -Force "$root\Windows\System32\config", "$root\Program Files\Rockchip Tools" | Out-Null
'old' | Set-Content "$root\Program Files\Rockchip Tools\rk-monitor.exe"
# An empty hive stands for the image's SOFTWARE, with a bundle's entry in it.
reg add 'HKCU\Software\RkToolsSeed\Microsoft\Windows\CurrentVersion\Uninstall\RK3576Tools' /v DisplayName /d 'Rockchip Tools' /f | Out-Null
reg save HKCU\Software\RkToolsSeed "$root\Windows\System32\config\SOFTWARE" /y | Out-Null
reg delete HKCU\Software\RkToolsSeed /f | Out-Null
foreach ($n in 1, 2) {
    & $cmd "$root\" /hook | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "offline-install.cmd: exit $LASTEXITCODE" }
}
$d = "$root\Program Files\Rockchip Tools"
foreach ($f in 'RockchipTools.exe', 'uninstall.exe', 'app.json', 'setup\firstboot.cmd', 'setup\app-setup.ps1', "versions\$Version\RockchipTools.exe", "versions\$Version\tools\setup\app-setup.ps1") {
    if (-not (Test-Path "$d\$f")) { throw "offline: no $f" }
}
if (Test-Path "$d\rk-monitor.exe") { throw 'offline: a file of the old bundle stayed' }
if ((Get-Content "$d\app.json" -Raw | ConvertFrom-Json).current -ne $Version) { throw 'offline: app.json' }
if ((Get-Content "$root\Windows\Setup\Scripts\SetupComplete.cmd" -Raw) -notmatch [regex]::Escape('call "%ProgramFiles%\Rockchip Tools\setup\firstboot.cmd"')) { throw 'offline: SetupComplete.cmd' }
reg load HKLM\RKTEST "$root\Windows\System32\config\SOFTWARE" | Out-Null
try {
    reg query HKLM\RKTEST /s
    $u = Get-Item 'HKLM:\RKTEST\Microsoft\Windows\CurrentVersion\Uninstall\RockchipTools'
    if ($u.GetValue('UninstallString', $null, 'DoNotExpandEnvironmentNames') -ne '"%ProgramFiles%\Rockchip Tools\uninstall.exe"') { throw 'offline: UninstallString' }
    if ($u.GetValue('DisplayVersion') -ne $Version) { throw 'offline: DisplayVersion' }
    if (Test-Path 'HKLM:\RKTEST\Microsoft\Windows\CurrentVersion\Uninstall\RK3576Tools') { throw 'offline: two entries' }
    $u.Close()
} finally {
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    reg unload HKLM\RKTEST | Out-Null
}

Write-Host '--- the first boot, as SYSTEM'
Set-Product 'JLCLab (LCKFB) TaishanPi 3M'
Copy-Item $d $Dir -Recurse
New-Item 'HKLM:\SOFTWARE\RK3576' -Force | New-ItemProperty -Name FirstBootPending -Value 1 -PropertyType DWord | Out-Null
$a = New-ScheduledTaskAction -Execute 'cmd.exe' -Argument "/d /c call `"$Dir\setup\firstboot.cmd`""
Register-ScheduledTask -TaskName rktools-firstboot -Action $a -Principal (New-ScheduledTaskPrincipal -UserId SYSTEM -LogonType ServiceAccount -RunLevel Highest) -Force | Out-Null
Start-ScheduledTask -TaskName rktools-firstboot
do { Start-Sleep -Seconds 2 } while ((Get-ScheduledTaskInfo -TaskName rktools-firstboot).LastTaskResult -in 0x41301, 0x41303)
$r = (Get-ScheduledTaskInfo -TaskName rktools-firstboot).LastTaskResult
Unregister-ScheduledTask -TaskName rktools-firstboot -Confirm:$false
Get-Content "$env:ProgramData\Rockchip Tools\firstboot.log" | Out-Host
if ($r -ne 0) { throw "first boot: $r" }
Assert-Installed $Version $true $Npu
if (-not (Test-Path "$Desk\Rockchip Tools.lnk")) { throw 'no shortcut on the desktop' }
if ($null -ne (Get-ItemProperty 'HKLM:\SOFTWARE\RK3576').PSObject.Properties['FirstBootPending']) { throw 'FirstBootPending is still there' }
if ((Get-ItemProperty 'HKLM:\SOFTWARE\RK3576\Monitor').Widget -ne 1) { throw 'the widget is not on' }
Uninstall-App
Assert-Gone
