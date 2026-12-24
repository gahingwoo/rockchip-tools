# SPDX-License-Identifier: GPL-2.0-only
# check-upgrade.ps1 -Setup <setup.exe> -Bundle <zip or folder>: the older bundle
# of woa-rockchip is installed on a "board"; Rockchip Tools takes its place, once,
# with every setting of the monitor; the uninstall leaves nothing. For CI only.
param(
    [Parameter(Mandatory = $true)][string]$Setup,
    [Parameter(Mandatory = $true)][string]$Bundle,
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Product = 'JLCLab (LCKFB) TaishanPi 3M',
    # the package has NPU tools and the board has an NPU driver
    [bool]$Npu,
    # the programs of the old bundle run on this machine
    [switch]$Runs
)
. "$PSScriptRoot\check-common.ps1"
Write-Host "=== $(Split-Path $Bundle -Leaf) on $Product"
Set-Product $Product
$src = $Bundle
if ($Bundle -like '*.zip') {
    $src = Join-Path $env:RUNNER_TEMP ('old-' + [IO.Path]::GetFileNameWithoutExtension($Bundle))
    Expand-Archive $Bundle $src -Force
    $src = (Get-ChildItem $src -Directory)[0].FullName
}
& "$src\install.cmd" /quiet /nostart | Out-Host
if ($LASTEXITCODE -ne 0) { throw "the bundle's install.cmd: exit $LASTEXITCODE" }
$old = if (Test-Path "$OldDir\rk-monitor.exe") { $OldDir } else { $Dir }
Get-Entries | Format-Table DisplayName, DisplayVersion | Out-Host

# What a user and an administrator chose.
New-Item $MonitorKey -Force | Out-Null
$settings = @{ WidgetX = 210; WidgetY = 130; WidgetClickThrough = 0; AutoSwitchHeadphones = 0 }
foreach ($k in $settings.Keys) { Set-ItemProperty $MonitorKey $k $settings[$k] -Type DWord }
$logon = Get-Tasks | Where-Object TaskName -like '*Monitor'
Disable-ScheduledTask -InputObject $logon | Out-Null
$before = if ($Runs) { Get-WidgetPlace "$old\rk-monitor.exe" }
Write-Host "the widget of the old bundle: $before"

# Maskrom Studio's folder, as its woa-desktop-tools.ps1 makes it, in Chinese.
$zh = Join-Path $Desk ('RK3576 ' + [char]0x5DE5 + [char]0x5177)
New-Item -ItemType Directory $zh | Out-Null
$sh = New-Object -ComObject WScript.Shell
foreach ($s in @('selftest', 'powershell.exe', '-File "C:\Windows\Setup\Scripts\woa-selftest.ps1" -Now'), @('monitor', "$old\rk-monitor.exe", ''),
               @('ssh', 'powershell.exe', '-File "C:\Windows\Setup\Scripts\woa-ssh-fix.ps1"')) {
    $l = $sh.CreateShortcut("$Desk\$($s[0]).lnk"); $l.TargetPath = $s[1]; $l.Arguments = $s[2]; $l.Save()
    Move-Item "$Desk\$($s[0]).lnk" $zh
}
"[InternetShortcut]`r`nURL=https://github.com/gahingwoo/maskrom-studio/blob/main/docs/use.md" | Set-Content "$zh\guide.url" -Encoding ascii

Install-App $Setup
Assert-Installed $Version $true $Npu
if (-not (Test-Path "$Desk\Rockchip Tools.lnk")) { throw 'no shortcut in place of the desktop folder' }
foreach ($k in $settings.Keys) {
    if ((Get-ItemProperty $MonitorKey).$k -ne $settings[$k]) { throw "the monitor's $k is gone" }
}
if ((Get-Tasks | Where-Object TaskName -eq 'Rockchip Monitor').State -ne 'Disabled') { throw 'the logon task that was turned off is on again' }
$after = Get-WidgetPlace "$Dir\rk-monitor.exe"
Write-Host "the widget now: $after"
if ($before -and $after -ne $before) { throw "the widget moved from $before to $after" }
if ($after -ne '210,130') { Write-Host "::warning::the widget is at '$after' on this machine, not at 210,130" }

Uninstall-App
Assert-Gone
