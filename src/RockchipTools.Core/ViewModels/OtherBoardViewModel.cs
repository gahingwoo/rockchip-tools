// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Devices;
using RockchipTools.Core.Update;

namespace RockchipTools.Core.ViewModels;

public enum OtherBoardView
{
    // Not such a board: there is no card at all.
    None,
    // Closed: what is there, and the page about it.
    LinkOnly,
    // The firmware has no GPU: with the table. It has one: only the drivers.
    OfferTable, OfferDrivers,
    // First one thing has to be switched: in the firmware, or with the button here.
    NeedsSecureBootOff, NeedsSigning, NeedsNoHibernation,
    Works, NotStarted, Foreign,
    // They wait for a restart. Signing: and then for "Set up" once more.
    WaitsSetUp, WaitsRemoved, WaitsSigning,
}

// The card on the overview for an RK3588 board that is none of ours. texts:
// OtherBoard.resw; errors: Updates.resw, which has the codes and steps.
public sealed class OtherBoardViewModel(IToolBackend backend, IUpdateTexts texts, IUpdateTexts errors, string language) : ViewModelBase
{
    private OtherBoardStatus? _status;
    private string _stepText = "", _result = "";
    private double _percent;
    private bool _isWorking, _isIndeterminate;

    private bool IsOpen => backend.Control.IsOpen(RemoteControl.AnyRk3588);

    public OtherBoardView View => _status switch
    {
        null => OtherBoardView.None,
        { Waits: true, Last: "removed" } => OtherBoardView.WaitsRemoved,
        { Waits: true, Last: "signing" } => OtherBoardView.WaitsSigning,
        { Waits: true } => OtherBoardView.WaitsSetUp,
        { Gpu: PartState.Works } => OtherBoardView.Works,
        { Gpu: PartState.Foreign } => OtherBoardView.Foreign,
        { Gpu: PartState.Failed } or { Last: "table" or "plain" } => OtherBoardView.NotStarted,
        _ when !IsOpen => OtherBoardView.LinkOnly,
        { SecureBoot: true } => OtherBoardView.NeedsSecureBootOff,
        { TestSigningOff: true } => OtherBoardView.NeedsSigning,
        { Gpu: PartState.Missing, Hibernation: true } => OtherBoardView.NeedsNoHibernation,
        { Gpu: PartState.Missing } => OtherBoardView.OfferTable,
        _ => OtherBoardView.OfferDrivers,
    };

    public bool IsShown => View != OtherBoardView.None;
    public string Name => string.Format(texts.Get("Head"), _status?.Name ?? "");
    public string GpuLine => Line("LineGpu", _status?.Gpu);
    public string VideoLine => Line("LineVideo", _status?.Video);
    private string Line(string key, PartState? s) => s is null ? "" : string.Format(texts.Get(key), texts.Get("Part_" + s));

    public string Title => View switch
    {
        OtherBoardView.LinkOnly or OtherBoardView.OfferTable => texts.Get("TitleTable"),
        OtherBoardView.OfferDrivers => texts.Get("TitleDrivers"),
        OtherBoardView.NeedsSecureBootOff or OtherBoardView.NeedsSigning or OtherBoardView.NeedsNoHibernation => texts.Get("TitleBefore"),
        _ => "",
    };
    public bool HasTitle => Title.Length > 0;

    public string Text => View switch
    {
        OtherBoardView.None => "",
        OtherBoardView.LinkOnly when backend.Control.Closed.GetValueOrDefault(RemoteControl.AnyRk3588) is ControlText t =>
            string.Format(texts.Get("Closed"), t.In(language)).Trim(),
        OtherBoardView.Works when _status!.FromTable => texts.Get("Text_WorksTable"),
        _ => texts.Get("Text_" + View),
    };

    // Read before it begins: when there is no picture it is too late.
    public string WayBack => View switch
    {
        OtherBoardView.OfferTable => texts.Get("BackTable"),
        OtherBoardView.OfferDrivers => texts.Get("BackDrivers"),
        OtherBoardView.WaitsSetUp => texts.Get(_status!.Last == "table" ? "BackTable" : "BackDrivers"),
        _ => "",
    };
    public bool HasWayBack => WayBack.Length > 0;
    // Its page, for the drivers without a table.
    public bool HasBackLink => HasWayBack && !(View == OtherBoardView.OfferTable || _status!.Last == "table");

