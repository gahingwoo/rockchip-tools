# app-setup.ps1 - puts Rockchip Tools on the system, and takes it off again
#
#   -Do Apply       from versions\<version>\tools\setup: the monitor, the NPU
#                   tools, the shortcuts, the tasks and the entry in Settings,
#                   Apps now belong to this version. Run by the installer, by an
#                   update of the program and at the first boot. Again: a repair
#   -Do FirstBoot   from setup: Apply for the version app.json names (after
#                   offline-install.cmd, as SYSTEM)
#   -Do Remove      from setup: everything but the files; uninstall.exe deletes those
#   -KeepClosed     do not start the monitor now (it starts at the next sign-in)
#   -Desktop        a shortcut on the public desktop although there was none
#
# It takes over what the older bundles of woa-rockchip installed, also called
# Rockchip Tools (0.8.0 and later: Program Files\RK3576 or Program Files\Rockchip
# Tools). Every user's monitor settings stay (HKCU\Software\RK3576\Monitor). The
# work on tasks, Path, counters and old names is done by the functions of that
# bundle's own script, rk3576-setup.ps1, which lies beside this one. Its
# "Install" and "Uninstall" are not used: they would replace the whole folder.
#
# Parts that are not for this machine are left out:
#   no Rockchip board          the program only
#   RK3566 (TaishanPi 1M)      no NPU tools: there is no NPU driver for it
#   a package without tools\npu  the same
#
# Exit code: 0 done, 1 a file could not be replaced, 2 wrong place or no rights.
# Log: %ProgramData%\Rockchip Tools\setup.log
#
# Copyright (c) 2026 Ga Hing Woo
# SPDX-License-Identifier: GPL-2.0-only

param(
    [Parameter(Mandatory = $true)][ValidateSet('Apply', 'FirstBoot', 'Remove')][string]$Do,
    [switch]$KeepClosed,
    [switch]$Desktop
)
$Setup = $PSScriptRoot
. (Join-Path $Setup 'rk3576-setup.ps1')

$AppArp    = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\RockchipTools'
$StartMenu = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs'
$PublicDesktop = [Environment]::GetFolderPath('CommonDesktopDirectory')
$GuardTask = 'Graphics guard'
# The charsiu command's folder on the machine Path, written out. Windows builds
# the Path of a sign-in or a task before it knows %ProgramFiles%, so an entry
# with that variable, which the bundle's script and 0.1.2 wrote, is not found.
$NpuFolder = Join-Path $env:ProgramFiles 'Rockchip Tools\npu\bin'
function Set-NpuPath {
    $old = Get-MachinePath
    if (@($old -split ';') -contains $NpuFolder -and $old -notmatch '%ProgramFiles%\\(Rockchip Tools|RK3576)\\npu\\bin') { Say "Path: $NpuFolder already there"; return }
    # Remove-PathEntry compares with the variables put in, so it takes both spellings.
    Set-MachinePath (Add-PathEntry (Remove-PathEntry (Remove-PathEntry $old $OldNpuBin) $NpuBin) $NpuFolder)
    Say "Path: $NpuFolder added (charsiu in any new console)"
}
# What a bundle has in its folder, besides setup.
$BundleFiles = 'rk-monitor.exe', 'VERSION.txt', 'README.md', 'BROWSER-GPU.md', 'LICENSE.txt', 'LICENSES.txt', 'THIRD_PARTY.md', 'npu', 'browser-gpu'

New-Item -ItemType Directory -Force -Path $LogDir | Out-Null
if (-not (Test-Admin)) { Say 'needs to run as administrator (or SYSTEM)'; exit 2 }
Say "--- app-setup $Do"

# One step that may fail without stopping the rest.
function Step([string]$Name, [scriptblock]$What) {
    try { & $What } catch { Say "  ${Name}: $($_.Exception.Message)" }
}

