// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;
using RockchipTools.Core.Devices;
using RockchipTools.Core.Update;

namespace RockchipTools.Core.ViewModels;

public sealed record DeviceRow(string Id, string Name, string Driver, string State, bool CanReinstall, bool CanSwitch, string SwitchText)
{
    public bool IsOff { get; init; }
    public string? Warn { get; init; }
    public bool ReinstallOpen { get; init; }
    public bool SwitchOpen { get; init; }
    public string ReinstallText { get; init; } = "";
    // One line for a screen reader.
    public string Spoken => $"{Name}, {Driver}, {State}";
}

// The Drivers page, and the bar on the overview that says the graphics driver
// is off. texts: Drivers.resw; errors: Updates.resw, which has the codes and steps.
public sealed class DriversViewModel(IToolBackend backend, IUpdateTexts texts, IUpdateTexts errors, string language) : ViewModelBase
{
    private DeviceOverview _overview = DeviceOverview.Empty;
    private IReadOnlyList<DeviceRow> _rows = [];
    private string _stepText = "", _result = "", _graphicsText = "", _path = "";
    private double _percent;
    private bool _isWorking, _isIndeterminate;

    public IReadOnlyList<DeviceRow> Rows { get => _rows; private set => Set(ref _rows, value); }

    // The page is not in the list on the left.
    public bool IsHidden => backend.Control.IsHidden(RemoteControl.DriverReinstall) && backend.Control.IsHidden(RemoteControl.DriverOff);

    public bool HasReinstall => !backend.Control.IsHidden(RemoteControl.DriverReinstall);
    public bool HasSwitch => !backend.Control.IsHidden(RemoteControl.DriverOff);
    public bool CanReinstall => backend.Control.IsOpen(RemoteControl.DriverReinstall) && !IsWorking;
    public bool CanReinstallAll => CanReinstall && AllIds.Count > 0;
    public bool CanSwitch => backend.Control.IsOpen(RemoteControl.DriverOff) && !IsWorking;
    public IReadOnlyList<string> AllIds => DriverService.AllOf(_overview);

    // Why something is there and closed.
    public string ClosedText => string.Join("\n", new[] { RemoteControl.DriverReinstall, RemoteControl.DriverOff }
        .Where(f => !backend.Control.IsHidden(f)).Select(f => backend.Control.Closed.GetValueOrDefault(f)).OfType<ControlText>()
        .Select(t => string.Format(texts.Get("Closed"), t.In(language)).Trim()).Distinct());
    public bool IsClosed => ClosedText.Length > 0;

    public bool RestartNeeded => _overview.Devices.Any(d => d.WaitsForRestart);

    // The graphics driver is off, or will be with the next restart.
    public bool IsGraphicsOff => !IsHidden && _overview.GraphicsOff is not null;
    // Windows can not turn on what the firmware hides.
    public bool HasGraphicsReinstall => HasReinstall && !IsOffInFirmware;
    public bool HasGraphicsSwitch => HasSwitch && !IsOffInFirmware;
    private bool IsOffInFirmware => _overview.GraphicsOff?.By == "firmware";
    public string GraphicsText { get => _graphicsText; private set => Set(ref _graphicsText, value); }

    public bool IsWorking
    {
        get => _isWorking;
        private set { if (Set(ref _isWorking, value)) ShowRows(); }
    }
    public string StepText { get => _stepText; private set => Set(ref _stepText, value); }
    public double Percent { get => _percent; private set => Set(ref _percent, value); }
    public bool IsIndeterminate { get => _isIndeterminate; private set => Set(ref _isIndeterminate, value); }

    // What went wrong last.
    public string Result
    {
        get => _result;
        private set { if (Set(ref _result, value)) Raise(nameof(HasResult)); }
    }
    public bool HasResult => _result.Length > 0;

    public string DiagnosticsPath
    {
        get => _path;
        private set { if (Set(ref _path, value)) Raise(nameof(HasDiagnostics)); }
    }
    public bool HasDiagnostics => _path.Length > 0;

    // Nothing is read while all of it is hidden.
    public Task LoadAsync() => IsHidden ? Task.CompletedTask : RunAsync(async () => Show(await backend.GetDevicesAsync()));

