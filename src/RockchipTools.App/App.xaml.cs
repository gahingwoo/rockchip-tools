// SPDX-License-Identifier: GPL-2.0-only
using Microsoft.UI.Xaml;
using RockchipTools.Core;
using RockchipTools.Core.Devices;
using RockchipTools.Core.Update;

namespace RockchipTools.App;

public partial class App : Application
{
    // --demo: made-up data, for the pictures the tests take. A released
    // version does not know it: what it shows is always real.
    public static bool IsDemo { get; } =
        AppVersion.Number.Contains('-') && Environment.GetCommandLineArgs().Contains("--demo");

    public static IToolBackend Backend { get; } = IsDemo ? Demo()
        : new WindowsBackend(AppContext.BaseDirectory, AppVersion.Number, ErrorLog.Folder);

    private static FakeBackend Demo()
    {
        var b = new FakeBackend { StepDelay = TimeSpan.FromMilliseconds(300), Control = RemoteControl.Parse(DemoControl(), AppVersion.Number)! };
        // --trial: the question after a restart.
        if (Environment.GetCommandLineArgs().Contains("--trial")) b.Trial = 1;
        if (DemoBoard() is not OtherBoardStatus other) return b;
        // Such a board, with nothing else to say above the card.
        b.OtherBoard = other;
        b.Overview = b.Overview with { Board = new BoardInfo("other", "ROCK 5B", "RK3588"), Firmware = new FirmwareInfo("v1.1", "2026-11-02"), Windows = new WindowsInfo(26200, "Professional") };
        b.Control = b.Control with { Notice = null };
        b.WifiCheck = null;
        b.Devices = DeviceOverview.Empty;
        return b;
    }

    // --other table, drivers, works, failed, closed, secureboot, signing or hibernation: the card for the boards of others.
    private static OtherBoardStatus? DemoBoard() => Option("--other") switch
    {
        "secureboot" or "signing" or "hibernation" => new("Radxa ROCK 5B", PartState.Missing, PartState.Missing, false, null, false)
        {
            SecureBoot = Option("--other") == "secureboot", TestSigningOff = Option("--other") == "signing", Hibernation = Option("--other") == "hibernation",
        },
        "table" or "closed" => new("Radxa ROCK 5B", PartState.Missing, PartState.Missing, false, null, false),
        "drivers" => new("Radxa ROCK 5B", PartState.NoDriver, PartState.NoDriver, false, null, false),
        "works" => new("Radxa ROCK 5B", PartState.Works, PartState.Works, true, "table", false),
        "failed" => new("Radxa ROCK 5B", PartState.Failed, PartState.Works, true, "table", false),
        _ => null,
    };

    private static byte[] DemoControl() => System.Text.Encoding.UTF8.GetBytes(DemoFile.Replace("\"open\":[", "\"open\":[" +
        string.Concat(RemoteControl.Settings.Append(Option("--other") is "closed" ? null : RemoteControl.AnyRk3588).OfType<string>().Select(f => $"{{\"function\":\"{f}\"}},"))));

    private const string DemoFile = """
        {"schema":1,
         "closed":[{"function":"update-charsiu","reason":{"en":"Its setup program stops half way.","zh-Hans":"安装程序会中途停止。"}},
                   {"function":"wifi-fix","reason":{"en":"Update the drivers first.","zh-Hans":"请先更新驱动。"}}],
         "open":[{"function":"driver-reinstall"},{"function":"driver-off"},{"function":"graphics-guard"},{"function":"npu-page"}],
         "notice":{"id":"demo","text":{"en":"Made-up notice: drivers 0.8.3 repair Wi-Fi on the TaishanPi 3M.","zh-Hans":"示例通知：驱动 0.8.3 修复了泰山派 3M 的 Wi-Fi。"},
                   "url":"https://github.com/gahingwoo/woa-rockchip/releases"}}
        """;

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

    // The window first, empty but for its names on the left; then the page; then
    // what nobody waits for. A board has little to give, and all of it goes to
    // the one thing the user looks at.
    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            Startup.Mark("launched");
            var window = new MainWindow();
            _window = window;
            Startup.Mark("window_made");
            // Requests that still run kept the program there for some ten
            // seconds after its window. The helper is a process of its own.
            _window.Closed += (_, _) => new Thread(() =>
            {
                Thread.Sleep(1000);
                Environment.Exit(0);
            }) { IsBackground = true }.Start();
            Startup.MarkFrame("window");
            var shown = Startup.NextFrameAsync();
            window.Activate();
            Startup.Mark("activated");
            await shown;
            window.OpenFirstPage(() => Task.Run(MarkStarted));
        }
        catch (Exception e)
        {
            ErrorLog.Write(e);
            throw;
        }
        await Startup.Quiet;
        // At most once a day, and only when the user left it on.
        _ = CheckForUpdatesAsync();
        _ = WatchControlAsync();
    }

    // The starter waits for this mark after an update: a window with a page.
    private static void MarkStarted()
    {
        if (AppLayout.Of(AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles))
                ?.ReadState() is AppState state && state.Current == AppVersion.Number)
            new StartMarks(ErrorLog.Folder).Set(StartPlan.Started, state);
    }

    // On the thread of the window.
    public static event Action? ControlChanged;
    // The look for updates that begins by itself has ended.
    public static event Action? UpdatesChecked;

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
        try { await Backend.GetUpdatesAsync(CheckMode.IfDue); UpdatesChecked?.Invoke(); }
        catch (Exception e) { ErrorLog.Write(e); }
    }
}
