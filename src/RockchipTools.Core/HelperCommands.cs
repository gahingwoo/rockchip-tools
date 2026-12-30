// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core;

// One accepted helper call with its arguments.
public sealed record HelperCommand(string Name, IReadOnlyList<string> Arguments);

// The fixed list of commands the elevated helper accepts. Anything else is
// refused. Ids and values are short lower-case names, so no path and no
// script text can cross from the window to the elevated side.
public static class HelperCommands
{
    public const string UpdateInstall = "update install";
    // Run by tasks as SYSTEM: what DeviceChanger wrote down, and the graphics guard.
    public const string DevicesApply = "devices apply";
    public const string GraphicsGuard = "graphics guard";
    // The watch over changed display settings.
    public const string SettingsTrial = "settings trial";

    public const int MaxNameLength = 64;

    // Command name and the options it takes, in the only accepted order.
    private static readonly (string Name, string[] Options)[] Table =
    {
        (UpdateInstall, new[] { "--id" }),
        (DevicesApply, Array.Empty<string>()),
        (GraphicsGuard, Array.Empty<string>()),
        (SettingsTrial, Array.Empty<string>()),
    };

    public static IReadOnlyList<string> Names { get; } =
        Array.AsReadOnly(Table.Select(t => t.Name).ToArray());

    // Same rule as ^[a-z0-9_]{1,64}$ with no trailing newline allowed.
    public static bool IsValidName(string? text)
    {
        if (text is null || text.Length < 1 || text.Length > MaxNameLength)
        {
            return false;
        }

        foreach (char c in text)
        {
            bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_';
            if (!ok)
            {
                return false;
            }
        }

        return true;
    }

    public static bool TryParse(string[] args, out HelperCommand cmd, out string error)
    {
        cmd = new HelperCommand(string.Empty, Array.Empty<string>());
        error = string.Empty;

        if (args is null || args.Length < 2 || args[0] is null || args[1] is null)
        {
            error = "expected one of: " + string.Join(", ", Names);
            return false;
        }

        foreach (var (known, options) in Table)
        {
            // The two words must match one by one, so "update install" given
            // as a single argument is not accepted.
            string[] words = known.Split(' ');
            if (!string.Equals(args[0], words[0], StringComparison.Ordinal) ||
                !string.Equals(args[1], words[1], StringComparison.Ordinal))
            {
                continue;
            }

            int expected = 2 + (options.Length * 2);
            if (args.Length != expected)
            {
                error = $"'{known}' takes exactly: {string.Join(" ", options.Select(o => o + " NAME"))}";
                return false;
            }

            var list = new List<string>(expected) { words[0], words[1] };
            for (int i = 0; i < options.Length; i++)
            {
                string option = args[2 + (i * 2)];
                string value = args[3 + (i * 2)];
                if (!string.Equals(option, options[i], StringComparison.Ordinal))
                {
                    error = $"'{known}' expects {options[i]} at this position";
                    return false;
                }

                if (!IsValidName(value))
                {
                    error = $"the value of {options[i]} must match ^[a-z0-9_]{{1,64}}$";
                    return false;
                }

                list.Add(option);
                list.Add(value);
            }

            cmd = new HelperCommand(known, list.AsReadOnly());
            return true;
        }

        error = "unknown command; expected one of: " + string.Join(", ", Names);
        return false;
    }
}
