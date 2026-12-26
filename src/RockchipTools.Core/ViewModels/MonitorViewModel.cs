// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.ViewModels;

public sealed class MonitorViewModel : ViewModelBase
{
    // Samples kept for a chart: one minute at one sample per second.
    public const int HistoryLimit = 60;

    private static readonly IReadOnlyList<DisplayRow> Empty = Array.Empty<DisplayRow>();

    private readonly IToolBackend _backend;
    private readonly List<MonitorSample> _history = new();
    private bool _sampling;
    private bool _hasError;
    private MonitorSample? _latest;
    private IReadOnlyList<DisplayRow> _temperatures = Empty;
    private IReadOnlyList<DisplayRow> _clusters = Empty;
    private bool _hasTemperatures;
    private bool _hasGpu;
    private bool _hasNpu;
    private double _cpuLoad;
    private double _gpuLoad;
    private double _npuLoad;
    private string _cpuLoadText = "";
    private string _gpuLoadText = "";
    private string _npuLoadText = "";
    private string _gpuClock = "";

    public MonitorViewModel(IToolBackend backend)
    {
        _backend = backend;
    }

    // Text shown for unknown values. The page sets it from its resources.
    public string Placeholder { get; set; } = "";

    // The names of the temperature sensors, "Zone_gpu". Without it: their ids.
    public IUpdateTexts? ZoneTexts { get; set; }

    public IReadOnlyList<MonitorSample> History => _history;

    public bool HasError { get => _hasError; private set => Set(ref _hasError, value); }
    public MonitorSample? Latest { get => _latest; private set => Set(ref _latest, value); }
    public IReadOnlyList<DisplayRow> Temperatures { get => _temperatures; private set => Set(ref _temperatures, value); }
    public IReadOnlyList<DisplayRow> Clusters { get => _clusters; private set => Set(ref _clusters, value); }

    public bool HasTemperatures { get => _hasTemperatures; private set => Set(ref _hasTemperatures, value); }
    public bool HasGpu { get => _hasGpu; private set => Set(ref _hasGpu, value); }
    public bool HasNpu { get => _hasNpu; private set => Set(ref _hasNpu, value); }

    // Load values are 0 to 100, and 0 when unknown (the text says so).
    public double CpuLoad { get => _cpuLoad; private set => Set(ref _cpuLoad, value); }
    public double GpuLoad { get => _gpuLoad; private set => Set(ref _gpuLoad, value); }
    public double NpuLoad { get => _npuLoad; private set => Set(ref _npuLoad, value); }
    public string CpuLoadText { get => _cpuLoadText; private set => Set(ref _cpuLoadText, value); }
    public string GpuLoadText { get => _gpuLoadText; private set => Set(ref _gpuLoadText, value); }
    public string NpuLoadText { get => _npuLoadText; private set => Set(ref _npuLoadText, value); }
    public string GpuClock { get => _gpuClock; private set => Set(ref _gpuClock, value); }

    // Takes one sample. A call made while another is running does nothing.
    public async Task SampleAsync(CancellationToken ct = default)
    {
        if (_sampling) return;
        _sampling = true;
        try
        {
            await RunAsync(async () =>
            {
                MonitorSample s = await _backend.GetMonitorSampleAsync(ct);
                Apply(s);
            });
            HasError = ErrorCode != null;
        }
        finally
        {
            _sampling = false;
        }
    }

    private static double Clamp(double? value)
    {
        if (value is not double v || double.IsNaN(v)) return 0;
        return Math.Min(100, Math.Max(0, v));
    }

    private void Apply(MonitorSample s)
    {
        _history.Add(s);
        while (_history.Count > HistoryLimit) _history.RemoveAt(0);
        Raise(nameof(History));
        Latest = s;

        var temps = new List<DisplayRow>();
        foreach (TemperatureReading t in s.Temperatures)
        {
            temps.Add(new DisplayRow(ValueFormat.Zone(t, ZoneTexts), ValueFormat.Temperature(t.Millicelsius) ?? Placeholder, ""));
        }
        Temperatures = temps;

        var clusters = new List<DisplayRow>();
        foreach (ClusterSample c in s.Cpu.Clusters)
        {
            clusters.Add(new DisplayRow(c.Name, ValueFormat.Frequency(c.FreqHz) ?? Placeholder, ""));
        }
        Clusters = clusters;

        CpuLoad = Clamp(s.Cpu.LoadPercent);
        CpuLoadText = ValueFormat.Percent(s.Cpu.LoadPercent) ?? Placeholder;
        GpuLoad = Clamp(s.Gpu.LoadPercent);
        GpuLoadText = ValueFormat.Percent(s.Gpu.LoadPercent) ?? Placeholder;
        GpuClock = ValueFormat.Frequency(s.Gpu.FreqHz) ?? Placeholder;
        NpuLoad = Clamp(s.Npu.LoadPercent);
        NpuLoadText = ValueFormat.Percent(s.Npu.LoadPercent) ?? Placeholder;
        HasTemperatures = temps.Count > 0;
        // What the board has not, or gives no numbers for, is not shown.
        HasGpu = s.Gpu.LoadPercent is not null || s.Gpu.FreqHz is not null;
        HasNpu = s.Npu.LoadPercent is not null;
    }

    // ---- the monitor in the tray and on the desktop ----

    private MonitorOptions? _options;

    // Null: not installed, and the page has no settings for it.
    public MonitorOptions? Options
    {
        get => _options;
        private set { if (Set(ref _options, value)) Raise(nameof(HasOptions)); }
    }

    public bool HasOptions => _options is not null;

    public Task LoadOptionsAsync() => RunAsync(async () => Options = await _backend.GetMonitorOptionsAsync());

    // What the menu of the monitor itself changed. True: something is new.
    public async Task<bool> RefreshOptionsAsync()
    {
        MonitorOptions? now;
        try { now = await _backend.GetMonitorOptionsAsync(); }
        catch (Exception) { return false; }     // the next second again
        if (now == Options) return false;
        Options = now;
        return true;
    }

    public Task SetOptionsAsync(MonitorOptions options) => RunAsync(async () =>
    {
        await _backend.SetMonitorOptionsAsync(options);
        Options = await _backend.GetMonitorOptionsAsync();
    });

    public Task ResetPlaceAsync() => RunAsync(() => _backend.ResetMonitorPlaceAsync());

    public Task ShowMonitorAsync() => RunAsync(() => _backend.ShowMonitorAsync());
}
