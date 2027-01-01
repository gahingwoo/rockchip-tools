# SPDX-License-Identifier: GPL-2.0-only
# check-install.ps1 -Setup <setup.exe>: install without questions on a computer
# that is no board, look at every page, repair, refuse an older version, uninstall
# while it runs. For CI only: it installs on the machine it runs on.
param([Parameter(Mandatory = $true)][string]$Setup, [string]$Pictures)
. "$PSScriptRoot\check-common.ps1"

Install-App $Setup
$version = (Get-Content "$Dir\app.json" -Raw | ConvertFrom-Json).current
$now = "$Dir\versions\$version"
Assert-Installed $version $false $false
if (-not (Test-Path "$Desk\Rockchip Tools.lnk")) { throw 'the first installation makes no shortcut on the desktop' }
if (Test-Path $OldDir) { throw 'the old folder on a computer that never had it' }

# The helper starts, and refuses what it does not know (exit 2).
& "$now\rktool-helper.exe" no such command
if ($LASTEXITCODE -ne 2) { throw "helper: exit $LASTEXITCODE" }

$log = Join-Path $User 'error.log'
function Start-Window([string[]]$More, [int]$Seconds) {
    $p = if ($More) { Start-Process -FilePath "$now\RockchipTools.exe" -ArgumentList $More -PassThru }
         else { Start-Process -FilePath "$now\RockchipTools.exe" -PassThru }
    Start-Sleep -Seconds $Seconds
    $p.Refresh()
    $ended = $p.HasExited
    if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log | Write-Host }
    if ($ended) { throw "the window ended by itself ($More), exit $($p.ExitCode)" }
    if (Test-Path -LiteralPath $log) { throw "the window wrote an error ($More)" }
    if ($p.MainWindowHandle -eq 0) { throw "no window ($More)" }
    Write-Host "Running after $Seconds s ($More), title '$($p.MainWindowTitle)'"
    $p
}
function Stop-Window($p) {
    Stop-Process -InputObject $p -Force
    Wait-Process -InputObject $p -ErrorAction SilentlyContinue
}
# A picture of the window, to look at; also when something lies above it.
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Namespace Win -Name Api -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int t, bool r);
[DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
[DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
'@
# The largest screen this machine can show, so that a window of 1280x800 fits.
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class Display {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct Mode {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        public ushort Spec, Driver, Size, Extra; public uint Fields; public int X, Y; public uint Orientation, Output;
        public short Color, Duplex, YRes, TT, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form;
        public ushort LogPixels; public uint Bits, Width, Height, Flags, Frequency, A, B, C, D, E, F, G, H;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string d, int n, ref Mode m);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsW(ref Mode m, uint f);
    public static string Largest() {
        var best = new Mode(); var m = new Mode(); m.Size = (ushort)Marshal.SizeOf(typeof(Mode));
        for (int n = 0; EnumDisplaySettingsW(null, n, ref m); n++)
            if ((long)m.Width * m.Height >= (long)best.Width * best.Height && m.Width <= 2560) best = m;
        return best.Width == 0 ? "no modes" : best.Width + "x" + best.Height + ": " + ChangeDisplaySettingsW(ref best, 0);
    }
}
'@
if ($Pictures) { Write-Host "screen $([Display]::Largest())"; Start-Sleep -Seconds 3 }
# Sizes below are pixels, whatever the scaling is.
[Win.Api]::SetProcessDpiAwarenessContext([IntPtr]-4) | Out-Null
function Save-Picture($p, [string]$name, [int]$Width = 1280, [int]$Height = 800) {
    if (-not $Pictures) { return }
    New-Item -ItemType Directory -Force $Pictures | Out-Null
    [Win.Api]::MoveWindow($p.MainWindowHandle, 0, 0, $Width, $Height, $true) | Out-Null
    Start-Sleep -Milliseconds 1200
    $b = New-Object System.Drawing.Bitmap $Width, $Height
    $g = [System.Drawing.Graphics]::FromImage($b)
    $dc = $g.GetHdc()
    [Win.Api]::PrintWindow($p.MainWindowHandle, $dc, 2) | Out-Null
    $g.ReleaseHdc($dc)
    $b.Save((Join-Path $Pictures "$name.png"))
    $g.Dispose(); $b.Dispose()
}
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$UI = [System.Windows.Automation.AutomationElement]
function Find-Ui($p, $property, $value) {
    $c = New-Object System.Windows.Automation.PropertyCondition $property, $value
    $UI::FromHandle($p.MainWindowHandle).FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
}
# The Updates page: its lower half, the question before an install, and the
# end of the made-up install.
function Test-UpdatesPage([string]$lang) {
    $all = if ($lang -eq 'zh-Hans') { [string][char]0x5168 + [char]0x90E8 + [char]0x66F4 + [char]0x65B0 } else { 'Update all' }
    $p = Start-Window @('--demo', '--page', 'Updates', '--lang', $lang) 6
    Save-Picture $p "Updates-1-$lang"
    $c = New-Object System.Windows.Automation.PropertyCondition $UI::IsScrollPatternAvailableProperty, $true
    foreach ($e in $UI::FromHandle($p.MainWindowHandle).FindAll([System.Windows.Automation.TreeScope]::Descendants, $c)) {
        $v = $e.GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern)
        if ($v.Current.VerticallyScrollable) { $v.SetScrollPercent(-1, 100) }
    }
    Save-Picture $p "Updates-2-$lang"
    (Find-Ui $p $UI::NameProperty $all).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Seconds 2
    Save-Picture $p "Updates-3-$lang"
    (Find-Ui $p $UI::AutomationIdProperty 'PrimaryButton').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 800
    Save-Picture $p "Updates-4-$lang"
    Start-Sleep -Seconds 6
    Save-Picture $p "Updates-5-$lang"
    $p.Refresh()
    if ($p.HasExited -or (Test-Path -LiteralPath $log)) { throw 'the window failed during the made-up update' }
    Stop-Window $p
}
# The card for the RK3588 boards of others, in each state; then its question,
# the made-up setup and its end.
function Test-OtherBoardCard([string]$lang) {
    foreach ($state in 'closed', 'secureboot', 'signing', 'hibernation', 'drivers', 'works', 'failed', 'table') {
        $p = Start-Window @('--demo', '--other', $state, '--lang', $lang) 6
        if (-not (Find-Ui $p $UI::AutomationIdProperty 'OtherBoardName')) { throw "no card ($state)" }
        $can = [bool](Find-Ui $p $UI::AutomationIdProperty 'OtherBoardSetUp')
        if ($can -ne ($state -in 'drivers', 'failed', 'table')) { throw "the button of the card ($state): $can" }
        Save-Picture $p "Card-$state-$lang"
        Assert-Inside $p "Card $state $lang"
        if ($state -ne 'table') { Stop-Window $p }
    }
    (Find-Ui $p $UI::AutomationIdProperty 'OtherBoardSetUp').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Seconds 2
    Save-Picture $p "Card-table-2-question-$lang"
    (Find-Ui $p $UI::AutomationIdProperty 'PrimaryButton').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 800
    Save-Picture $p "Card-table-3-progress-$lang"
    Start-Sleep -Seconds 6
    Save-Picture $p "Card-table-4-restart-$lang"
    if (-not (Find-Ui $p $UI::AutomationIdProperty 'OtherBoardRestart')) { throw 'no restart after the made-up setup' }
    $p.Refresh()
    if ($p.HasExited -or (Test-Path -LiteralPath $log)) { throw 'the window failed during the made-up setup' }
    Stop-Window $p
}
# The settings of the driver: a change, saved; and the question after a restart.
function Test-HardwarePage([string]$lang) {
    $p = Start-Window @('--demo', '--page', 'Hardware', '--lang', $lang) 6
    $t = Find-Ui $p $UI::AutomationIdProperty 'gpu.hdmi_extend'
    if (-not $t) { throw 'no setting on the Hardware page' }
    if ((Find-Ui $p $UI::AutomationIdProperty 'HardwareSave').Current.IsEnabled) { throw 'there is something to save before a change' }
    $t.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Start-Sleep -Seconds 1
    Save-Picture $p "Hardware-1-changed-$lang"
    (Find-Ui $p $UI::AutomationIdProperty 'HardwareSave').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Seconds 2
    Save-Picture $p "Hardware-2-saved-$lang"
    if (-not (Find-Ui $p $UI::AutomationIdProperty 'HardwareRestart')) { throw 'no restart after a change' }
    Stop-Window $p
    $p = Start-Window @('--demo', '--trial', '--lang', $lang) 6
    if (-not (Find-Ui $p $UI::AutomationIdProperty 'PrimaryButton')) { throw 'the display settings are not asked about' }
    Save-Picture $p "Hardware-3-question-$lang"
    Stop-Window $p
}
# The NPU: a made-up test, and the question before a model goes.
function Test-NpuPage([string]$lang) {
    $p = Start-Window @('--demo', '--page', 'Npu', '--lang', $lang) 6
    foreach ($id in 'NpuState', 'NpuDesktop', 'NpuConsole') { if (-not (Find-Ui $p $UI::AutomationIdProperty $id)) { throw "no $id on the NPU page" } }
    $test, $delete = if ($lang -eq 'en-US') { 'Test speed', 'Delete' } else { [string][char[]](0x6D4B, 0x901F) -replace ' ', [string][char[]](0x5220, 0x9664) -replace ' ' }
    $name = 'Qwen3-0.6B-Q4_0'
    (Find-Ui $p $UI::NameProperty "$test $name").GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Seconds 1
    Save-Picture $p "Npu-1-test-$lang"
    if (-not (Find-Ui $p $UI::AutomationIdProperty 'NpuStop')) { throw 'the test cannot be stopped' }
    Start-Sleep -Seconds 5
    Save-Picture $p "Npu-2-result-$lang"
    (Find-Ui $p $UI::AutomationIdProperty 'NpuServe').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Seconds 4
    Save-Picture $p "Npu-2b-service-$lang"
    (Find-Ui $p $UI::NameProperty "$delete $name").GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Seconds 2
    Save-Picture $p "Npu-3-delete-$lang"
    (Find-Ui $p $UI::AutomationIdProperty 'PrimaryButton').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Seconds 2
    if (Find-Ui $p $UI::NameProperty "$test $name") { throw 'the model is still there' }
    $p.Refresh()
    if ($p.HasExited -or (Test-Path -LiteralPath $log)) { throw 'the window failed on the NPU page' }
    Stop-Window $p
}
# Nothing sticks out of the window on the left or the right.
function Assert-Inside($p, [string]$name) {
    $w = $UI::FromHandle($p.MainWindowHandle)
    $r = $w.Current.BoundingRectangle
    $seen = 0
    foreach ($e in $w.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
        $b = $e.Current.BoundingRectangle
        $type = $e.Current.ControlType.ProgrammaticName
        if ($b.IsEmpty -or $b.Width -eq 0 -or $type -notmatch 'Text|Button|Edit|ComboBox|Slider|Hyperlink|ProgressBar') { continue }
        $seen++
        if ($b.Left -lt $r.Left - 1 -or $b.Right -gt $r.Right + 1) { throw "$name`: '$($e.Current.Name)' ($type) from $($b.Left) to $($b.Right), the window from $($r.Left) to $($r.Right)" }
    }
    if ($seen -lt 4) { throw "$name`: only $seen things to look at" }
}
function Set-Theme([bool]$Light) {
    $k = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
    New-Item $k -Force -ErrorAction SilentlyContinue | Out-Null
    foreach ($n in 'AppsUseLightTheme', 'SystemUsesLightTheme') { Set-ItemProperty $k $n ([int]$Light) -Type DWord }
}

# Every page on a screen of 1280x800 at 100 to 200 %: at 200 % a window that
# fills it has 640x400 units to lay out, which is a window of 640x400 at 100 %.
# A released version has no made-up data, so there it is a board with nothing.
$product = (Get-ItemProperty $Bios).SystemProductName
$demo = @(if ($version -match '-') { '--demo' } else { Set-Product 'JLCLab (LCKFB) TaishanPi 3M' })
# The DPI: the window is drawn for the scaling, starts and shrinks by it, and
# follows a change while it runs. How far this screen goes up is up to Windows.
. "$PSScriptRoot\check-scaling.ps1"
Test-Scaling

if ($Pictures) {
    foreach ($lang in 'en-US', 'zh-Hans') {
        if ($demo) { Test-UpdatesPage $lang; Test-OtherBoardCard $lang; Test-HardwarePage $lang; Test-NpuPage $lang }
        foreach ($light in $true, $false) {
            Set-Theme $light
            foreach ($page in 'Overview', 'Updates', 'Drivers', 'Hardware', 'Npu', 'Monitor', 'Ssh', 'Help', 'About') {
                $p = Start-Window ($demo + '--page', $page, '--lang', $lang) 6
                foreach ($s in 100, 125, 150, 175, 200) {
                    Save-Picture $p "$page-$lang-$(if ($light) { 'light' } else { 'dark' })-$s" (1280 * 100 / $s) (800 * 100 / $s)
                    Assert-Inside $p "$page $lang $s %"
                }
                Stop-Window $p
            }
        }
    }
    Set-Theme $true
}
# What is really on this machine.
foreach ($page in 'Overview', 'Updates', 'Monitor', 'Ssh', 'Help', 'About') {
    $p = Start-Window @('--page', $page, '--lang', 'zh-Hans') 12
    Save-Picture $p "$page-real"
    Stop-Window $p
}


# Hidden, whatever the registry says: this computer has no such driver.
Open-Feature 'gpu.vulkan'
$p = Start-Window @('--lang', 'en-US') 12
if (Find-Ui $p $UI::AutomationIdProperty 'HardwareItem') { throw 'the Hardware page on a computer without the driver' }
Stop-Window $p
Remove-Item 'HKLM:\SOFTWARE\Rockchip Tools' -Recurse

Write-Host '--- the Drivers page: hidden until it is opened'
foreach ($open in $false, $true) {
    if ($open) { Open-Feature 'driver-reinstall', 'driver-off' }
    $p = Start-Window @('--page', 'Drivers', '--lang', 'en-US') 8
    $item = Find-Ui $p $UI::AutomationIdProperty 'DriversItem'
    if ([bool]$item -ne $open) { throw "the Drivers page: there $([bool]$item), open $open" }
    Save-Picture $p "Drivers-real-$open"
    Stop-Window $p
}
Remove-Item 'HKLM:\SOFTWARE\Rockchip Tools' -Recurse

# No board again: below, the monitor and the NPU tools must not come.
Set-Product $product

Write-Host '--- diagnostics'
$dumps = "$env:SystemRoot\Minidump"
New-Item -ItemType Directory $dumps -Force | Out-Null
'made up' | Set-Content "$dumps\010126-1-01.dmp"
$wifiLog = "$env:SystemRoot\Logs\woa-wifi-fix.log"
"$($env:COMPUTERNAME.ToLower()) C:\Users\$env:USERNAME\x 192.168.7.9 02-11-22-33-44-55 driver 10.35.15.994" | Set-Content $wifiLog
# Every entry of the zip as text, by name.
function Read-Zip($file) {
    $zip = [IO.Compression.ZipFile]::OpenRead($file)
    $all = [ordered]@{}
    foreach ($e in $zip.Entries) { $all[$e.FullName] = (New-Object IO.StreamReader ($e.Open())).ReadToEnd() }
    $zip.Dispose()
    $all
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$r = & "$now\rktool.exe" diagnostics | ConvertFrom-Json
if (-not $r.ok) { throw "diagnostics: $r" }
$all = Read-Zip $r.data.file
$names = @($all.Keys)
Write-Host "holds: $($names -join ', ')"
Write-Host ($all['events.txt'].Substring(0, [Math]::Min(3000, $all['events.txt'].Length)))
Write-Host $all['woa-wifi-fix.log']
if ($names -match '\.(evtx|dmp)$' -or 'report.txt' -notin $names -or 'tools-setup.log' -notin $names) { throw "diagnostics: $names" }
if ($all['report.txt'] -notmatch '010126-1-01\.dmp' -or $all['events.txt'] -notmatch '(?m)^20\d\d-\S+ \S+ \S+.* \d+ (critical|error|warning|information)') { throw 'diagnostics: no events or list of dumps' }
# What was taken for an address or a serial number, to see that it is one.
foreach ($n in $names) { $all[$n] -split "`n" -match '<(mac|ip|serial|network|mail)\d+>' | Select-Object -Unique -First 15 | ForEach-Object { Write-Host "masked in ${n}: $_" } }
if ($all['woa-wifi-fix.log'].Trim() -notmatch '^<computer> C:\\Users\\<user1>\\x <ip\d+> <mac\d+> driver 10\.35\.15\.994$') { throw 'diagnostics: not masked' }
foreach ($n in $names) { if ($all[$n] -match [regex]::Escape($env:COMPUTERNAME)) { throw "diagnostics: the name of the computer is in $n" } }
Remove-Item $r.data.file

$r = & "$now\rktool.exe" diagnostics --full | ConvertFrom-Json
if (-not $r.ok) { throw "diagnostics --full: $r" }
$zip = [IO.Compression.ZipFile]::OpenRead($r.data.file)
$names = @($zip.Entries | ForEach-Object FullName)
$text = (New-Object IO.StreamReader (($zip.Entries | Where-Object FullName -eq 'report.txt').Open())).ReadToEnd()
$log14 = $zip.Entries | Where-Object FullName -eq 'System.evtx'
if ($log14) {
    [IO.Compression.ZipFileExtensions]::ExtractToFile($log14, "$PWD\System.evtx", $true)
    Write-Host "$(@(Get-WinEvent -Path "$PWD\System.evtx" -MaxEvents 5).Count) events can be read"
}
$zip.Dispose()
Write-Host ($text.Substring(0, [Math]::Min(1500, $text.Length)))
if ('tools-setup.log' -notin $names -or $text -notmatch 'Windows: build \d{5}' -or $text -notmatch 'pnputil /enum-drivers' -or
    $text -notmatch 'Memory: \d{4,} MB' -or 'System.evtx' -notin $names -or 'events.txt' -notin $names -or 'minidump/010126-1-01.dmp' -notin $names) { throw "diagnostics --full: $names" }
if ((Read-Zip $r.data.file)['woa-wifi-fix.log'] -notmatch [regex]::Escape($env:COMPUTERNAME)) { throw 'diagnostics --full: masked' }
Remove-Item $r.data.file, $wifiLog, "$dumps\010126-1-01.dmp", "$PWD\System.evtx"
# As most people have it: a token without the rights of an administrator.
Set-Content C:\Users\Public\basic.cmd "@`"$now\rktool.exe`" diagnostics > C:\Users\Public\basic.json" -Encoding ascii
runas /trustlevel:0x20000 C:\Users\Public\basic.cmd | Out-Host
for ($n = 0; $n -lt 90 -and -not (Get-Content C:\Users\Public\basic.json -ErrorAction SilentlyContinue); $n++) { Start-Sleep -Seconds 1 }
$basic = Get-Content C:\Users\Public\basic.json -Raw -ErrorAction SilentlyContinue
Write-Host "without administrator rights: $basic"
if ($basic) {
    $r = $basic | ConvertFrom-Json
    if (-not $r.ok) { throw 'diagnostics without administrator rights' }
    $zip = [IO.Compression.ZipFile]::OpenRead($r.data.file)
    Write-Host "holds: $(($zip.Entries | ForEach-Object FullName) -join ', ')"
    if ('events.txt' -notin $zip.Entries.FullName) { throw 'no events without administrator rights' }
    $text = (New-Object IO.StreamReader (($zip.Entries | Where-Object FullName -eq 'report.txt').Open())).ReadToEnd()
    $zip.Dispose()
    Write-Host (($text -split '===== ' | Where-Object { $_ -match '^(Monitors|Crash dumps|System event log)' }) -join '')
    Remove-Item $r.data.file
}

Write-Host '--- repair: the same version again'
Remove-Item "$now\rktool.exe", "$Dir\setup" -Recurse -Force
Install-App $Setup
Assert-Installed $version $false $false

Write-Host '--- in use: nothing changes'
$hold = [IO.File]::Open("$now\rktool.exe", 'Open', 'Read', 'None')
Install-App $Setup 4
$hold.Close()
Assert-Installed $version $false $false

Write-Host '--- a newer version is there: refused'
$arp = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\RockchipTools'
$number = (Get-ItemProperty $arp).Number
if ($number -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw "Number: $number" }
Set-ItemProperty $arp Number '99.0.0.1'
Install-App $Setup 6
Set-ItemProperty $arp Number $number
Assert-Installed $version $false $false

Write-Host '--- the development builds had a folder and an entry of their own'
$ci = "$env:ProgramW6432\Rockchip Tools App"
New-Item -ItemType Directory "$ci\versions\0.1.0-ci.20" -Force | Out-Null
New-Item 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\RockchipToolsApp' -Force | New-ItemProperty -Name DisplayName -Value 'Rockchip Tools App' | Out-Null
Install-App $Setup
Assert-Installed $version $false $false
if (Test-Path $ci) { throw "$ci is still there" }

# The way the Start menu goes: the starter starts the current version.
# (-Wait would wait for the window as well.)
$s = Start-Process -FilePath "$Dir\RockchipTools.exe" -PassThru
if (-not $s.WaitForExit(100000)) { throw 'the starter does not end' }
Start-Sleep -Seconds 10
$app = Get-Process RockchipTools | Where-Object { $_.Path -eq "$now\RockchipTools.exe" }
if (-not $app) { throw 'the starter did not start the window' }
if (-not (Test-Path (Join-Path $User 'start\started-*'))) { throw 'no mark that the window started' }

# A fresh Windows has no .NET, no Windows App runtime and no Visual C++
# runtime: every library has to be the app's own or part of Windows.
$bad = @()
foreach ($m in $app.Modules) {
    $own = $m.FileName.StartsWith("$Dir\", [StringComparison]::OrdinalIgnoreCase)
    $win = $m.FileName.StartsWith("$env:SystemRoot\", [StringComparison]::OrdinalIgnoreCase)
    $vc = $m.ModuleName -match '^(vcruntime|msvcp|concrt|vccorlib|mfc)\d+'
    if (-not $own -and (-not $win -or $vc)) { $bad += $m.FileName }
}
if ($bad) { $bad | Write-Host; throw 'the window uses libraries a fresh Windows does not have' }

# Uninstall while it runs: that has to close it.
Uninstall-App
Assert-Gone
exit 0
