// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Update;

namespace RockchipTools.Core.ViewModels;

// The one-click fixes, shared by Overview (Wi-Fi, when it is broken) and Help.
public sealed class FixesViewModel(IToolBackend backend, IUpdateTexts texts, string language) : ViewModelBase
{
    private FixOffer _offer = new(false, false);
    private string _problem = "";
    private string _result = "";
    private bool _isFixing, _restart, _checked;

    public FixOffer Offer
    {
        get => _offer;
        private set { if (Set(ref _offer, value)) Raise(nameof(HasAny)); }
    }

    public bool HasAny => _offer.Wifi || _offer.SelfTest;

    // What is wrong with Wi-Fi, in one sentence; empty when nothing is.
    public string WifiProblem
    {
        get => _problem;
        private set { if (Set(ref _problem, value)) Raise(nameof(HasWifiProblem)); }
    }

    public bool HasWifiProblem => _problem.Length > 0;

    public bool IsFixing
    {
        get => _isFixing;
        private set { if (Set(ref _isFixing, value)) Raise(nameof(IsReady)); }
    }

    public bool IsReady => !_isFixing && !IsClosed;

    // The control file closed the Wi-Fi fix.
    public bool IsClosed => Closed is not null;
    public string ClosedText => Closed is ControlText t ? string.Format(texts.Get("Closed"), t.In(language)).Trim() : "";
    private ControlText? Closed => backend.Control.Closed.GetValueOrDefault(RemoteControl.WifiFix);

    public void ControlChanged()
    {
        Raise(nameof(ClosedText));
        Raise(nameof(IsClosed));
        Raise(nameof(IsReady));
    }

    public string Result
    {
        get => _result;
        private set { if (Set(ref _result, value)) Raise(nameof(HasResult)); }
    }

    public bool HasResult => _result.Length > 0;

    public bool RestartNeeded { get => _restart; private set => Set(ref _restart, value); }

    // The buttons alone, which is quick.
    public Task LoadOfferAsync(CancellationToken ct = default) =>
        RunAsync(async () => Offer = await backend.GetFixesAsync(ct));

    // Looks at Wi-Fi once in the life of the program: it takes seconds.
    public Task LoadAsync(CancellationToken ct = default) => RunAsync(async () =>
    {
        if (_checked) return;
        _checked = true;
        Offer = await backend.GetFixesAsync(ct);
        if (Offer.Wifi) Show(await backend.CheckWifiAsync(language, ct));
    });

    public async Task FixWifiAsync()
    {
        if (!IsReady) return;
        Result = "";
        IsFixing = true;
        try
        {
            await RunAsync(async () =>
            {
                var report = await backend.FixWifiAsync(language)
                    ?? throw new BackendException(new BackendError("fix_no_answer", "no answer"));
                Result = report.Message;
                RestartNeeded = report.RestartNeeded;
                if (report.Worked || report.RestartNeeded) WifiProblem = "";
                else if (report.IsBroken) Show(report);
            });
            if (ErrorCode is string code)
            {
                var text = texts.Get("Error_" + code);
                Result = text.Length > 0 ? text : string.Format(texts.Get("ErrorOther"), code);
            }
        }
        finally
        {
            IsFixing = false;
        }
    }

    public Task RunScriptAsync(string id) => RunAsync(() => backend.RunFixScriptAsync(id));

    private void Show(WifiReport? report) =>
        WifiProblem = report is { IsBroken: true } ? texts.Get("Wifi_" + report.Problem) : "";
}
