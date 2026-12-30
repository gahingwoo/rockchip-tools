// SPDX-License-Identifier: GPL-2.0-only
using System.ComponentModel;
using RockchipTools.Core.Update;

namespace RockchipTools.Core.ViewModels;

// Texts come from the page's resources, by key: Name_drivers, Note_firmware_pc.
public interface IUpdateTexts
{
    string Get(string key);
}

public sealed record UpdateRow(
    string Id, string Name, string Installed, string Available, string State, string Note,
    bool CanInstall, string InstallText, Uri? Link, string LinkText)
{
    // False: the button is there and does nothing. The note says why, or the
    // page is still busy.
    public bool IsOpen { get; init; } = true;
    public bool HasNote => Note.Length > 0;
    public bool HasLink => Link is not null;
    // One line for a screen reader.
    public string Spoken => $"{Name}, {Installed}, {Available}, {State}";
}

public sealed class UpdatesViewModel : ViewModelBase
{
    private readonly IToolBackend _backend;
    private readonly IUpdateTexts _texts;
    private readonly string _language;
    private IReadOnlyList<UpdateRow> _rows = [];
    private UpdateOverview _overview = UpdateOverview.Empty;
    private UpdateOptions _options = UpdateOptions.Default;
    private CancellationTokenSource? _cancel;
    private string _checkedText = "";
    private string _waitingText = "";
    private string _stepText = "";
    private double _percent;
    private bool _isIndeterminate, _isInstalling, _canCancel, _restartWindows, _restartApp;
    private string _resultText = "";

    public UpdatesViewModel(IToolBackend backend, IUpdateTexts texts, string language = "en")
    {
        _backend = backend;
        _language = language;
        _texts = texts;
        PropertyChanged += OnOwnPropertyChanged;
    }

    public IReadOnlyList<UpdateRow> Rows { get => _rows; private set => Set(ref _rows, value); }
    public UpdateOptions Options { get => _options; private set => Set(ref _options, value); }
    public string CheckedText { get => _checkedText; private set => Set(ref _checkedText, value); }

    // What the page waits for, beside its bar.
    public string WaitingText { get => _waitingText; private set => Set(ref _waitingText, value); }

    // While an update runs.
    public bool IsInstalling { get => _isInstalling; private set => Set(ref _isInstalling, value); }
    public string StepText { get => _stepText; private set => Set(ref _stepText, value); }
    public double Percent { get => _percent; private set => Set(ref _percent, value); }
    public bool IsIndeterminate { get => _isIndeterminate; private set => Set(ref _isIndeterminate, value); }
    public bool CanCancel { get => _canCancel; private set => Set(ref _canCancel, value); }

    // After it.
    public string ResultText
    {
        get => _resultText;
        private set { if (Set(ref _resultText, value)) Raise(nameof(HasResult)); }
    }
    public bool HasResult => _resultText.Length > 0;
    public bool RestartWindows { get => _restartWindows; private set => Set(ref _restartWindows, value); }
    public bool RestartApp { get => _restartApp; private set => Set(ref _restartApp, value); }

    public bool IsIdle => !IsBusy;

    // "Update all" takes neither firmware nor what is not installed yet.
    public IReadOnlyList<string> AllIds => _overview.Items
        .Where(i => i.Status == UpdateStatus.Available && i.Id != Products.Firmware && _backend.Control.ClosedUpdate(i.Id) is null)
        .Select(i => Products.PackageOf(i.Id)).Distinct().ToList();

    public bool CanInstallAll => IsIdle && AllIds.Count > 0;

    // IfDue asks the network at most once a day.
    public Task LoadAsync(CancellationToken ct = default) => RunAsync(async () =>
    {
        WaitingText = _texts.Get("WaitDrivers");
        if (_rows.Count == 0 && (await _backend.GetLastAsync(ct)).Updates is UpdateOverview last) Show(last);
        Options = await _backend.GetUpdateOptionsAsync(ct);
        Show(await _backend.GetUpdatesAsync(CheckMode.Cached, ct));
        WaitingText = _texts.Get("WaitCheck");
        Show(await _backend.GetUpdatesAsync(CheckMode.IfDue, ct));
    });

    // Beside whatever runs, and without a word when it fails.
    public async Task ControlChangedAsync()
    {
        try { Show(await _backend.GetUpdatesAsync(CheckMode.Cached)); }
        catch (Exception) { }
    }

    public Task CheckAsync(CancellationToken ct = default) => RunAsync(async () =>
    {
        ResultText = "";
        WaitingText = _texts.Get("WaitCheck");
        Show(await _backend.GetUpdatesAsync(CheckMode.Now, ct));
    });

    public Task SetOptionsAsync(UpdateOptions options, CancellationToken ct = default) => RunAsync(async () =>
    {
        WaitingText = _texts.Get("WaitDrivers");
        await _backend.SetUpdateOptionsAsync(options, ct);
        Options = await _backend.GetUpdateOptionsAsync(ct);
        Show(await _backend.GetUpdatesAsync(CheckMode.Cached, ct));
    });

    // Null when it could not be made; ErrorCode says why.
    public async Task<UpdatePreview?> PreviewAsync(IReadOnlyList<string> ids, CancellationToken ct = default)
    {
        UpdatePreview? preview = null;
        await RunAsync(async () =>
        {
            WaitingText = _texts.Get("WaitPreview");
            preview = await _backend.PreviewUpdatesAsync(ids, ct);
        });
        return preview;
    }