    public void ControlChanged()
    {
        Raise(nameof(IsHidden));
        ShowRows();
    }

    public DriverDevice? Graphics => _overview.Devices.FirstOrDefault(d => d.IsGraphics);

    public Task TurnAsync(string id, bool on) => CanSwitch ? WorkAsync("rights", () => backend.TurnDeviceAsync(id, on)) : Task.CompletedTask;

    public Task ReinstallAsync(IReadOnlyList<string> ids) => CanReinstall && ids.Count > 0
        ? WorkAsync("check", () => backend.ReinstallDevicesAsync(ids, new Progress<UpdateProgress>(p =>
        {
            if (IsWorking) ShowStep(p.Step, p.Percent);
        }))) : Task.CompletedTask;

    public Task SaveDiagnosticsAsync() => WorkAsync("diagnostics", async () =>
    {
        DiagnosticsPath = "";
        DiagnosticsPath = await backend.CollectDiagnosticsAsync(false);
    });

    private async Task WorkAsync(string step, Func<Task> work)
    {
        if (IsWorking) return;
        Result = "";
        ShowStep(step, null);
        IsWorking = true;
        try
        {
            await RunAsync(work);
            if (ErrorCode is string code)
            {
                var text = errors.Get("Error_" + code);
                Result = text.Length > 0 ? text : string.Format(errors.Get("ErrorOther"), code);
            }
        }
        finally
        {
            IsWorking = false;
        }
        await LoadAsync();
    }

    private void ShowStep(string step, int? percent)
    {
        var text = step == "diagnostics" ? texts.Get("Collecting") : errors.Get("Step_" + step);
        StepText = string.Format(errors.Get("StepFormat"), texts.Get("Title"), text.Length > 0 ? text : step);
        IsIndeterminate = percent is null;
        Percent = percent ?? 0;
    }

    private void Show(DeviceOverview o)
    {
        _overview = o;
        GraphicsText = o.GraphicsOff is GraphicsOff g ? Why(g) : "";
        ShowRows();
    }

    // Why, which driver, and when.
    private string Why(GraphicsOff g)
    {
        if (g.By == "firmware") return texts.Get("Why_firmware");
        var why = texts.Get(g.By == "guard" ? "Why_" + g.Reason : "Why_user");
        var facts = string.Join(", ", new[]
        {
            g.Version is null ? "" : string.Format(texts.Get("WhyVersion"), g.Version),
            g.When == default ? "" : g.When.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        }.Where(t => t.Length > 0));
        return $"{why} {texts.Get("WhyPicture")}{(facts.Length > 0 ? $" ({facts})" : "")}";
    }

    private void ShowRows()
    {
        var rows = _overview.Devices.Select(Row).ToList();
        if (!rows.SequenceEqual(_rows)) Rows = rows;
        foreach (var name in new[]
        {
            nameof(HasReinstall), nameof(HasSwitch), nameof(CanReinstall), nameof(CanReinstallAll), nameof(CanSwitch), nameof(ClosedText),
            nameof(IsClosed), nameof(RestartNeeded), nameof(IsGraphicsOff), nameof(HasGraphicsReinstall),
            nameof(HasGraphicsSwitch),
        }) Raise(name);
    }

    private DeviceRow Row(DriverDevice d) => new(d.Id, d.Name,
        d.Inf is null ? "-" : $"{Path.GetFileNameWithoutExtension(d.Inf)} {d.Version}".Trim(),
        d.State == DeviceState.Error ? string.Format(texts.Get("State_Error"), d.Node?.Problem ?? 0) : texts.Get("State_" + d.State),
        HasReinstall && d.Rule.Reinstall && !d.IsHiddenByFirmware, HasSwitch && (d.Rule.TurnOff || d.IsOff) && !d.IsHiddenByFirmware, texts.Get(d.IsOff ? "TurnOn" : "TurnOff"))
    {
        IsOff = d.IsOff, Warn = d.Rule.Warn, ReinstallOpen = CanReinstall, SwitchOpen = CanSwitch, ReinstallText = texts.Get("Reinstall"),
    };
}
