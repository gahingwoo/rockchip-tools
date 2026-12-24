// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using RockchipTools.Core;

namespace RockchipTools.App;

public partial class App : Application
{
    // The window never changes the system itself. Until the script
    // functions (rktool.exe, docs/interface.md) exist, fixed data is shown.
    public static IToolBackend Backend { get; private set; } = new FakeBackend();

    private Window? _window;

    public App()
    {
        UnhandledException += (_, e) => ErrorLog.Write(e.Exception);
        // --lang zh-Hans or en-US: another language than the one of Windows.
        if (Option("--lang") is string language)
            Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = language;
        InitializeComponent();
    }

    // The word after a command line option, or null.
    public static string? Option(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        return i > 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            _window = new MainWindow();
            _window.Activate();
        }
        catch (Exception e)
        {
            ErrorLog.Write(e);
            throw;
        }
    }
}
