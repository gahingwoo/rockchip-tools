// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;
using RockchipTools.Core.Devices;
using RockchipTools.Core.Npu;
using RockchipTools.Core.Update;

namespace RockchipTools.Core.ViewModels;

public sealed record NpuModelRow(string Name, string Details, string Path, string TestText, string RemoveText)
{
    // For a reader of the screen: which model the button is for.
    public string SpokenTest => $"{TestText} {Name}";
    public string SpokenRemove => $"{RemoveText} {Name}";
}

// The NPU: does it run, what is on the disk for it, and how fast it is.
public sealed class NpuViewModel(IToolBackend backend, IUpdateTexts texts, IUpdateTexts states, IUpdateTexts updates) : ViewModelBase
{
    private NpuOverview? _overview;
    private NpuInfo? _device;
    private bool _searched, _isTesting, _isSlow;
    private string _testing = "", _result = "";
    private CancellationTokenSource? _stop;

    // The page is there on a board with an NPU, while the control file opens it.
    public static bool MayShow(IToolBackend backend) => backend.HasNpu && backend.Control.IsOpen(RemoteControl.NpuPage);

    public string State => _device is { } d
        ? d.State == DeviceState.Error ? string.Format(states.Get("State_Error"), d.Problem) : states.Get("State_" + d.State)
        : texts.Get(_searched ? "NotThere" : "Looking");

    public bool Works => _device is { State: DeviceState.Works };

    // What to do about one that does not work.
    public string Why => _device is null ? (_searched ? texts.Get("Why_NotThere") : "") : _device.State switch
    {
        DeviceState.Works => "",
        DeviceState.NoDriver => texts.Get("Why_NoDriver"),
        DeviceState.FirmwareOff => texts.Get("Why_FirmwareOff"),
        DeviceState.Off => texts.Get("Why_Off"),
        DeviceState.Error => texts.Get("Why_Error"),
        _ => texts.Get("Why_Restart"),
    };
    public bool HasWhy => Why.Length > 0;

    public string Details => string.Join(" ", new[]
    {
        _device is { Cores: > 0 } c ? string.Format(texts.Get("Cores"), c.Cores) : "",
        _device?.Version is string v ? string.Format(texts.Get("Driver"), v) : "",
        _overview?.Millicelsius is int t ? string.Format(texts.Get("Temperature"), (t / 1000.0).ToString("0", CultureInfo.InvariantCulture)) : "",
    }.Where(s => s.Length > 0));

    public IReadOnlyList<NpuModelRow> Models { get; private set; } = [];
    public bool HasModels => Models.Count > 0;
    public bool HasNoModels => _overview is { HasTools: true } && !HasModels;
    public bool HasNoTools => _overview is { HasTools: false };
    public string Space => _overview?.FreeBytes is long f ? string.Format(texts.Get("Free"), ValueFormat.Bytes(f)) : "";

    // Two ways to talk to a model: a window of its own, which is installed here, and the console.
    public bool HasDesktop => _overview is { HasDesktop: true };
    public string DesktopText => texts.Get(HasDesktop ? "OpenDesktop" : "InstallDesktop");
    public bool CanDesktop => CanStart && (HasDesktop || (_overview is not null && Closed is null));
    public bool CanConsole => CanStart && _overview is { HasTools: true };
    private ControlText? Closed => backend.Control.Closed.GetValueOrDefault("update-charsiu");
    public string DesktopNote => HasDesktop || Closed is null ? texts.Get("DesktopNote") : updates.Get("Error_closed");

    // The service for other programs: one model, at one address.
    private NpuServer _server = NpuServer.Off;
    private int _served;
    public string ServerAddress => CharsiuAddress;
    public const string CharsiuAddress = "http://127.0.0.1:11434/v1";
    public bool IsServing => _server.State is ServerState.Ours;
    public bool IsNotServing => !IsServing;
    public IReadOnlyList<string> ServerModels => Models.Select(m => m.Name).ToList();
    // A list that is being filled says -1.
    public int ServedModel { get => _served; set { if (value >= 0) Set(ref _served, value); } }
    public bool CanServe => CanStart && (IsServing || (HasModels && _overview is { HasTools: true } && _server.State == ServerState.Off));
    public string ServerText => _server.State switch
    {
        ServerState.Ours => string.Format(texts.Get("ServerOn"), _server.Model),
        ServerState.Charsiu => texts.Get("ServerCharsiu"),
        ServerState.Other => texts.Get("ServerOther"),
        _ => texts.Get("ServerOff"),
    };

    public async Task ServeAsync(bool on)
    {
        if (on == IsServing || !CanServe) { Changed(); return; }
        if (!on)
        {
            await RunAsync(async () => _server = await backend.StopServerAsync());
            Changed();
            return;
        }
        var model = Models[Math.Clamp(_served, 0, Models.Count - 1)];
        await WorkAsync(string.Format(texts.Get("ServerStarts"), model.Name), async stop => _server = await backend.StartServerAsync(model.Path, stop));
    }

    // Something that takes its time, with what is said meanwhile and a way to stop it.
    private async Task WorkAsync(string says, Func<CancellationToken, Task> work)
    {
        using var stop = _stop = new CancellationTokenSource();
        Result = "";
        ErrorCode = null;
        Testing = says;
        IsTesting = true;
        Changed();
        try { await RunAsync(() => work(stop.Token)); }
        finally
        {
            _stop = null;
            IsTesting = false;
        }
        Changed();
    }