    public Task InstallAsync(UpdatePreview preview) => RunAsync(async () =>
    {
        if (IsInstalling) return;
        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        ResultText = "";
        CanCancel = true;
        IsIndeterminate = true;
        StepText = "";
        IsInstalling = true;
        try
        {
            var result = await _backend.InstallUpdatesAsync(
                preview.Items.ToDictionary(i => i.Id, i => i.To), new Progress<UpdateProgress>(ShowProgress), cancel.Token);
            RestartWindows |= result.RestartWindows;
            RestartApp |= result.RestartApp;
            var failed = result.Items.Where(i => i.Error is not null).ToList();
            var lines = failed.Select(FailureText).ToList();
            if (result.Items.Count > failed.Count) lines.Insert(0, _texts.Get("ResultDone"));
            ResultText = string.Join("\n", lines);
            ErrorCode = failed.FirstOrDefault(i => i.Error != "cancelled")?.Error;
        }
        finally
        {
            _cancel = null;
            CanCancel = false;
            IsInstalling = false;
        }
        Show(await _backend.GetUpdatesAsync(CheckMode.Cached));
    });

    public void Cancel()
    {
        CanCancel = false;
        _cancel?.Cancel();
    }

    public string NameOf(string id) => _texts.Get("Name_" + id);

    public string DriverName(DriverRow d) =>
        _texts.Get("Name_dir_" + d.Dir.ToLowerInvariant()) is { Length: > 0 } name ? name : d.Name;

    public string ErrorText(string code)
    {
        var text = _texts.Get("Error_" + code);
        return text.Length > 0 ? text : string.Format(_texts.Get("ErrorOther"), code);
    }

    private string FailureText(UpdateOutcome o)
    {
        var text = $"{NameOf(o.Id)}: {ErrorText(o.Error!)}";
        if (o.Undone) text += " " + _texts.Get("ResultUndone");
        return o.Reason is string why ? text + "\n" + why : text;
    }

    private void ShowProgress(UpdateProgress p)
    {
        if (!IsInstalling) return;
        var step = _texts.Get("Step_" + p.Step);
        StepText = string.Format(_texts.Get("StepFormat"), NameOf(p.Id), step.Length > 0 ? step : p.Step);
        IsIndeterminate = p.Percent is null;
        Percent = p.Percent ?? 0;
        CanCancel = p.CanCancel && _cancel is { IsCancellationRequested: false };
    }

    private void Show(UpdateOverview o)
    {
        _overview = o;
        ShowRows();
        CheckedText = o.CheckedAt is DateTimeOffset t
            ? string.Format(_texts.Get("CheckedAt"), t.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture))
            : _texts.Get("NeverChecked");
        if (o.Error is not null) ErrorCode = o.Error;
        Raise(nameof(AllIds));
        Raise(nameof(CanInstallAll));
    }

    private void ShowRows()
    {
        var rows = _overview.Items.Select(Row).ToList();
        if (!rows.SequenceEqual(_rows)) Rows = rows;
    }

    private UpdateRow Row(UpdateItem i)
    {
        // Graphics and NPU drivers have no button: they come with the drivers.
        var part = Products.PackageOf(i.Id) != i.Id;
        // Drivers of which none is there and none would come have none either.
        var installs = !part && (i.Status == UpdateStatus.Available ||
            (i.Status == UpdateStatus.NotInstalled && (i.Id != Products.Drivers || i.Changes > 0)));
        var note = i.Note is not null ? _texts.Get("Note_" + i.Note)
            : part && i.Status == UpdateStatus.Available ? _texts.Get("Note_part")
            : i.Id == Products.App ? _texts.Get("Note_app") : "";
        // The driver package would bring it.
        if (part && i.Status == UpdateStatus.NotInstalled && i.Changes > 0) note = $"{_texts.Get("Note_part_new")}\n{note}".Trim();
        var state = i.Id == Products.Drivers && i.Status == UpdateStatus.Available && i.Changes > 0
            ? string.Format(_texts.Get("DriverChanges"), i.Changes)
            : _texts.Get("State_" + i.Status);
        if (i.Withdrawn is Withdrawn w)
        {
            note = $"{string.Format(_texts.Get("Withdrawn"), w.Version, w.Reason.In(_language)).Trim()}\n{note}".Trim();
            if (i.Status is not (UpdateStatus.Available or UpdateStatus.Manual or UpdateStatus.RestartPending)) state = _texts.Get("State_Withdrawn");
        }
        var closed = installs ? _backend.Control.ClosedUpdate(i.Id) : null;
        if (closed is not null) note = $"{string.Format(_texts.Get("Closed"), closed.In(_language)).Trim()}\n{note}".Trim();
        return new UpdateRow(i.Id, NameOf(i.Id), i.Installed ?? "-", i.Available ?? "-", state, note, installs,
            _texts.Get(i.Status != UpdateStatus.NotInstalled ? "Update" : i.Id == Products.Drivers ? "SetUp" : "Install"),
            Uri.TryCreate(i.Link, UriKind.Absolute, out var u) ? u : null,
            _texts.Get(i.HasNewer ? "LinkNew" : "LinkNotes")) { IsOpen = closed is null && IsIdle };
    }

    private void OnOwnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(IsBusy)) return;
        Raise(nameof(IsIdle));
        Raise(nameof(CanInstallAll));
        // Their buttons do nothing while the page is busy, and look like it.
        ShowRows();
    }
}
