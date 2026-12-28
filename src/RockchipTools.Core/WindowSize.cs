// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core;

public readonly record struct Box(int X, int Y, int Width, int Height);

// How large the window is, in pixels of the monitor it is on. The numbers are
// for 100 %, and the window is never larger than the screen without the taskbar.
public static class WindowSize
{
    public const int Width = 1000, Height = 740, MinWidth = 520, MinHeight = 360;

    public static Box Start(uint dpi, Box area)
    {
        int w = Math.Min(Scale(Width, dpi), area.Width), h = Math.Min(Scale(Height, dpi), area.Height);
        return new Box(area.X + ((area.Width - w) / 2), area.Y + ((area.Height - h) / 2), w, h);
    }

    public static (int Width, int Height) Least(uint dpi, Box area) =>
        (Math.Min(Scale(MinWidth, dpi), area.Width), Math.Min(Scale(MinHeight, dpi), area.Height));

    // On a monitor with a larger scaling a window can become larger than the screen.
    public static Box Fit(Box window, Box area)
    {
        int w = Math.Min(window.Width, area.Width), h = Math.Min(window.Height, area.Height);
        if (w == window.Width && h == window.Height) return window;
        return new Box(Math.Clamp(window.X, area.X, area.X + area.Width - w),
            Math.Clamp(window.Y, area.Y, area.Y + area.Height - h), w, h);
    }

    private static int Scale(int units, uint dpi) => (int)(units * dpi / 96);
}
