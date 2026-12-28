# check-start.ps1 - how long the window of Rockchip Tools takes to start, and
# its pages to open. In CI and on a board; changes nothing but its own files.
#
#   check-start.ps1 [-Exe FILE,...] [-Runs 5] [-Pages Overview,Updates,...]
#                   [-Cold] [-Tour] [-Out FOLDER]
#
#   -Exe    windows to measure, by turns; default: the installed version
#   -Cold   before each start Windows forgets the files it keeps in memory. Needs
#           an administrator. A start after a restart of Windows is colder still
#   -Tour   also what the program says about itself (--startup-times), with
#           every page opened twice. Versions after 0.1.0 only
#
# For any version, from outside, in milliseconds since the start:
#   window   the window is on the screen
#   values   the page has its values (Windows' build number, a version, a switch
#            that can be used)
#   done     nothing on the page is still loading
# Run it in the session of the desktop. Do not touch mouse and keyboard.
#
# Copyright (c) 2026 Ga Hing Woo
# SPDX-License-Identifier: GPL-2.0-only
param([string[]]$Exe, [int]$Runs = 5, [string[]]$Pages = @('Overview'), [switch]$Cold, [switch]$Tour, [string]$Out = "$env:TEMP\rockchip-tools-start")
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:ProgramFiles 'Rockchip Tools'
if (-not $Exe) { $Exe = "$root\versions\$((Get-Content "$root\app.json" -Raw | ConvertFrom-Json).current)\RockchipTools.exe" }
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -TypeDefinition @'
using System; using System.ComponentModel; using System.Diagnostics; using System.Runtime.InteropServices; using System.Threading;
public static class StartCheck {
    delegate bool Proc(IntPtr h, IntPtr p);
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool EnumWindows(Proc f, IntPtr p);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect r);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    // The first window of the process that can be seen; 0 after so many seconds.
    public static IntPtr Window(Process p, int seconds) {
        for (var end = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < end && !p.HasExited; Thread.Sleep(5)) {
            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr x) {
                int pid; Rect r; GetWindowThreadProcessId(h, out pid);
                if (pid == p.Id && IsWindowVisible(h) && GetWindowRect(h, out r) && r.Right - r.Left > 200 && r.Bottom - r.Top > 100) found = h;
                return found == IntPtr.Zero;
            }, IntPtr.Zero);
            if (found != IntPtr.Zero) return found;
        }
        return IntPtr.Zero;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct Privileges { public int Count; public long Luid; public int Attributes; }
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr p, int access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValueW(string s, string n, out long luid);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr t, bool off, ref Privileges p, int n, IntPtr a, IntPtr b);
    [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int what, ref int command, int size);
    // SystemMemoryListInformation: empty the working sets, write what is
    // changed, drop what is only kept.
    public static void Forget() {
        IntPtr t; Privileges p = new Privileges(); p.Count = 1; p.Attributes = 2;
        if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x28, out t) || !LookupPrivilegeValueW(null, "SeProfileSingleProcessPrivilege", out p.Luid) ||
            !AdjustTokenPrivileges(t, false, ref p, 0, IntPtr.Zero, IntPtr.Zero) || Marshal.GetLastWin32Error() != 0) throw new Win32Exception();
        foreach (int c in new int[] { 2, 3, 4 }) { int n = c; int r = NtSetSystemInformation(80, ref n, 4); if (r != 0) throw new Exception("NtSetSystemInformation " + c + ": " + r.ToString("x")); }
    }
}
'@
$began = Get-Date
$ui = [System.Windows.Automation.AutomationElement]
$type = [System.Windows.Automation.ControlType]
function Is($property, $value) { New-Object System.Windows.Automation.PropertyCondition $property, $value }
$build = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion').CurrentBuildNumber
$bar = Is $ui::ControlTypeProperty $type::ProgressBar
function Get-Sign([string]$page, [string]$version) {
    switch ($page) {
        'Overview' { Is $ui::NameProperty $build }
        'Updates'  { Is $ui::NameProperty $version }
        'Ssh'      { New-Object System.Windows.Automation.AndCondition (Is $ui::IsTogglePatternAvailableProperty $true), (Is $ui::IsEnabledProperty $true) }
        'Help'     { Is $ui::ControlTypeProperty $type::Hyperlink }
        'About'    { Is $ui::ControlTypeProperty $type::ComboBox }
        # Without the monitor on this computer the page has no settings: no values.
        'Monitor'  { Is $ui::ControlTypeProperty $type::ComboBox }
    }
}
function Get-Middle($numbers) {
    $n = @($numbers | Where-Object { $null -ne $_ } | Sort-Object)
    if ($n.Count) { [Math]::Round(($n[[Math]::Floor(($n.Count - 1) / 2)] + $n[[Math]::Floor($n.Count / 2)]) / 2) }
}
function Start-App([string]$file, [string[]]$words) {
    if ($Cold) { [StartCheck]::Forget(); Start-Sleep -Seconds 2 }
    $i = New-Object System.Diagnostics.ProcessStartInfo $file, ($words -join ' ')
    $i.UseShellExecute = $false
    $i.WorkingDirectory = Split-Path $file
    [System.Diagnostics.Process]::Start($i)
}
function Stop-App($p) {
    if (-not $p.HasExited) { $p.Kill() }
    $p.WaitForExit()
    # what it started, such as the look at Wi-Fi, is not to slow down the next
    Start-Sleep -Seconds 2
    for ($n = 0; $n -lt 60 -and (Get-Process powershell -ErrorAction SilentlyContinue | Where-Object { $_.Id -ne $PID -and $_.StartTime -ge $began }); $n++) { Start-Sleep -Seconds 1 }
}
function Measure-Start([string]$file, [string]$page) {
    $version = Split-Path (Split-Path $file) -Leaf
    $sign = Get-Sign $page $version
    $p = Start-App $file @('--page', $page)
    $t0 = $p.StartTime
    $r = [ordered]@{ version = $version; page = $page; cold = [bool]$Cold; window = $null; values = $null; done = $null }
    $h = [StartCheck]::Window($p, 120)
    if ($h -eq [IntPtr]::Zero) { Stop-App $p; throw "no window: $file" }
    $r.window = [Math]::Round(((Get-Date) - $t0).TotalMilliseconds)
    $w = $ui::FromHandle($h)
    $quiet = 0
    for ($end = (Get-Date).AddSeconds(90); (Get-Date) -lt $end -and $quiet -lt 3 -and ($page -ne 'Monitor' -or $r.values -or (Get-Date) -lt $t0.AddSeconds(20)); Start-Sleep -Milliseconds 40) {
        try {
            $now = [Math]::Round(((Get-Date) - $t0).TotalMilliseconds)
            if ($null -eq $r.values) { if ($w.FindFirst('Descendants', $sign)) { $r.values = $now } else { continue } }
            # three looks without a bar: the bar of the next step may follow
            if ($w.FindFirst('Descendants', $bar)) { $quiet = 0; $r.done = $null }
            else { if (-not $quiet++) { $r.done = $now } }
        } catch [System.Windows.Automation.ElementNotAvailableException], [System.Runtime.InteropServices.COMException] { }
    }
    Stop-App $p
    [pscustomobject]$r
}

