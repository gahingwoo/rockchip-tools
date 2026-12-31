# SPDX-License-Identifier: GPL-2.0-only
# Shared by the check-*.ps1 scripts. For CI only: they install on the machine
# they run on, and make it call itself a board.
$ErrorActionPreference = 'Stop'
$Dir     = Join-Path $env:ProgramW6432 'Rockchip Tools'
$OldDir  = Join-Path $env:ProgramW6432 'RK3576'
$Menu    = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs'
$Desk    = [Environment]::GetFolderPath('CommonDesktopDirectory')
$User    = Join-Path $env:LOCALAPPDATA 'Rockchip Tools'
$SetupLog = Join-Path $env:ProgramData 'Rockchip Tools\setup.log'
$Bios    = 'HKLM:\HARDWARE\DESCRIPTION\System\BIOS'
$Uninstall = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall'
$MonitorKey = 'HKCU:\Software\RK3576\Monitor'

function Set-Product([string]$Name) { Set-ItemProperty $Bios SystemProductName $Name }

# Runs a program with a window of its own to the end and returns its exit code.
function Invoke-Program([string]$File, [string[]]$Words) {
    $p = Start-Process -FilePath $File -ArgumentList $Words -PassThru
    if (-not $p.WaitForExit(600000)) { throw "$File does not end" }
    $p.ExitCode
}
function Install-App([string]$Setup, [int]$Expect = 0, [string[]]$Words = @('/S', '/KEEPCLOSED')) {
    $c = Invoke-Program $Setup $Words
    if ($c -ne $Expect) { Get-Content $SetupLog -Tail 60 -ErrorAction SilentlyContinue | Out-Host; throw "setup exit $c, not $Expect" }
}
# The uninstaller copies itself away and goes on from there.
function Uninstall-App {
    Start-Process -FilePath "$Dir\uninstall.exe" -ArgumentList '/S' -Wait
    for ($n = 0; $n -lt 120 -and (Test-Path -LiteralPath $Dir); $n++) { Start-Sleep -Seconds 1 }
    Start-Sleep -Seconds 2
}
function Get-Entries {
    Get-ChildItem $Uninstall -ErrorAction SilentlyContinue | Get-ItemProperty -ErrorAction SilentlyContinue |
        Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -match 'Rockchip|RK3576' }
}
function Get-MachinePath { (Get-Item 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment').GetValue('Path', '', 'DoNotExpandEnvironmentNames') }
function Get-Tasks { @(Get-ScheduledTask -ErrorAction SilentlyContinue | Where-Object { $_.TaskPath -in '\Rockchip Tools\', '\RK3576\' }) }

# Runs lines of a .cmd as SYSTEM, which alone may write below Enum.
function Invoke-AsSystem([string[]]$Lines) {
    $f = 'C:\Users\Public\as-system.cmd'
    @('@echo off') + $Lines | Set-Content $f -Encoding ascii
    $a = New-ScheduledTaskAction -Execute 'cmd.exe' -Argument "/d /c $f"
    Register-ScheduledTask -TaskName rktools-as-system -Action $a -Principal (New-ScheduledTaskPrincipal -UserId SYSTEM -LogonType ServiceAccount -RunLevel Highest) -Force | Out-Null
    Start-ScheduledTask -TaskName rktools-as-system
    do { Start-Sleep -Milliseconds 500 } while ((Get-ScheduledTaskInfo -TaskName rktools-as-system).LastTaskResult -in 0x41301, 0x41303)
    $r = (Get-ScheduledTaskInfo -TaskName rktools-as-system).LastTaskResult
    Unregister-ScheduledTask -TaskName rktools-as-system -Confirm:$false
    Remove-Item $f
    if ($r -ne 0) { throw "as SYSTEM: $r" }
}
function Open-Feature([string[]]$Names) {
    New-Item 'HKLM:\SOFTWARE\Rockchip Tools\Features' -Force | Out-Null
    foreach ($n in $Names) { Set-ItemProperty 'HKLM:\SOFTWARE\Rockchip Tools\Features' $n 1 -Type DWord }
}

# Everything a user can see is there once, and what is not for this board is not.
function Assert-Installed([string]$Version, [bool]$Monitor, [bool]$Npu) {
    $bad = @()
    $now = "$Dir\versions\$Version"
    foreach ($f in "$Dir\RockchipTools.exe", "$Dir\uninstall.exe", "$Dir\setup\app-setup.ps1", "$Dir\setup\firstboot.cmd", "$now\RockchipTools.exe",
                   "$now\rktool-helper.exe", "$now\rktool.exe", "$now\fixes\woa-wifi-fix.ps1", "$Menu\Rockchip Tools.lnk") {
        if (-not (Test-Path -LiteralPath $f)) { $bad += "missing: $f" }
    }
    if ((Get-Content "$Dir\app.json" -Raw | ConvertFrom-Json).current -ne $Version) { $bad += 'app.json names another version' }
    $e = @(Get-Entries)
    if ($e.Count -ne 1 -or $e[0].DisplayName -cne 'Rockchip Tools' -or $e[0].DisplayVersion -ne $Version) { $bad += "Settings, Apps: $($e | ForEach-Object { $_.DisplayName + ' ' + $_.DisplayVersion })" }
    $links = @(Get-ChildItem $Menu -Recurse | Where-Object { $_.FullName -match 'Rockchip|RK3576|Charsiu chat' } | ForEach-Object { $_.FullName.Substring($Menu.Length + 1) } | Sort-Object)
    $want = @('Rockchip Tools.lnk') + $(if ($Monitor) { 'Rockchip Monitor.lnk' }) + $(if ($Npu) { 'Charsiu chat.lnk' }) | Sort-Object
    if ("$links" -ne "$want") { $bad += "Start menu: $links" }
    if (@(Get-ChildItem $Desk -Directory | Where-Object Name -match '^(Rockchip|RK35\d\d) ').Count) { $bad += 'a folder of that name on the desktop' }
    $tasks = @(Get-Tasks | ForEach-Object { $_.TaskPath + $_.TaskName } | Sort-Object)
    # The update test also installs a released version, which may be from before the guard.
    $guard = $Monitor -and (Select-String -LiteralPath "$Dir\setup\app-setup.ps1" -Pattern 'Graphics guard' -Quiet)
    $want = @(if ($guard) { '\Rockchip Tools\Graphics guard' }; if ($Monitor) { '\Rockchip Tools\Performance counters', '\Rockchip Tools\Rockchip Monitor' })
    if ("$tasks" -ne "$want") { $bad += "tasks: $tasks" }
    if ((Test-Path "$Dir\rk-monitor.exe") -ne $Monitor) { $bad += "rk-monitor.exe: not $Monitor" }
    if ((Test-Path "$Dir\npu\bin\charsiu.cmd") -ne $Npu) { $bad += "npu: not $Npu" }
    if (((Get-MachinePath) -match '(Rockchip Tools|RK3576)\\npu\\bin') -ne $Npu) { $bad += "Path: not $Npu" }
    # From 0.1.3 on without a variable, which a sign-in does not put in.
    $written = Select-String -LiteralPath "$Dir\setup\app-setup.ps1" -Pattern 'NpuFolder' -Quiet
    if ($Npu -and $written -and @((Get-MachinePath) -split ';' | Where-Object { $_ -match 'npu\\bin' }) -join '|' -ne "$env:ProgramW6432\Rockchip Tools\npu\bin") { $bad += "Path: $(Get-MachinePath)" }
    if ($Monitor) {
        # Charsiu Desktop and scripts look here
        if (-not ((Get-Item $OldDir).Attributes -band [IO.FileAttributes]::ReparsePoint)) { $bad += 'RK3576 is not a junction' }
        if ((Get-Item 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run').GetValue('Rockchip Monitor')) { $bad += 'a Run entry beside the task' }
    }
    if ($bad) { Get-Content $SetupLog -Tail 80 | Out-Host; throw "after the install: $($bad -join '; ')" }
    Write-Host "Rockchip Tools $Version is there once (monitor $Monitor, NPU tools $Npu)."
}

function Assert-Gone {
    $left = @()
    foreach ($f in $Dir, $OldDir, "$OldDir.old", "$env:ProgramW6432\Rockchip Tools App", $User, "$env:ProgramData\Rockchip Tools", "$env:ProgramData\RK3576",
                   "$Desk\Rockchip Tools.lnk", 'HKLM:\SOFTWARE\RK3576', 'HKLM:\SOFTWARE\Rockchip Tools', 'HKCU:\Software\RK3576') {
        if (Test-Path -LiteralPath $f) { $left += $f }
    }
    $left += @(Get-ChildItem $Menu -Recurse | Where-Object { $_.FullName -match 'Rockchip|RK3576|Charsiu chat' } | ForEach-Object FullName)
    $left += @(Get-Entries | ForEach-Object DisplayName)
    $left += @(Get-Tasks | ForEach-Object TaskName)
    if ((Get-MachinePath) -match '(Rockchip Tools|RK3576)\\npu\\bin') { $left += 'Path' }
    $left += @(Get-Process -Name RockchipTools, rk-monitor -ErrorAction SilentlyContinue | ForEach-Object Path)
    if ($left) { Get-ChildItem -LiteralPath $Dir -Recurse -ErrorAction SilentlyContinue | Select-Object -First 20 | Out-Host; throw "left after the uninstall: $($left -join ', ')" }
    Write-Host 'Uninstalled, nothing left.'
}

# Where rk-monitor's compact view is: "x,y", or null when it shows none.
Add-Type -Namespace Win -Name Find -UsingNamespace System.Text, System.Collections.Generic -MemberDefinition @'
delegate bool Proc(IntPtr h, IntPtr p);
[DllImport("user32.dll")] static extern bool EnumWindows(Proc f, IntPtr p);
[DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Proc f, IntPtr p);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
[DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, int[] r);
[DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
public static string Widget() {
    string at = null;
    Proc look = null;
    look = delegate(IntPtr h, IntPtr p) {
        StringBuilder s = new StringBuilder(80);
        GetClassNameW(h, s, 80);
        if (s.ToString() == "Rk3576MonitorWidget" && IsWindowVisible(h)) { int[] r = new int[4]; GetWindowRect(h, r); at = r[0] + "," + r[1]; }
        return at == null;
    };
    EnumWindows(delegate(IntPtr h, IntPtr p) { look(h, p); EnumChildWindows(h, look, IntPtr.Zero); return at == null; }, IntPtr.Zero);
    return at;
}
'@
function Get-WidgetPlace([string]$Monitor) {
    $p = Start-Process -FilePath $Monitor -PassThru
    $at = $null
    for ($n = 0; $n -lt 40 -and -not $at; $n++) { Start-Sleep -Milliseconds 500; $at = [Win.Find]::Widget() }
    Start-Sleep -Seconds 1
    if ($at) { $at = [Win.Find]::Widget() }
    Stop-Process -InputObject $p -Force -ErrorAction SilentlyContinue
    Wait-Process -InputObject $p -ErrorAction SilentlyContinue
    $at
}
