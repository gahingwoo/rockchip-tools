// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Devices;
using RockchipTools.Core.Npu;
using RockchipTools.Core.Update;

namespace RockchipTools.Core;

// Everything the window can ask for. Read-only calls run as the user.
// Calls that change the system go through the elevated helper and take
// only identifiers from a fixed list, never script text or paths.
public interface IToolBackend
{
    // The parts of the overview, each by itself: some take seconds on a board,
    // and the others do not wait for them.
    Task<SystemSummary> GetSystemAsync(CancellationToken ct = default);
    Task<IReadOnlyList<DiskInfo>> GetDisksAsync(CancellationToken ct = default);
    Task<IReadOnlyList<TemperatureReading>> GetTemperaturesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<DriverInfo>> GetDriversAsync(CancellationToken ct = default);

    // What the pages showed the last time, for until the answers are there.
    Task<KnownView> GetLastAsync(CancellationToken ct = default);

    // The monitor in the tray and on the desktop. Null: it is not installed.
    Task<MonitorOptions?> GetMonitorOptionsAsync(CancellationToken ct = default);
    Task SetMonitorOptionsAsync(MonitorOptions options, CancellationToken ct = default);
    // Null: as the monitor has it by itself.
    Task SetMonitorOpacityAsync(int? percent, CancellationToken ct = default);
    Task ResetMonitorPlaceAsync(CancellationToken ct = default);
    // Starts it; one that runs opens its view.
    Task ShowMonitorAsync(CancellationToken ct = default);

    // One zip with the logs and a report. Returns where it is. Full: with the
    // whole System log and crash dumps, and nothing masked.
    Task<string> CollectDiagnosticsAsync(bool full, CancellationToken ct = default);

    // One-click fixes. Language is "en" or "zh-CN", for the script's text.
    Task<FixOffer> GetFixesAsync(CancellationToken ct = default);
    // Only looks. Null: no Rockchip board, or no answer.
    Task<WifiReport?> CheckWifiAsync(string language, CancellationToken ct = default);
    Task<WifiReport?> FixWifiAsync(string language, CancellationToken ct = default);
    // "selftest": the script Maskrom Studio put on this Windows.
    // It asks for rights and shows its result itself.
    Task RunFixScriptAsync(string id, CancellationToken ct = default);

    // The OpenSSH server of this Windows. Null: no answer.
    Task<SshState?> GetSshAsync(CancellationToken ct = default);
    // Asks for administrator rights. key: for AddKey and RemoveKey.
    Task<SshState?> ChangeSshAsync(SshChange change, string? key = null, CancellationToken ct = default);

    // cloud/control.json, as last read. Refresh: true when it changed.
    RemoteControl Control { get; }
    Task<bool> RefreshControlAsync(CancellationToken ct = default);
    void CloseNotice();

    // Updates. Progress may be reported from any thread.
    Task<UpdateOptions> GetUpdateOptionsAsync(CancellationToken ct = default);
    Task SetUpdateOptionsAsync(UpdateOptions options, CancellationToken ct = default);
    Task<UpdateOverview> GetUpdatesAsync(CheckMode mode, CancellationToken ct = default);
    Task<UpdatePreview> PreviewUpdatesAsync(IReadOnlyList<string> ids, CancellationToken ct = default);
    // versions: id and version, as the preview showed them.
    Task<UpdateResult> InstallUpdatesAsync(
        IReadOnlyDictionary<string, string> versions, IProgress<UpdateProgress>? progress, CancellationToken ct = default);

    // An RK3588 board that is none of ours; null on every other computer.
    // Setting it up asks the driver package, which refuses what does not fit.
    Task<OtherBoardStatus?> GetOtherBoardAsync(CancellationToken ct = default);
    // "signing" or "hibernation": what has to be switched before.
    Task PrepareOtherBoardAsync(string change, CancellationToken ct = default);
    Task<UpdateOutcome> SetUpOtherBoardAsync(bool table, IProgress<UpdateProgress>? progress, CancellationToken ct = default);
    Task<UpdateOutcome> RemoveOtherBoardAsync(IProgress<UpdateProgress>? progress, CancellationToken ct = default);

    // The settings of the graphics driver that fit this computer; the page shows
    // those the control file opens. Null as a value is the default. They count from the next restart.
    Task<HardwareState> GetHardwareAsync(CancellationToken ct = default);
    Task SetHardwareAsync(IReadOnlyDictionary<string, long?> values, CancellationToken ct = default);
    // Display settings nobody has confirmed since the restart: the number to answer to, or null.
    Task<uint?> GetDisplayTrialAsync(CancellationToken ct = default);
    // A constant of TrialAnswer.
    Task AnswerDisplayTrialAsync(uint trial, uint answer, CancellationToken ct = default);

    // The NPU and the language models on this disk. HasNpu: of the board, with or without a driver.
    bool HasNpu { get; }
    Task<NpuOverview> GetNpuAsync(CancellationToken ct = default);
    // Why no NPU runs: looks at every device, which takes seconds. Null: Windows has none.
    Task<NpuInfo?> FindNpuAsync(CancellationToken ct = default);
    // A short answer from that model. Minutes, the first time. Cancelled: null.
    Task<NpuSpeed?> TestNpuAsync(string model, CancellationToken ct = default);
    Task RemoveModelAsync(string model, CancellationToken ct = default);
    // charsiu for the other programs of this computer (CharsiuServer). Cancelled: off.
    Task<NpuServer> GetServerAsync(CancellationToken ct = default);
    Task<NpuServer> StartServerAsync(string model, CancellationToken ct = default);
    Task<NpuServer> StopServerAsync(CancellationToken ct = default);
    // Charsiu Desktop, and charsiu in a console.
    void OpenDesktop();
    void OpenConsole();

    // The devices with our drivers. What is changed starts with the next restart.
    // An UpdateException says why something was not done.
    Task<DeviceOverview> GetDevicesAsync(CancellationToken ct = default);
    Task TurnDeviceAsync(string id, bool on, CancellationToken ct = default);
    Task ReinstallDevicesAsync(IReadOnlyList<string> ids, IProgress<UpdateProgress>? progress, CancellationToken ct = default);
}
