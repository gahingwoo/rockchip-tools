// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using RockchipTools.Core;
using RockchipTools.Core.Update;

namespace RockchipTools.App;

public partial class App : Application
{
    // --demo: made-up data, for the pictures the tests take. A released
    // version does not know it: what it shows is always real.
    public static bool IsDemo { get; } =
        AppVersion.Number.Contains('-') && Environment.GetCommandLineArgs().Contains("--demo");

    public static IToolBackend Backend { get; } = IsDemo
        ? new FakeBackend { StepDelay = TimeSpan.FromMilliseconds(300), Control = RemoteControl.Parse(DemoControl(), AppVersion.Number)! }
        : new WindowsBackend(AppContext.BaseDirectory, AppVersion.Number, ErrorLog.Folder);

    private static byte[] DemoControl() => """
        {"schema":1,
         "closed":[{"function":"update-charsiu","reason":{"en":"Its setup program stops half way.","zh-Hans":"安装程序会中途停止。"}},
                   {"function":"wifi-fix","reason":{"en":"Update the drivers first.","zh-Hans":"请先更新驱动。"}}],
         "notice":{"id":"demo","text":{"en":"Made-up notice: drivers 0.8.3 repair Wi-Fi on the TaishanPi 3M.","zh-Hans":"示例通知：驱动 0.8.3 修复了泰山派 3M 的 Wi-Fi。"},
                   "url":"https://github.com/gahingwoo/woa-rockchip/releases"}}
        """u8.ToArray();

    private Window? _window;

    public App()
    {
        Startup.Mark("app");
        UnhandledException += (_, e) => ErrorLog.Write(e.Exception);
        // --lang zh-Hans or en-US, or the choice of the user: another language
        // than the one of Windows.
        if ((Option("--lang") ?? new LanguageChoice(ErrorLog.Folder).Read()) is string language)
            Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = language;
        InitializeComponent();
        Startup.Mark("app_made");
    }

    // The word after a command line option, or null.
    public static string? Option(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        return i > 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    // Starts the version that is current now and ends this one.
    public static void Restart()
    {
        if (Backend is WindowsBackend b && b.RestartApp()) Current.Exit();
    }

    public static void RestartWindows()
    {
        string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            Path.Combine(system, "shutdown.exe"), "/r /t 0") { UseShellExecute = false, CreateNoWindow = true });
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            Startup.Mark("launched");
            _window = new MainWindow();
            Startup.Mark("window_made");
            // The starter waits for this mark after an update.
            if (AppLayout.Of(AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles))
                    ?.ReadState() is AppState state && state.Current == AppVersion.Number &&
                _window.Content is FrameworkElement content)
                content.Loaded += (_, _) => new StartMarks(ErrorLog.Folder).Set(StartPlan.Started, state);
            // Requests that still run kept the program there for some ten
            // seconds after its window. The helper is a process of its own.
            _window.Closed += (_, _) => new Thread(() =>
            {
                Thread.Sleep(1000);
                Environment.Exit(0);
            }) { IsBackground = true }.Start();
            Startup.MarkFrame("window");
            _window.Activate();
            Startup.Mark("activated");
        }
        catch (Exception e)
        {
            ErrorLog.Write(e);
            throw;
        }
        // At most once a day, and only when the user left it on.
        _ = CheckForUpdatesAsync();
        _ = WatchControlAsync();
    }

    // On the thread of the window.
    public static event Action? ControlChanged;

    // cloud/control.json: now, and again while the window stays open.
    private static async Task WatchControlAsync()
    {
        while (true)
        {
            try { if (await Backend.RefreshControlAsync()) ControlChanged?.Invoke(); }
            catch (Exception e) { ErrorLog.Write(e); }
            await Task.Delay(TimeSpan.FromHours(4));
        }
    }

    private static async Task CheckForUpdatesAsync()
    {
        try { await Backend.GetUpdatesAsync(CheckMode.IfDue); }
        catch (Exception e) { ErrorLog.Write(e); }
    }
}
