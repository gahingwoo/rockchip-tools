# SPDX-License-Identifier: GPL-2.0-only
# check-start-ci.ps1 -Zip <package.zip> -Old <0.1.0.zip> -Out <folder>: this
# build and the released 0.1.0 by turns, on a machine that calls itself a
# TaishanPi 3M. For CI only.
param([Parameter(Mandatory = $true)][string]$Zip, [Parameter(Mandatory = $true)][string]$Old, [string]$Out = 'start')
. "$PSScriptRoot\check-common.ps1"

# As the setup program puts them, without the monitor.
$exe = foreach ($z in $Old, $Zip) {
    $version = [IO.Path]::GetFileName($z) -replace '^rockchip-tools-|-windows-arm64\.zip$', ''
    Expand-Archive $z "$Dir\new"
    New-Item -ItemType Directory "$Dir\versions" -Force | Out-Null
    Move-Item "$Dir\new\rockchip-tools" "$Dir\versions\$version"
    Remove-Item "$Dir\new"
    '{"current":"' + $version + '","previous":null,"id":"1"}' | Set-Content "$Dir\app.json" -Encoding ascii -NoNewline
    "$Dir\versions\$version\RockchipTools.exe"
}
# The monitor lies beside the versions; its page is empty without it.
Copy-Item "$Dir\versions\$version\tools\rk-monitor.exe" $Dir
Copy-Item "$Dir\versions\0.1.0\tools\rk-monitor.exe" "$PWD\old-monitor.exe"
$product = (Get-ItemProperty $Bios).SystemProductName
Set-Product 'JLCLab (LCKFB) TaishanPi 3M'
$check = "$PSScriptRoot\check-start.ps1"
$log = Join-Path $User 'error.log'
New-Item -ItemType Directory -Force $Out | Out-Null
Write-Host "$((Get-ChildItem "$env:SystemRoot\System32\DriverStore\FileRepository" -Directory).Count) folders in the driver store, $((Get-ChildItem "$env:SystemRoot\INF\oem*.inf").Count) drivers that are not Windows' own"
Get-MpComputerStatus -ErrorAction SilentlyContinue | Select-Object RealTimeProtectionEnabled | Out-Host

Write-Host '--- once each, so that both know what they keep'
# In the PowerShell a board has.
& "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -Command "& '$check' -Exe '$($exe -join "','")' -Runs 1 -Pages Overview, Updates -Tour -Out '$Out\first'"
if ($LASTEXITCODE -ne 0) { throw 'check-start.ps1 in Windows PowerShell' }
Write-Host '--- cold'
& $check -Exe $exe -Runs 8 -Cold -Tour -Out $Out
Write-Host '--- warm'
& $check -Exe $exe -Runs 5 -Tour -Pages Overview, Updates, Ssh, Monitor, Help, About -Out $Out

# The look for updates is due and GitHub does not answer: 192.0.2.0/24 leads nowhere.
Write-Host '--- due, no answer'
$hosts = "$env:SystemRoot\System32\drivers\etc\hosts"
$before = [IO.File]::ReadAllText($hosts)
$list = Join-Path $User 'last-check.json'
try {
    [IO.File]::WriteAllText($hosts, $before + "`r`n192.0.2.1 api.github.com`r`n192.0.2.1 github.com`r`n")
    ipconfig /flushdns | Out-Null
    foreach ($page in 'Overview', 'Updates') {
        foreach ($n in 1..3) {
            foreach ($e in $exe) {
                (Get-Content $list -Raw) -replace '"time":"[^"]*"', '"time":"2026-01-01T00:00:00+00:00"' | Set-Content $list -Encoding ascii -NoNewline
                & $check -Exe $e -Runs 1 -Pages $page -Out "$Out\due\$page-$n-$(Split-Path (Split-Path $e) -Leaf)" 6>$null
            }
        }
    }
} finally { [IO.File]::WriteAllText($hosts, $before); ipconfig /flushdns | Out-Null }
$due = @(Get-ChildItem "$Out\due" -Recurse -Filter *.json | ForEach-Object { Get-Content $_.FullName -Raw | ConvertFrom-Json })
$lines = '| due, no answer | version | window ms | values ms | done ms |', '| --- | --- | ---: | ---: | ---: |'
foreach ($g in $due | Group-Object page, version) {
    $m = foreach ($k in 'window', 'values', 'done') { $v = @($g.Group.$k | Sort-Object); if ($null -eq $v[1]) { 'never (90 s)' } else { $v[1] } }
    $lines += "| $($g.Group[0].page) | $($g.Group[0].version) | $($m -join ' | ') |"
}
$lines | Set-Content "$Out\start-due.md" -Encoding ascii
$lines | Write-Host