$all = @(foreach ($page in $Pages) {
    for ($n = 1; $n -le $Runs; $n++) {
        foreach ($e in $Exe) {
            $r = Measure-Start $e $page
            Write-Host ('{0,-14} {1,-9} {2} {3}: window {4} ms, values {5} ms, done {6} ms' -f $r.version, $page, $(if ($Cold) { 'cold' } else { 'warm' }), $n, $r.window, $r.values, $r.done)
            $r
        }
    }
})
$name = if ($Cold) { 'cold' } else { 'warm' }
ConvertTo-Json $all | Set-Content "$Out\start-$name.json" -Encoding ascii
$lines = @("| $name start | version | window ms | values ms | done ms |", '| --- | --- | ---: | ---: | ---: |')
$lines += $all | Group-Object page, version | ForEach-Object {
    $g = $_.Group
    '| {0} | {1} | {2} | {3} | {4} |' -f $g[0].page, $g[0].version, (Get-Middle $g.window), (Get-Middle $g.values), (Get-Middle $g.done)
}

if ($Tour) {
    $marks = @(foreach ($e in $Exe) {
        $version = Split-Path (Split-Path $e) -Leaf
        if ($version -eq '0.1.0') { continue }
        for ($n = 1; $n -le $Runs; $n++) {
            $file = "$Out\tour-$name-$version-$n.jsonl"
            Remove-Item $file -ErrorAction SilentlyContinue
            $p = Start-App $e @('--startup-times', "`"$file`"", '--tour')
            if (-not $p.WaitForExit(400000)) { Stop-App $p; throw 'the tour does not end' }
            Stop-App $p
            $seen = @{}
            $opened = 0
            foreach ($l in Get-Content $file) {
                $m = $l | ConvertFrom-Json
                $page = if ($m.PSObject.Properties['page']) { $m.page } else { '' }
                if ($m.event -eq 'page_open') { $opened = $m.ms; $seen[$page] = 1 + $seen[$page] }
                # A page after the first counts from the click.
                $first = $seen.Count -le 1 -and $seen[$page] -le 1
                [pscustomobject]@{
                    version = $version; mark = ($m.event + $(if ($page) { " $page $($seen[$page])" }))
                    ms = $(if ($first -or -not $page) { $m.ms } else { $m.ms - $opened }); all = $m; first = $first
                }
            }
        }
    })
    foreach ($g in $marks | Group-Object version) {
        $lines += '', "| $name, inside $($g.Name) | ms | CPU ms | methods compiled | compiling ms | assemblies | reads | MB read | processes | requests | registry keys |", '| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |'
        foreach ($k in $g.Group | Group-Object mark) {
            $a = $k.Group.all
            $lines += '| {0} | {1} | {2} | {3} | {4} | {5} | {6} | {7} | {8} | {9} | {10} |' -f $k.Name, (Get-Middle $k.Group.ms), (Get-Middle $a.cpu_ms), (Get-Middle $a.jit_methods),
                (Get-Middle $a.jit_ms), (Get-Middle $a.assemblies), (Get-Middle $a.io_reads), [Math]::Round((Get-Middle $a.io_read_bytes) / 1MB, 1), (Get-Middle $a.processes), (Get-Middle $a.requests), (Get-Middle $a.registry)
        }
    }
}
$lines | Set-Content "$Out\start-$name.md" -Encoding ascii
$lines | Write-Host