function Test-Board {
    $product = [string](Get-ItemProperty 'HKLM:\HARDWARE\DESCRIPTION\System\BIOS' -ErrorAction SilentlyContinue).SystemProductName
    $cpu = [string](Get-ItemProperty 'HKLM:\HARDWARE\DESCRIPTION\System\CentralProcessor\0' -ErrorAction SilentlyContinue).ProcessorNameString
    $acpi = @(Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Enum\ACPI' -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -like 'RKCP*' })
    $script:HasNpu = -not ($product -match 'TaishanPi 1M' -or $cpu -match 'RK3566')
    return [bool]($product -match 'TaishanPi (1M|3M|4M)|CM5-IO|ROCK 4D' -or $acpi.Count)
}

# rk-monitor, and whatever runs from the bundle's own folders. Not the window
# and not the helper: an update of the program runs this from there.
function Stop-Bundle {
    $under = @("$Dir\npu\", "$OldDir\", (Join-Path $env:ProgramFiles 'Rockchip Tools App\'))
    foreach ($i in @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue)) {
        $x = [string]$i.ExecutablePath
        if ($i.Name -ne 'rk-monitor.exe' -and -not @($under | Where-Object { $x.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) }).Count) { continue }
        Say "stopping $($i.Name) (pid $($i.ProcessId))"
        try { $p = [Diagnostics.Process]::GetProcessById([int]$i.ProcessId); $p.Kill(); [void]$p.WaitForExit(5000) } catch { Say "  $($_.Exception.Message)" }
    }
}

function Set-AppEntry([string]$Version) {
    $number = ''
    $f = Join-Path $Setup 'number.txt'
    if (Test-Path $f) { $number = (Get-Content $f -TotalCount 1).Trim() }
    $kb = [int]((Get-ChildItem $Dir -Recurse -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum / 1024)
    $vals = @{
        DisplayName          = 'Rockchip Tools'
        DisplayVersion       = $Version
        Number               = $number
        Publisher            = 'gahingwoo'
        InstallLocation      = $Dir
        DisplayIcon          = (Join-Path $Dir 'RockchipTools.exe')
        UninstallString      = '"' + (Join-Path $Dir 'uninstall.exe') + '"'
        QuietUninstallString = '"' + (Join-Path $Dir 'uninstall.exe') + '" /S'
        URLInfoAbout         = 'https://github.com/gahingwoo/rockchip-tools'
    }
    foreach ($k in $vals.Keys) { Set-HklmValue $AppArp $k $vals[$k] }
    foreach ($k in 'NoModify', 'NoRepair') { Set-HklmValue $AppArp $k 1 DWord }
    Set-HklmValue $AppArp EstimatedSize $kb DWord
    # the bundle's entry with the same name, also the one Windows 10 on ARM may have in the 32-bit view
    Remove-HklmKey $Arp
    Remove-HklmKey 'SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\RK3576Tools'
    Say "Settings, Apps: Rockchip Tools $Version"
}

# Is a shortcut one that Maskrom Studio made for something the window has now?
# Read from its bytes: WScript.Shell opens only names of the system's code page.
function Test-OldShortcut([string]$File) {
    $b = [IO.File]::ReadAllBytes($File)
    $t = [Text.Encoding]::ASCII.GetString($b) + "`n" + [Text.Encoding]::Unicode.GetString($b)
    if ($b.Length -gt 1) { $t += "`n" + [Text.Encoding]::Unicode.GetString($b, 1, $b.Length - 1) }
    if ($File -like '*.url') { return $t -match 'URL=https://github\.com/gahingwoo/' }
    return $t -match 'Setup\\Scripts\\woa-(selftest|diag|ssh-fix|wifi-fix)\.ps1' -or $t -match 'rk-monitor\.exe'
}

# A virus scanner or the desktop can hold a shortcut open for a moment, both
# for reading and for removing it.
function Wait-Locked([scriptblock]$Do) {
    for ($i = 1; ; $i++) {
        try { return & $Do } catch { if ($i -ge 20) { throw }; Start-Sleep -Milliseconds 500 }
    }
}

# Maskrom Studio's folder of shortcuts on the public desktop has the name of
# this program, in English or Chinese. The window has all of it, so one
# shortcut to the window takes its place. Files somebody else put there stay.
function Merge-DesktopFolder {
    if (-not $PublicDesktop) { return }
    $lnk = Join-Path $PublicDesktop 'Rockchip Tools.lnk'
    # The first installation makes one. An update does not bring back one that
    # the user took away.
    $want = [bool]$Desktop -or (Test-Path -LiteralPath $lnk) -or -not (Test-Path -LiteralPath "HKLM:\$AppArp")
    foreach ($d in @(Get-ChildItem -LiteralPath $PublicDesktop -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match "^(RK35\d\d|Rockchip) (Tools|$ZhTools)$" })) {
        $want = $true
        foreach ($f in @(Get-ChildItem -LiteralPath $d.FullName -File -Force)) {
            Wait-Locked {
                if ($f.Name -eq 'desktop.ini' -or ($f.Extension -in '.lnk', '.url' -and (Test-OldShortcut $f.FullName))) { Remove-Item -LiteralPath $f.FullName -Force -ErrorAction Stop }
            }
        }
        if (Get-ChildItem -LiteralPath $d.FullName -Force) { Say "desktop: other files stay in $($d.Name)" }
        else { Remove-Item -LiteralPath $d.FullName -Force; Say "desktop: the folder $($d.Name) is gone" }
    }
    if ($want) { New-Shortcut $lnk (Join-Path $Dir 'RockchipTools.exe') '' 'State of the board, updates, fixes'; Say "desktop: $lnk" }
}

