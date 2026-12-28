// SPDX-License-Identifier: GPL-2.0-only
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using RockchipTools.Core;

namespace RockchipTools.App;

// The size of the window at the start, its smallest size, and what remains of
// both on a monitor with another scaling. XAML itself scales the window when
// the DPI changes; it knows neither a smallest size nor a screen that is too small.
internal static unsafe class WindowBounds
{
    private const uint GetMinMaxInfo = 0x24, EnterSizeMove = 0x231, ExitSizeMove = 0x232, DpiChanged = 0x2E0;

    private static AppWindow? _window;
    private static bool _moving, _changed;

    public static void Set(AppWindow window, nint handle)
    {
        _window = window;
        Move(WindowSize.Start(GetDpiForWindow(handle), Area()));
        SetWindowSubclass(handle, &Proc, 1, 0);
    }

    private static Box Area()
    {
        var a = DisplayArea.GetFromWindowId(_window!.Id, DisplayAreaFallback.Nearest).WorkArea;
        return new Box(a.X, a.Y, a.Width, a.Height);
    }

    private static void Move(Box b) => _window!.MoveAndResize(new Windows.Graphics.RectInt32(b.X, b.Y, b.Width, b.Height));

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint Proc(nint handle, uint message, nint w, nint l, nuint id, nuint data)
    {
        nint result = DefSubclassProc(handle, message, w, l);
        try
        {
            switch (message)
            {
                case GetMinMaxInfo:
                    var least = WindowSize.Least(GetDpiForWindow(handle), Area());
                    var smallest = (int*)l + 6;     // MINMAXINFO.ptMinTrackSize
                    smallest[0] = least.Width;
                    smallest[1] = least.Height;
                    return 0;
                case EnterSizeMove:
                    _moving = true;
                    break;
                case DpiChanged:
                    _changed = true;
                    if (!_moving) Fit(handle);
                    break;
                case ExitSizeMove:      // not while the user still drags it
                    _moving = false;
                    if (_changed) Fit(handle);
                    break;
            }
        }
        catch (Exception e) { ErrorLog.Write(e); }      // nothing may leave a window procedure
        return result;
    }

    private static void Fit(nint handle)
    {
        _changed = false;
        if (IsZoomed(handle) || IsIconic(handle)) return;
        var now = new Box(_window!.Position.X, _window.Position.Y, _window.Size.Width, _window.Size.Height);
        var fit = WindowSize.Fit(now, Area());
        if (fit != now) Move(fit);
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);

    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(nint window, delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nuint, nuint, nint> proc, nuint id, nuint data);

    [DllImport("comctl32.dll")]
    private static extern nint DefSubclassProc(nint window, uint message, nint w, nint l);
}
