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

    public static string? Frequency(long? hz) =>
        hz is long h
            ? (h / 1000000.0).ToString("0", CultureInfo.InvariantCulture) + " MHz"
            : null;

    public static string? Percent(double? value) =>
        value is double v
            ? v.ToString("0", CultureInfo.InvariantCulture) + " %"
            : null;

    public static string Bytes(long bytes) =>
        (bytes / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
}

public sealed class OverviewViewModel : ViewModelBase
{
    private static readonly IReadOnlyList<DisplayRow> Empty = Array.Empty<DisplayRow>();

    private readonly IToolBackend _backend;
    private Overview? _overview;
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

    public Overview? Overview { get => _overview; private set => Set(ref _overview, value); }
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

    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (IsBusy) return;
        await RunAsync(async () =>
        {
            Overview o = await _backend.GetOverviewAsync(ct);
            Apply(o);
            // No network here: what the last check found.
            var updates = await _backend.GetUpdatesAsync(Core.Update.CheckMode.Cached, ct);
            UpdateCount = updates.Items.Count(i => i.Status == Core.Update.UpdateStatus.Available && _backend.Control.ClosedUpdate(i.Id) is null);
            UpdateCountText = updates.CheckedAt is null ? Placeholder : UpdateCount.ToString(CultureInfo.InvariantCulture);
        });
        HasError = ErrorCode != null;
    }

    private void Apply(Overview o)
    {
        Overview = o;
        BoardName = o.Board.Name;
        Soc = o.Board.Soc;
        FirmwareVersion = o.Firmware.Version ?? Placeholder;
        FirmwareBuild = o.Firmware.Build ?? Placeholder;
        WindowsBuild = o.Windows.Build.ToString(CultureInfo.InvariantCulture);
        WindowsEdition = o.Windows.Edition ?? Placeholder;

        var drivers = new List<DisplayRow>();
        foreach (DriverInfo d in o.Drivers)
        {
            drivers.Add(new DisplayRow(d.Name, d.Version ?? Placeholder, d.Date ?? ""));
        }
        Drivers = drivers;
        Raise(nameof(HasDrivers));

        var temps = new List<DisplayRow>();
        foreach (TemperatureReading t in o.Temperatures)
        {
            temps.Add(new DisplayRow(ValueFormat.Zone(t, ZoneTexts), ValueFormat.Temperature(t.Millicelsius) ?? Placeholder, ""));
        }
        Temperatures = temps;
        Raise(nameof(HasTemperatures));

        var disks = new List<DisplayRow>();
        foreach (DiskInfo d in o.Disks)
        {
            string free = d.FreeBytes is long f ? ValueFormat.Bytes(f) : Placeholder;
            disks.Add(new DisplayRow(d.Name, free + " / " + ValueFormat.Bytes(d.SizeBytes), d.Bus ?? ""));
        }
        Disks = disks;
    }
}
