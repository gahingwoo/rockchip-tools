// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;

namespace RockchipTools.Core.ViewModels;

// One line of a list: a name, its value and an optional second value.
public sealed record DisplayRow(string Name, string Value, string Detail);

// Culture-invariant formatting shared by the overview and monitor pages.
public static class ValueFormat
{
    // "GPU" for the sensor on the GPU, else the zone's own name.
    public static string Zone(TemperatureReading t, IUpdateTexts? texts) =>
        t.Place is string p && texts?.Get("Zone_" + p) is { Length: > 0 } name ? name : t.Name;

    public static string? Temperature(int? millicelsius) =>
        millicelsius is int m
            ? (m / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " \u00B0C"
            : null;

    public static string Bytes(long bytes) =>
        (bytes / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
}

public sealed class OverviewViewModel : ViewModelBase
{
    private static readonly IReadOnlyList<DisplayRow> Empty = Array.Empty<DisplayRow>();

    private readonly IToolBackend _backend;
    private readonly List<string> _waiting = [];
    private string _waitingText = "";
    private bool _lastShown;
    private bool _hasError;
    private string _boardName = "";
    private string _soc = "";
    private string _firmwareVersion = "";
    private string _firmwareBuild = "";
    private string _windowsBuild = "";
    private string _windowsEdition = "";
    private int _updateCount;
    private string _updateCountText = "";
    private IReadOnlyList<DisplayRow> _drivers = Empty;
    private IReadOnlyList<DisplayRow> _temperatures = Empty;
    private IReadOnlyList<DisplayRow> _disks = Empty;

    public OverviewViewModel(IToolBackend backend)
    {
        _backend = backend;
    }

    // Text shown for unknown values. The page sets it from its resources.
    public string Placeholder { get; set; } = "";
    public IUpdateTexts? ZoneTexts { get; set; }
    // "Wait_drivers" and the like.
    public IUpdateTexts? Texts { get; set; }

    // A notice of the control file, until the user closes it.
    public string Language { get; set; } = "en";
    public bool HasNotice => _backend.Control.Notice is not null;
    public string NoticeText => _backend.Control.Notice?.Text.In(Language) ?? "";
    public Uri? NoticeLink => _backend.Control.Notice?.Link;
    public bool HasNoticeLink => NoticeLink is not null;

    public void ControlChanged()
    {
        Raise(nameof(NoticeText));
        Raise(nameof(NoticeLink));
        Raise(nameof(HasNoticeLink));
        Raise(nameof(HasNotice));
    }

    public void CloseNotice()
    {
        _backend.CloseNotice();
        ControlChanged();
    }

    // What is still being read, for the line under the bar.
    public string WaitingText { get => _waitingText; private set => Set(ref _waitingText, value); }
    public bool HasError { get => _hasError; private set => Set(ref _hasError, value); }
    public string BoardName { get => _boardName; private set => Set(ref _boardName, value); }
    public string Soc { get => _soc; private set => Set(ref _soc, value); }
    public string FirmwareVersion { get => _firmwareVersion; private set => Set(ref _firmwareVersion, value); }
    public string FirmwareBuild { get => _firmwareBuild; private set => Set(ref _firmwareBuild, value); }
    public string WindowsBuild { get => _windowsBuild; private set => Set(ref _windowsBuild, value); }
    public string WindowsEdition { get => _windowsEdition; private set => Set(ref _windowsEdition, value); }
    public int UpdateCount { get => _updateCount; private set => Set(ref _updateCount, value); }
    public string UpdateCountText { get => _updateCountText; private set => Set(ref _updateCountText, value); }
    public IReadOnlyList<DisplayRow> Drivers { get => _drivers; private set => Set(ref _drivers, value); }
    public IReadOnlyList<DisplayRow> Temperatures { get => _temperatures; private set => Set(ref _temperatures, value); }
    public bool HasDrivers => _drivers.Count > 0;
    public bool HasTemperatures => _temperatures.Count > 0;
    public IReadOnlyList<DisplayRow> Disks { get => _disks; private set => Set(ref _disks, value); }

    // What costs next to nothing, and what was there the last time.
    public async Task ShowLastAsync(CancellationToken ct = default)
    {
        if (_lastShown) return;
        _lastShown = true;
        await RunAsync(async () =>
        {
            Show(await _backend.GetSystemAsync(ct));
            var last = await _backend.GetLastAsync(ct);
            if (last.Drivers is not null) Show(last.Drivers);
            if (last.Updates is not null) Show(last.Updates);
        });
        HasError = ErrorCode != null;
    }

    // Each part shows as soon as it is there.
    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (IsBusy) return;
        await RunAsync(() => Task.WhenAll(
            PartAsync("system", async () => Show(await _backend.GetSystemAsync(ct))),
            PartAsync("disks", async () => Show(await _backend.GetDisksAsync(ct))),
            PartAsync("temperatures", async () => Show(await _backend.GetTemperaturesAsync(ct))),
            PartAsync("drivers", async () => Show(await _backend.GetDriversAsync(ct))),
            // No network here: what the last check found.
            PartAsync("updates", () => LoadUpdatesAsync(ct))));
        HasError = ErrorCode != null;
    }

    // Again after a check that ran beside the page.
    public async Task UpdatesCheckedAsync()
    {
        try { await LoadUpdatesAsync(default); }
        catch (Exception) { }
    }

    private async Task LoadUpdatesAsync(CancellationToken ct) =>
        Show(await _backend.GetUpdatesAsync(Core.Update.CheckMode.Cached, ct));

    private async Task PartAsync(string name, Func<Task> read)
    {
        _waiting.Add(name);
        SayWaiting();
        try { await read(); }
        finally
        {
            _waiting.Remove(name);
            SayWaiting();
        }
    }

    private void SayWaiting() => WaitingText = _waiting.Count == 0 || Texts is null ? "" : string.Format(
        Texts.Get("Waiting"), string.Join(Texts.Get("Wait_and"), _waiting.Select(w => Texts.Get("Wait_" + w))));

    private void Show(SystemSummary s)
    {
        BoardName = s.Board.Name;
        Soc = s.Board.Soc;
        FirmwareVersion = s.Firmware.Version ?? Placeholder;
        FirmwareBuild = s.Firmware.Build ?? Placeholder;
        WindowsBuild = s.Windows.Build.ToString(CultureInfo.InvariantCulture);
        WindowsEdition = s.Windows.Edition ?? Placeholder;
    }

    private void Show(Core.Update.UpdateOverview updates)
    {
        UpdateCount = updates.Items.Count(i => i.Status == Core.Update.UpdateStatus.Available && _backend.Control.ClosedUpdate(i.Id) is null);
        UpdateCountText = updates.CheckedAt is null ? Placeholder : UpdateCount.ToString(CultureInfo.InvariantCulture);
    }

    // The same rows again would only be drawn again.
    private static IReadOnlyList<DisplayRow> Rows(IReadOnlyList<DisplayRow> old, IEnumerable<DisplayRow> now)
    {
        var list = now.ToList();
        return old.SequenceEqual(list) ? old : list;
    }

    private void Show(IReadOnlyList<DriverInfo> drivers)
    {
        Drivers = Rows(_drivers, drivers.Select(d => new DisplayRow(d.Name, d.Version ?? Placeholder, d.Date ?? "")));
        Raise(nameof(HasDrivers));
    }

    private void Show(IReadOnlyList<TemperatureReading> temperatures)
    {
        Temperatures = Rows(_temperatures, temperatures.Select(t =>
            new DisplayRow(ValueFormat.Zone(t, ZoneTexts), ValueFormat.Temperature(t.Millicelsius) ?? Placeholder, "")));
        Raise(nameof(HasTemperatures));
    }

    private void Show(IReadOnlyList<DiskInfo> disks) => Disks = Rows(_disks, disks.Select(d =>
        new DisplayRow(d.Name, (d.FreeBytes is long f ? ValueFormat.Bytes(f) : Placeholder) + " / " + ValueFormat.Bytes(d.SizeBytes), d.Bus ?? "")));
}