    public bool NeedsTable => _status?.Gpu == PartState.Missing;
    public bool CanSetUp => IsOpen && View is OtherBoardView.OfferTable or OtherBoardView.OfferDrivers or OtherBoardView.NotStarted;
    public string SetUpText => texts.Get(View switch
    {
        OtherBoardView.OfferDrivers => "InstallDrivers",
        OtherBoardView.NotStarted => "SetUpAgain",
        _ => "SetUp",
    });
    // What the button switches; null when there is nothing to.
    private string? Prepares => View switch
    {
        OtherBoardView.NeedsSigning => "signing",
        OtherBoardView.NeedsNoHibernation => "hibernation",
        _ => null,
    };
    public bool CanPrepare => IsOpen && Prepares is not null;
    public string PrepareText => Prepares is string p ? texts.Get("Prepare_" + p) : "";
    public bool CanRemove => View is OtherBoardView.Works or OtherBoardView.NotStarted or OtherBoardView.WaitsSetUp &&
        (IsOpen || _status!.FromTable || _status.Last is "table" or "plain");
    public bool NeedsRestart => View is OtherBoardView.WaitsSetUp or OtherBoardView.WaitsRemoved or OtherBoardView.WaitsSigning;
    public bool HasFirmwareLink => View is OtherBoardView.LinkOnly or OtherBoardView.OfferTable || (NeedsTable && Title == texts.Get("TitleBefore"));
    public bool HasPageLink => View == OtherBoardView.LinkOnly;

    public string SetUpQuestion => texts.Get(NeedsTable ? "AskTable" : "AskDrivers");

    public bool IsWorking { get => _isWorking; private set { if (Set(ref _isWorking, value)) Raise(nameof(IsReady)); } }
    public bool IsReady => !IsWorking;
    public string StepText { get => _stepText; private set => Set(ref _stepText, value); }
    public double Percent { get => _percent; private set => Set(ref _percent, value); }
    public bool IsIndeterminate { get => _isIndeterminate; private set => Set(ref _isIndeterminate, value); }

    public string Result { get => _result; private set { if (Set(ref _result, value)) Raise(nameof(HasResult)); } }
    public bool HasResult => _result.Length > 0;

    public Task LoadAsync() => RunAsync(async () => Show(await backend.GetOtherBoardAsync()));

    public void ControlChanged() => Show(_status);

    public Task SetUpAsync() => CanSetUp ? WorkAsync(p => backend.SetUpOtherBoardAsync(NeedsTable, p)) : Task.CompletedTask;

    public Task PrepareAsync() => CanPrepare ? WorkAsync(async p =>
    {
        p.Report(new UpdateProgress(Products.Drivers, "rights", null, false));
        await backend.PrepareOtherBoardAsync(Prepares!);
        return new UpdateOutcome(Products.Drivers, null, false);
    }) : Task.CompletedTask;

    public Task RemoveAsync() => CanRemove ? WorkAsync(p => backend.RemoveOtherBoardAsync(p)) : Task.CompletedTask;

    private async Task WorkAsync(Func<IProgress<UpdateProgress>, Task<UpdateOutcome>> work)
    {
        if (IsWorking) return;
        Result = "";
        ShowStep("check", null);
        IsWorking = true;
        try
        {
            UpdateOutcome? outcome = null;
            await RunAsync(async () => outcome = await work(new Progress<UpdateProgress>(p =>
            {
                if (IsWorking) ShowStep(p.Step, p.Percent);
            })));
            // Test signing is on after a restart: the card says what comes then.
            if ((outcome?.Error ?? ErrorCode) is string code && code != "pkg_restart")
            {
                var text = errors.Get("Error_" + code);
                Result = (text.Length > 0 ? text : string.Format(errors.Get("ErrorOther"), code)) +
                    (outcome is { Undone: true } ? " " + errors.Get("ResultUndone") : "") + (outcome?.Reason is string why ? "\n" + why : "");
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
        var text = errors.Get("Step_" + step);
        StepText = string.Format(errors.Get("StepFormat"), errors.Get("Name_drivers"), text.Length > 0 ? text : step);
        IsIndeterminate = percent is null;
        Percent = percent ?? 0;
    }

    private void Show(OtherBoardStatus? s)
    {
        _status = s;
        foreach (var name in new[]
        {
            nameof(View), nameof(IsShown), nameof(Name), nameof(GpuLine), nameof(VideoLine), nameof(Title), nameof(HasTitle), nameof(Text),
            nameof(WayBack), nameof(HasWayBack), nameof(HasBackLink), nameof(CanSetUp), nameof(SetUpText), nameof(CanRemove), nameof(CanPrepare), nameof(PrepareText),
            nameof(NeedsRestart), nameof(HasFirmwareLink), nameof(HasPageLink),
        }) Raise(name);
    }
}
