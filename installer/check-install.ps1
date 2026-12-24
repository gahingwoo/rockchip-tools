# SPDX-License-Identifier: GPL-2.0-only
# check-install.ps1 -Setup <setup.exe>: install without questions, start the
# window, look at what it loaded, uninstall, and look for what is left.
# For CI only: it installs on the machine it runs on.
param([Parameter(Mandatory = $true)][string]$Setup, [string]$Pictures)
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:ProgramW6432 'Rockchip Tools App'
$lnk = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\Rockchip Tools.lnk'
$arp = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\RockchipToolsApp'

$p = Start-Process -FilePath $Setup -ArgumentList '/S' -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "setup exit $($p.ExitCode)" }
$version = (Get-Content "$dir\app.json" -Raw | ConvertFrom-Json).current
$now = "$dir\versions\$version"
foreach ($f in "$dir\RockchipTools.exe", "$now\RockchipTools.exe", "$now\rktool-helper.exe", "$now\rktool.exe", "$dir\uninstall.exe", $lnk) {
    if (-not (Test-Path -LiteralPath $f)) { throw "missing after the install: $f" }
}
Get-ItemProperty $arp | Format-List DisplayName, DisplayVersion, EstimatedSize

# The helper starts, and refuses what it does not know (exit 2).
& "$now\rktool-helper.exe" no such command
if ($LASTEXITCODE -ne 2) { throw "helper: exit $LASTEXITCODE" }

$log = Join-Path $env:LOCALAPPDATA 'Rockchip Tools App\error.log'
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
# A picture of the window, to look at; also when something lies above it.
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Namespace Win -Name Api -MemberDefinition '[DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int t, bool r); [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);'
function Save-Picture($p, [string]$name) {
    if (-not $Pictures) { return }
    New-Item -ItemType Directory -Force $Pictures | Out-Null
    $s = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    [Win.Api]::MoveWindow($p.MainWindowHandle, 0, 0, $s.Width, $s.Height, $true) | Out-Null
    Start-Sleep -Seconds 2
    $b = New-Object System.Drawing.Bitmap $s.Width, $s.Height
    $g = [System.Drawing.Graphics]::FromImage($b)
    $dc = $g.GetHdc()
    [Win.Api]::PrintWindow($p.MainWindowHandle, $dc, 2) | Out-Null
    $g.ReleaseHdc($dc)
    $b.Save((Join-Path $Pictures "$name.png"))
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
    Stop-Process -InputObject $p -Force
    Wait-Process -InputObject $p -ErrorAction SilentlyContinue
}
foreach ($lang in 'en-US', 'zh-Hans') {
    Test-UpdatesPage $lang
    foreach ($page in 'Overview', 'Updates', 'Hardware', 'Monitor', 'Disks', 'Help') {
        $p = Start-Window @('--demo', '--page', $page, '--lang', $lang) 6
        Save-Picture $p "$page-$lang"
        Stop-Process -InputObject $p -Force
        Wait-Process -InputObject $p -ErrorAction SilentlyContinue
    }
}
# The same two pages with what is really on this machine.
foreach ($page in 'Overview', 'Updates') {
    $p = Start-Window @('--page', $page, '--lang', 'zh-Hans') 15
    Save-Picture $p "$page-real"
    Stop-Process -InputObject $p -Force
    Wait-Process -InputObject $p -ErrorAction SilentlyContinue
}

# The way the Start menu goes: the starter starts the current version.
# (-Wait would wait for the window as well.)
$s = Start-Process -FilePath "$dir\RockchipTools.exe" -PassThru
if (-not $s.WaitForExit(100000)) { throw 'the starter does not end' }
Start-Sleep -Seconds 10
$app = Get-Process RockchipTools | Where-Object { $_.Path -eq "$now\RockchipTools.exe" }
if (-not $app) { throw 'the starter did not start the window' }
if (-not (Test-Path (Join-Path (Split-Path $log) 'start\started-*'))) { throw 'no mark that the window started' }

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
foreach ($f in $dir, $lnk, $arp, (Split-Path $log)) { if (Test-Path -LiteralPath $f) { $left += $f } }
if (Get-Process -Name RockchipTools -ErrorAction SilentlyContinue) { $left += 'the running window' }
if ($left) { Get-ChildItem -LiteralPath $dir -Recurse -ErrorAction SilentlyContinue | Select-Object -First 20 | Out-Host; throw "left after the uninstall: $($left -join ', ')" }
Write-Host 'Uninstalled, nothing left.'
exit 0
