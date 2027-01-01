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
public sealed class NpuViewModel(IToolBackend backend, IUpdateTexts texts, IUpdateTexts states) : ViewModelBase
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

    public bool CanChat => _overview is { HasTools: true } or { HasDesktop: true };
    public string ChatText => texts.Get(_overview is { HasDesktop: true } ? "ChatDesktop" : "ChatConsole");
    public bool LacksDesktop => _overview is { HasDesktop: false };

    public bool IsTesting { get => _isTesting; private set { if (Set(ref _isTesting, value)) Raise(nameof(CanStart)); } }
    // One thing at a time.
    public bool CanStart => !IsTesting && !IsBusy;
    public string Testing { get => _testing; private set => Set(ref _testing, value); }
    public string Result { get => _result; private set { if (Set(ref _result, value)) Raise(nameof(HasResult)); } }
    public bool HasResult => _result.Length > 0;
    // The CPU did it: nothing to be content with.
    public bool IsSlow { get => _isSlow; private set => Set(ref _isSlow, value); }
    public string Error => ErrorCode is string code ? texts.Get("Error_" + code) is { Length: > 0 } t ? t : string.Format(texts.Get("ErrorOther"), code) : "";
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
        _overview = await backend.GetNpuAsync();
        _device = _overview.Device ?? _device;
        Models = _overview.Models.Select(m => new NpuModelRow(m.Name,
            ValueFormat.Bytes(m.Bytes) + (m.InUse ? " " + texts.Get("InUse") : ""), m.Path, texts.Get("Test"), texts.Get("Remove"))).ToList();
    }

    public async Task TestAsync(string path)
    {
        if (!CanStart || Models.FirstOrDefault(m => m.Path == path) is not { } model) return;
        using var stop = _stop = new CancellationTokenSource();
        Result = "";
        ErrorCode = null;
        Testing = string.Format(texts.Get("Testing"), model.Name);
        IsTesting = true;
        Changed();
        try
        {
            await RunAsync(async () =>
            {
                if (await backend.TestNpuAsync(path, stop.Token) is not { } speed) return;
                IsSlow = !speed.OnNpu;
                Result = string.Format(texts.Get(speed.OnNpu ? "Speed" : "SpeedCpu"), model.Name, speed.PerSecond.ToString("0.0", CultureInfo.InvariantCulture));
            });
        }
        finally
        {
            _stop = null;
            IsTesting = false;
        }
        Changed();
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

    public async Task ChatAsync()
    {
        await RunAsync(() => { backend.OpenChat(); return Task.CompletedTask; });
        Changed();
    }

    private void Changed()
    {
        foreach (var name in new[]
        {
            nameof(State), nameof(Works), nameof(Why), nameof(HasWhy), nameof(Details), nameof(Models), nameof(HasModels), nameof(HasNoModels), nameof(HasNoTools),
            nameof(Space), nameof(CanChat), nameof(ChatText), nameof(LacksDesktop), nameof(CanStart), nameof(Error), nameof(HasError),
        }) Raise(name);
    }
}