    public bool IsTesting { get => _isTesting; private set { if (Set(ref _isTesting, value)) Raise(nameof(CanStart)); } }
    // One thing at a time.
    public bool CanStart => !IsTesting && !IsBusy;
    public string Testing { get => _testing; private set => Set(ref _testing, value); }
    public string Result { get => _result; private set { if (Set(ref _result, value)) Raise(nameof(HasResult)); } }
    public bool HasResult => _result.Length > 0;
    // The CPU did it: nothing to be content with.
    public bool IsSlow { get => _isSlow; private set => Set(ref _isSlow, value); }
    public string Error => ErrorCode is string code ? texts.Get("Error_" + code) is { Length: > 0 } t ? t : updates.Get("Error_" + code) is { Length: > 0 } u ? u : string.Format(texts.Get("ErrorOther"), code) : "";
    public bool HasError => ErrorCode is not null;

    public async Task LoadAsync()
    {
        if (IsTesting) return;
        await RunAsync(ReadAsync);
        Changed();
        if (_device is not null || _searched) return;
        // Every device of this computer, so the page does not wait for it.
        await RunAsync(async () => _device = await backend.FindNpuAsync());
        _searched = true;
        Changed();
    }

    private async Task ReadAsync()
    {
        var served = _served < Models.Count && Models.Count > 0 ? Models[_served].Path : null;
        _overview = await backend.GetNpuAsync();
        _device = _overview.Device ?? _device;
        Models = _overview.Models.Select(m => new NpuModelRow(m.Name,
            m.InUse ? string.Format(texts.Get("InUse"), ValueFormat.Bytes(m.Bytes)) : ValueFormat.Bytes(m.Bytes), m.Path, texts.Get("Test"), texts.Get("Remove"))).ToList();
        _server = await backend.GetServerAsync();
        // The choice stays; else what runs now, else what charsiu takes by itself.
        var all = _overview.Models.ToList();
        var at = all.FindIndex(m => m.Path == served);
        if (at < 0) at = all.FindIndex(m => m.Name == _server.Model);
        if (at < 0) at = all.FindIndex(m => m.InUse);
        _served = Math.Max(0, at);
    }

    public async Task TestAsync(string path)
    {
        if (!CanStart || Models.FirstOrDefault(m => m.Path == path) is not { } model) return;
        await WorkAsync(string.Format(texts.Get("Testing"), model.Name), async stop =>
        {
            if (await backend.TestNpuAsync(path, stop) is not { } speed) return;
            IsSlow = !speed.OnNpu;
            Result = string.Format(texts.Get(speed.OnNpu ? "Speed" : "SpeedCpu"), model.Name, speed.PerSecond.ToString("0.0", CultureInfo.InvariantCulture));
            // The temperature, and what charsiu keeps for the model now.
            await ReadAsync();
        });
    }

    public void StopTest() => _stop?.Cancel();

    public async Task RemoveAsync(string path)
    {
        if (!CanStart) return;
        Result = "";
        await RunAsync(() => backend.RemoveModelAsync(path));
        var failed = ErrorCode;
        await RunAsync(ReadAsync);
        ErrorCode ??= failed;
        Changed();
    }

    public async Task DesktopAsync()
    {
        if (!HasDesktop)
        {
            await InstallDesktopAsync();
            return;
        }
        // One program at a time has the NPU: an older Charsiu Desktop would wait for the service without an end.
        var served = IsServing && _overview is not { DesktopShares: true };
        if (served) await ServeAsync(false);
        if (served && (HasError || IsServing)) return;
        await OpenAsync(backend.OpenDesktop);
        if (!served || HasError) return;
        IsSlow = false;
        Result = texts.Get("ServerStopped");
    }

    public Task ConsoleAsync() => OpenAsync(backend.OpenConsole);

    private async Task OpenAsync(Action open)
    {
        await RunAsync(() => { open(); return Task.CompletedTask; });
        Changed();
    }

    // The newest release, as the Updates page installs it.
    private async Task InstallDesktopAsync()
    {
        if (!CanDesktop) return;
        await WorkAsync(texts.Get("Installing"), async stop =>
        {
            var all = await backend.GetUpdatesAsync(CheckMode.Now, stop);
            if (all.Items.FirstOrDefault(i => i.Id == Products.Charsiu)?.Available is not string version) throw new UpdateException(all.Error ?? "offline");
            var progress = new Progress<UpdateProgress>(p => Testing = $"{texts.Get("Installing")}: {updates.Get("Step_" + p.Step)}{(p.Percent is int n ? $" {n} %" : "")}");
            var done = await backend.InstallUpdatesAsync(new Dictionary<string, string> { [Products.Charsiu] = version }, progress, stop);
            if (done.Items.FirstOrDefault(i => i.Error is not null)?.Error is string error && error != "cancelled") throw new UpdateException(error);
            await ReadAsync();
            if (!HasDesktop) return;
            IsSlow = false;
            Result = texts.Get("Installed");
        });
    }

    private void Changed()
    {
        // A list that gets its items chooses the first one: that is nobody's choice.
        var served = _served;
        foreach (var name in new[]
        {
            nameof(State), nameof(Works), nameof(Why), nameof(HasWhy), nameof(Details), nameof(Models), nameof(HasModels), nameof(HasNoModels), nameof(HasNoTools),
            nameof(Space), nameof(HasDesktop), nameof(DesktopText), nameof(CanDesktop), nameof(CanConsole), nameof(DesktopNote), nameof(IsServing), nameof(IsNotServing), nameof(ServerModels), nameof(ServedModel),
            nameof(CanServe), nameof(ServerText), nameof(CanStart), nameof(Error), nameof(HasError),
        })
        {
            if (name == nameof(ServedModel)) _served = served;
            Raise(name);
        }
    }
}