Write-Host '--- the opacity of the monitor: written by the slider, and no slider with an old monitor'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -Namespace Win -Name Dpi -MemberDefinition @'
[DllImport("user32.dll")] public static extern IntPtr GetWindowDpiAwarenessContext(IntPtr h);
[DllImport("user32.dll")] public static extern int GetAwarenessFromDpiAwarenessContext(IntPtr c);
'@
$UI = [System.Windows.Automation.AutomationElement]
function Use-MonitorPage([string]$Exe, [scriptblock]$Do) {
    $p = Start-Process $Exe -ArgumentList '--page', 'Monitor', '--lang', 'en-US' -PassThru
    Start-Sleep -Seconds 12
    $p.Refresh()
    Write-Host "$Exe`: DPI awareness $([Win.Dpi]::GetAwarenessFromDpiAwarenessContext([Win.Dpi]::GetWindowDpiAwarenessContext($p.MainWindowHandle))) (0 none, 1 system, 2 per monitor)"
    $c = New-Object System.Windows.Automation.PropertyCondition $UI::ControlTypeProperty, ([System.Windows.Automation.ControlType]::Slider)
    & $Do $UI::FromHandle($p.MainWindowHandle).FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
    Stop-Process -InputObject $p -Force
    Wait-Process -InputObject $p -ErrorAction SilentlyContinue
}
Use-MonitorPage $exe[0] { param($slider) if ($slider) { throw 'a slider in 0.1.0' } }
Use-MonitorPage $exe[1] {
    param($slider)
    if (-not $slider) { throw 'no slider' }
    $range = $slider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
    Write-Host "slider '$($slider.Current.Name)', '$($slider.Current.HelpText)', '$($slider.Current.ItemStatus)', $($range.Current.Value) of $($range.Current.Minimum) to $($range.Current.Maximum), by $($range.Current.SmallChange)"
    if ($slider.Current.Name -ne 'Background opacity (%)' -or -not $slider.Current.IsKeyboardFocusable) { throw 'the slider without its name or the keyboard' }
    if ((Get-Item $MonitorKey -ErrorAction SilentlyContinue).Property -contains 'WidgetOpacity') { throw 'written without being asked' }
    foreach ($v in 90, 80, 70, 60, 50, 40) { $range.SetValue($v) }
    Start-Sleep -Seconds 1
    $is = (Get-ItemProperty $MonitorKey).WidgetOpacity
    if ($is -ne 40) { throw "WidgetOpacity is '$is', not 40" }
}
Remove-Item $MonitorKey -Recurse
Copy-Item "$PWD\old-monitor.exe" "$Dir\rk-monitor.exe" -Force
Use-MonitorPage $exe[1] { param($slider) if ($slider) { throw 'a slider with a monitor that does not know it' } }
Set-Product $product
if (Test-Path $log) { Get-Content $log | Write-Host; throw 'the window wrote an error' }
if ($env:GITHUB_STEP_SUMMARY) { 'start-cold.md', 'start-warm.md', 'start-due.md' | ForEach-Object { Get-Content "$Out\$_"; '' } | Add-Content $env:GITHUB_STEP_SUMMARY }
# Times differ from run to run; the work before the window does not.
foreach ($f in Get-ChildItem $Out -Filter tour-*.jsonl) {
    $w = Get-Content $f.FullName | ForEach-Object { $_ | ConvertFrom-Json } | Where-Object event -eq 'window'
    if (-not $w) { throw "$($f.Name): no window" }
    if ($w.requests -or $w.processes -or $w.files -gt 3) { throw "$($f.Name): before the window $($w.requests) requests, $($w.processes) programs, $($w.files) files" }
}