function Set-AppShortcuts([bool]$Monitor, [bool]$Npu) {
    Remove-OldMenus
    if (Test-Path $Menu) { Remove-Item $Menu -Recurse -Force }
    New-Shortcut (Join-Path $StartMenu 'Rockchip Tools.lnk') (Join-Path $Dir 'RockchipTools.exe') '' 'State of the board, updates, fixes'
    $m = Join-Path $StartMenu 'Rockchip Monitor.lnk'
    $c = Join-Path $StartMenu 'Charsiu chat.lnk'
    if ($Monitor) { New-Shortcut $m (Join-Path $Dir 'rk-monitor.exe') '' 'CPU, GPU and NPU use and the temperatures, in the tray and on the desktop' }
    elseif (Test-Path $m) { Remove-Item $m -Force }
    if ($Npu) { New-Shortcut $c $env:ComSpec "/k `"$(Join-Path $Dir 'npu\bin\charsiu.cmd')`"" 'A conversation with a language model on the NPU (charsiu)' }
    elseif (Test-Path $c) { Remove-Item $c -Force }
    Say 'Start menu: Rockchip Tools'
}

# docs/drivers.md: at the start of Windows, and when dwm.exe has ended. It is
# gone after two minutes, and does nothing while the function is closed.
function Set-GuardTask([string]$Helper) {
    $a = New-ScheduledTaskAction -Execute $Helper -Argument 'graphics guard'
    $e = New-CimInstance -ClientOnly -CimClass (Get-CimClass -Namespace 'Root/Microsoft/Windows/TaskScheduler' -ClassName MSFT_TaskEventTrigger)
    $e.Enabled = $true
    $e.Subscription = "<QueryList><Query Id=`"0`" Path=`"Application`"><Select Path=`"Application`">*[System[Provider[@Name='Dwminit']]]</Select>" +
        "<Select Path=`"Application`">*[System[Provider[@Name='Application Error'] and EventID=1000]] and *[EventData[Data='dwm.exe']]</Select></Query></QueryList>"
    $p = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
    $s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 1)
    Register-ScheduledTask -TaskPath $TaskPath -TaskName $GuardTask -Action $a -Trigger (New-ScheduledTaskTrigger -AtStartup), $e -Principal $p `
        -Settings $s -Description 'Turns the graphics driver off when Windows has no working desktop with it.' -Force | Out-Null
    Say "task: $TaskPath$GuardTask"
    # Now too: at the first boot this is the only start before the first setup goes on.
    Start-ScheduledTask -TaskPath $TaskPath -TaskName $GuardTask
    Start-Sleep -Seconds 2
    if ((Get-ScheduledTaskInfo -TaskPath $TaskPath -TaskName $GuardTask).LastTaskResult -eq 0x41303 -and (Test-System)) {
        Say '  the task has not started, so the guard is started without it'
        Start-Process -FilePath $Helper -ArgumentList 'graphics', 'guard' -WindowStyle Hidden
    }
}

function Remove-GuardTask {
    Stop-ScheduledTask -TaskPath $TaskPath -TaskName $GuardTask -ErrorAction SilentlyContinue
    Unregister-ScheduledTask -TaskPath $TaskPath -TaskName $GuardTask -Confirm:$false -ErrorAction SilentlyContinue
    Get-CimInstance Win32_Process -Filter "Name='rktool-helper.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -like '*graphics guard*' } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
}

# %LOCALAPPDATA%\<name> of every user.
function Remove-UserFolders([string]$Name) {
    $plist = 'SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList'
    $pk = $Hklm.OpenSubKey($plist)
    $sids = if ($pk) { try { @($pk.GetSubKeyNames()) } finally { $pk.Close() } } else { @() }
    foreach ($sid in $sids) {
        if ($sid -notmatch '^S-1-(5-21|12-1)-') { continue }
        $pp = Get-HklmValue "$plist\$sid" ProfileImagePath
        if ($pp) { Remove-Item -LiteralPath (Join-Path ([Environment]::ExpandEnvironmentVariables($pp)) "AppData\Local\$Name") -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

# The development builds up to 0.1.0-ci.20 had a folder and an entry of their own.
function Remove-OldApp {
    $old = Join-Path $env:ProgramFiles 'Rockchip Tools App'
    Remove-HklmKey 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\RockchipToolsApp'
    if (-not (Test-Path -LiteralPath $old)) { return }
    Remove-Tree $old
    Remove-UserFolders 'Rockchip Tools App'
    Say "$old removed"
}

# A program that was stopped lets go of its files a moment later. A console that
# stands in a folder keeps only the folder itself: then an empty one is enough.
function Clear-Place([string]$p) {
    for ($i = 1; ; $i++) {
        try { Remove-Tree $p; return }
        catch {
            if (Test-Path -LiteralPath $p -PathType Container) {
                # Remove-Item stops at the first folder it cannot take, with files left in the others
                Get-ChildItem -LiteralPath $p -Recurse -Force -File -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
                if (-not @(Get-ChildItem -LiteralPath $p -Recurse -Force -File -ErrorAction SilentlyContinue).Count) { return }
            }
            if ($i -ge 20) { throw }
            Start-Sleep -Milliseconds 500
        }
    }
}

function Install-Files([string]$Tools, [bool]$Monitor, [bool]$Npu) {
    foreach ($f in $BundleFiles + 'setup') { Clear-Place (Join-Path $Dir $f) }
    # into $Dir, which also fills a folder that is still there
    Copy-Item -LiteralPath (Join-Path $Tools 'setup') -Destination $Dir -Recurse -Force
    # an update brings the uninstaller of its version; the installer has written it already
    $u = Join-Path $Tools 'root\uninstall.exe'
    if (Test-Path -LiteralPath $u) { Copy-Item -LiteralPath $u -Destination $Dir -Force }
    if ($Monitor) {
        foreach ($f in 'rk-monitor.exe', 'VERSION.txt', 'LICENSES.txt', 'THIRD_PARTY.md') {
            $s = Join-Path $Tools $f
            if (Test-Path -LiteralPath $s) { Copy-Item -LiteralPath $s -Destination $Dir -Force }
        }
    }
    if ($Npu) { Copy-Item -LiteralPath (Join-Path $Tools 'npu') -Destination $Dir -Recurse -Force }
}

switch ($Do) {
    'FirstBoot' {
        $v = (Get-Content (Join-Path $Dir 'app.json') -Raw | ConvertFrom-Json).current
        $s = Join-Path $Dir "versions\$v\tools\setup\app-setup.ps1"
        if (-not $v -or -not (Test-Path -LiteralPath $s)) { Say "no version '$v' in $Dir"; exit 2 }
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $s -Do Apply -KeepClosed -Desktop
        exit $LASTEXITCODE
    }
    'Apply' {
        $tools = Split-Path $Setup
        $folder = Split-Path $tools
        $version = Split-Path $folder -Leaf
        if ((Split-Path $folder) -ne (Join-Path $Dir 'versions')) { Say "not in $Dir\versions: $Setup"; exit 2 }
        # A machine that has the bundle keeps it, whatever it is.
        $board = Test-Board
        if (-not $board -and $null -ne (Get-HklmValue $Base InstallDir)) { $board = $true }
        $monitor = $board -and (Test-Path -LiteralPath (Join-Path $tools 'rk-monitor.exe'))
        $npu = $monitor -and $HasNpu -and (Test-Path -LiteralPath (Join-Path $tools 'npu'))
        Say "version $version, board $board, monitor $monitor, NPU tools $npu"

        Stop-Bundle
        try { Install-Files $tools $monitor $npu } catch { Say "files: $($_.Exception.Message)"; exit 1 }
        Say "files: $tools -> $Dir"
        Step 'desktop' { Merge-DesktopFolder }
        if ($monitor) {
            Step 'registry' {
                if ($null -eq (Get-HklmValue "$Base\Monitor" Widget)) { Set-HklmValue "$Base\Monitor" Widget 1 DWord }
                Set-HklmValue $Base InstallDir '%ProgramFiles%\Rockchip Tools' ExpandString
                Set-HklmValue $Base Version ((Get-Content (Join-Path $Dir 'VERSION.txt') -TotalCount 1).Trim())
            }
            if ($npu) { Step 'Path' { Set-NpuPath }; Step 'NPU access' { Set-NpuAccess } }
            else { Step 'Path' { Remove-NpuPath }; Step 'NPU access' { Remove-NpuAccess } }
            Step 'logon task' { Set-LogonTask }
            Step 'counters' { Set-CounterTask; Invoke-Counters @('-Force') }
            Step 'browser switch' { Invoke-BrowserGpu 'Install' }
            Step 'old names' { Clear-OldNames }
        }
        if ($board) { Step 'graphics guard' { Set-GuardTask (Join-Path $folder 'rktool-helper.exe') } } else { Step 'graphics guard' { Remove-GuardTask } }
        Step 'shortcuts' { Set-AppShortcuts $monitor $npu }
        Step 'development build' { Remove-OldApp }
        try { Set-AppEntry $version } catch { Say "entry: $($_.Exception.Message)"; exit 1 }
        if ($monitor) { Remove-HklmValue $Base FirstBootPending }
        if ($monitor -and -not $KeepClosed) { Start-AsUser }
        Say 'done'
    }
    'Remove' {
        Stop-Bundle
        Step 'graphics guard' { Remove-GuardTask }
        Step 'NPU access' { Remove-NpuAccess }
        Step 'Path' { Remove-NpuPath }
        Step 'counters' { Invoke-Counters @('-Remove') }
        if (Test-Path (Join-Path $Dir 'rk-monitor.exe')) { Step 'browser switch' { Invoke-BrowserGpu 'Uninstall' } }
        foreach ($n in $TaskName, $LogonTask) { Unregister-ScheduledTask -TaskPath $TaskPath -TaskName $n -Confirm:$false -ErrorAction SilentlyContinue }
        Remove-TaskFolder $TaskPath
        Step 'old tasks' { Remove-OldTasks }
        Step 'shortcuts' {
            Remove-OldMenus
            Remove-Item $Menu -Recurse -Force -ErrorAction SilentlyContinue
            foreach ($l in 'Rockchip Tools.lnk', 'Rockchip Monitor.lnk', 'Charsiu chat.lnk') { Remove-Item -LiteralPath (Join-Path $StartMenu $l) -Force -ErrorAction SilentlyContinue }
            if ($PublicDesktop) { Remove-Item -LiteralPath (Join-Path $PublicDesktop 'Rockchip Tools.lnk') -Force -ErrorAction SilentlyContinue }
        }
        foreach ($n in $RunName, $OldRunName) { Remove-HklmValue $RunKey $n }
        foreach ($k in $Base, $Arp, $AppArp, 'SOFTWARE\Rockchip Tools', 'SOFTWARE\WOW6432Node\RK3576', 'SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\RK3576Tools') { Remove-HklmKey $k }
        Step 'user settings' { Remove-UserState; Remove-UserFolders 'Rockchip Tools' }
        Step 'old folder' { Remove-Tree $OldDir; Remove-Tree "$OldDir.old" }
        Say 'removed'
        Remove-Item $LogDir, $OldLogDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
exit 0
