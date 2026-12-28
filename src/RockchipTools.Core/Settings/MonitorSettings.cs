// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core;

// Where the monitor's compact view is, as rk-monitor numbers it (WidgetPlace).
public enum MonitorPlace { Desktop = 0, OnTop = 1, WhenOpened = 2 }

// The settings of rk-monitor.exe, the monitor in the tray and on the desktop.
public sealed record MonitorOptions(MonitorPlace Place, bool ClickThrough, bool SwitchHeadphones, bool StartWithWindows)
{
    // In percent, 100 is opaque. Null: none chosen, and the monitor has its own.
    public int? Opacity { get; init; }
    // False: this monitor is older than the setting.
    public bool HasOpacity { get; init; }
}

// rk-monitor reads them from the user's hive, else from the machine's, where
// the installer puts its defaults, and follows a change within a second.
public sealed class MonitorSettings(IRegistry user, IRegistry machine)
{
    public const string Key = @"Software\RK3576\Monitor";

    public const int LeastOpacity = 20;

    // The first version of rk-monitor.exe that knows the opacity.
    public static bool KnowsOpacity(int major, int minor) => major > 0 || minor >= 2;

    public MonitorOptions Read(bool hasOpacity = false)
    {
        var place = user.ReadDword(Key, "WidgetPlace") ?? (Get("Widget", 0) != 0 ? 0u : 2u);
        return new MonitorOptions(place <= 2 ? (MonitorPlace)place : MonitorPlace.Desktop,
            Get("WidgetClickThrough", 0) != 0, Get("AutoSwitchHeadphones", 1) != 0, Get("NoAutostart", 0) == 0)
        {
            HasOpacity = hasOpacity,
            Opacity = hasOpacity && (user.ReadDword(Key, "WidgetOpacity") ?? machine.ReadDword(Key, "WidgetOpacity")) is uint o
                ? (int)Math.Clamp(o, LeastOpacity, 100u) : null,
        };
    }

    // By itself, because it is written while the user drags the slider.
    public void WriteOpacity(int? percent)
    {
        if (percent is int p) user.WriteDword(Key, "WidgetOpacity", (uint)Math.Clamp(p, LeastOpacity, 100));
        else user.DeleteValue(Key, "WidgetOpacity");
    }

    // All but the opacity.
    public void Write(MonitorOptions o)
    {
        user.WriteDword(Key, "WidgetPlace", (uint)o.Place);
        // what versions up to 0.8 read
        user.WriteDword(Key, "Widget", o.Place == MonitorPlace.WhenOpened ? 0u : 1u);
        user.WriteDword(Key, "WidgetClickThrough", o.ClickThrough ? 1u : 0u);
        user.WriteDword(Key, "AutoSwitchHeadphones", o.SwitchHeadphones ? 1u : 0u);
        user.WriteDword(Key, "NoAutostart", o.StartWithWindows ? 0u : 1u);
    }

    // The compact view and the large one go back to where they start.
    public void ResetPlace()
    {
        foreach (var name in new[] { "WidgetX", "WidgetY", "PopupX", "PopupY" })
        {
            if (user.ReadDword(Key, name) is not null) user.DeleteValue(Key, name);
        }
    }

    private uint Get(string name, uint other) => user.ReadDword(Key, name) ?? machine.ReadDword(Key, name) ?? other;
}
