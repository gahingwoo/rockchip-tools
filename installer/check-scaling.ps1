# SPDX-License-Identifier: GPL-2.0-only
# For check-install.ps1, which has the functions it uses: the window on a screen
# with a scaling. Windows has no documented call to set it; this one is what its
# Settings use. Without a screen that scales, the part at 100 % remains.
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class Scaling {
    static readonly int[] Steps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint f, out uint p, out uint m);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint f, ref uint p, byte[] paths, ref uint m, byte[] modes, IntPtr t);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(int[] p);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(int[] p);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetWindowDpiAwarenessContext(IntPtr h);
    [DllImport("user32.dll")] public static extern bool AreDpiAwarenessContextsEqual(IntPtr a, IntPtr b);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, int[] r);
    // Type, size, adapter (2), source, then the values.
    static int[] Packet(int type, int values) {
        uint p, m;
        if (GetDisplayConfigBufferSizes(2, out p, out m) != 0 || p == 0) return null;
        var paths = new byte[72 * p]; var modes = new byte[64 * m];
        if (QueryDisplayConfig(2, ref p, paths, ref m, modes, IntPtr.Zero) != 0) return null;
        var x = new int[5 + values];
        x[0] = type; x[1] = x.Length * 4;
        for (int i = 0; i < 3; i++) x[2 + i] = BitConverter.ToInt32(paths, 4 * i);
        return x;
    }
    // What Settings would offer.
    public static int[] Percents() {
        var x = Packet(-3, 3);
        if (x == null || DisplayConfigGetDeviceInfo(x) != 0) return new int[0];
        var all = new int[x[7] - x[5] + 1];
        Array.Copy(Steps, all, Math.Min(all.Length, Steps.Length));
        return all;
    }
    public static bool Set(int percent) {
        var x = Packet(-3, 3); var y = Packet(-4, 1);
        if (x == null || DisplayConfigGetDeviceInfo(x) != 0) return false;
        y[5] = Array.IndexOf(Steps, percent) + x[5];
        return DisplayConfigSetDeviceInfo(y) == 0;
    }
}
'@
function Get-Rect($p) { $r = New-Object int[] 4; [Scaling]::GetWindowRect($p.MainWindowHandle, $r) | Out-Null; [pscustomobject]@{ X = $r[0]; Y = $r[1]; Width = $r[2] - $r[0]; Height = $r[3] - $r[1] } }
function Assert-Window($p, [int]$percent, [string]$what) {
    $dpi = [Scaling]::GetDpiForWindow($p.MainWindowHandle)
    if ($dpi -ne 96 * $percent / 100) { throw "$what`: drawn for $dpi DPI, the screen has $percent %" }
    $a = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $r = Get-Rect $p
    $w = [Math]::Min(1000 * $percent / 100, $a.Width); $h = [Math]::Min(740 * $percent / 100, $a.Height)
    Write-Host "$what`: $dpi DPI, $($r.Width)x$($r.Height) of $($a.Width)x$($a.Height)"
    if ([Math]::Abs($r.Width - $w) -gt 3 -or [Math]::Abs($r.Height - $h) -gt 3) { throw "$what`: $($r.Width)x$($r.Height), not ${w}x$h" }
}
function Test-Scaling {
    $all = @([Scaling]::Percents())
    Write-Host "--- scaling: this screen has $all %"
    if (-not $all) { $all = @(100) }
    foreach ($s in $all) {
        if ($s -ne 100) { if (-not [Scaling]::Set($s)) { throw "scaling $s %" }; Start-Sleep -Seconds 3 }
        $p = Start-Window ($demo + '--page', 'Monitor', '--lang', 'zh-Hans') 6
        if (-not [Scaling]::AreDpiAwarenessContextsEqual([Scaling]::GetWindowDpiAwarenessContext($p.MainWindowHandle), [IntPtr]-4)) { throw 'the window is not per monitor DPI aware (v2)' }
        Assert-Window $p $s "start at $s %"
        $r = Get-Rect $p
        Save-Picture $p "scaling-$s" $r.Width $r.Height
        [Win.Api]::MoveWindow($p.MainWindowHandle, 0, 0, 100, 100, $true) | Out-Null
        Start-Sleep -Milliseconds 500
        $r = Get-Rect $p
        if ($r.Width -ne 520 * $s / 100 -or $r.Height -ne 360 * $s / 100) { throw "smallest at $s %: $($r.Width)x$($r.Height)" }
        Assert-Inside $p "smallest at $s %"
        Stop-Window $p
    }
    if ($all.Count -lt 2) { return }
    # As when the window goes to another monitor: it is open and the DPI changes.
    [Scaling]::Set(100) | Out-Null; Start-Sleep -Seconds 3
    $p = Start-Window ($demo + '--page', 'Overview', '--lang', 'en-US') 6
    foreach ($s in $all[-1], 100) {
        [Scaling]::Set($s) | Out-Null
        Start-Sleep -Seconds 4
        $dpi = [Scaling]::GetDpiForWindow($p.MainWindowHandle)
        $r = Get-Rect $p
        $a = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
        Write-Host "changed to $s % while open: $dpi DPI, $($r.Width)x$($r.Height) of $($a.Width)x$($a.Height)"
        if ($dpi -ne 96 * $s / 100) { throw "the window stays at $dpi DPI" }
        if ($r.Width -gt $a.Width -or $r.Height -gt $a.Height) { throw 'the window is larger than the screen' }
    }
    Stop-Window $p
}
