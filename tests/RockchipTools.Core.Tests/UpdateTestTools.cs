// SPDX-License-Identifier: GPL-2.0-only
using System.IO.Compression;
using System.IO.Pipes;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using RockchipTools.Core.Testing;
using RockchipTools.Core.Update;

namespace RockchipTools.Core.Tests;

// A made-up internet: address to bytes, with ranges, and ways to go wrong.
internal sealed class FakeNet : HttpMessageHandler
{
    public Dictionary<string, byte[]> Files { get; } = [];
    public Dictionary<string, string> Redirects { get; } = [];
    public HashSet<string> DeadHosts { get; } = [];
    public List<(string Url, long? From)> Requests { get; } = [];
    // The next answers of a file end after so many bytes.
    public Queue<int> BreakAfter { get; } = new();
    public bool IgnoreRanges { get; set; }
    // No answer until this is done.
    public Task? Silence { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (Silence is not null) await Silence.WaitAsync(ct);
        return await AnswerAsync(request, ct);
    }

    private Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var url = request.RequestUri!.AbsoluteUri;
        var range = request.Headers.Range?.Ranges.Single();
        lock (Requests) Requests.Add((url, range?.From));
        if (DeadHosts.Contains(request.RequestUri.Host)) throw new HttpRequestException("no route");
        if (Redirects.TryGetValue(url, out var to))
        {
            var r = new HttpResponseMessage(HttpStatusCode.Found);
            r.Headers.Location = new Uri(to);
            return Task.FromResult(r);
        }
        if (!Files.TryGetValue(url, out var data)) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        long from = 0, end = data.Length - 1;
        var partial = range is not null && !IgnoreRanges;
        if (partial)
        {
            from = range!.From ?? 0;
            end = Math.Min(range.To ?? end, end);
        }
        var body = data[(int)from..(int)(end + 1)];
        Stream stream = new MemoryStream(body);
        if (url.EndsWith(".zip", StringComparison.Ordinal) && BreakAfter.TryDequeue(out var n)) stream = new BrokenStream(body, n);
        var response = new HttpResponseMessage(partial ? HttpStatusCode.PartialContent : HttpStatusCode.OK)
        {
            Content = new StreamContent(stream),
        };
        if (partial) response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, end, data.Length);
        return Task.FromResult(response);
    }

    private sealed class BrokenStream(byte[] data, int limit) : MemoryStream(data)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            var left = limit - (int)Position;
            if (left <= 0) throw new IOException("connection reset");
            return base.ReadAsync(buffer[..Math.Min(buffer.Length, left)], ct);
        }
    }
}

internal sealed class FakeRunner : IProgramRunner
{
    public List<string> Calls { get; } = [];
    public Func<string, string, Action<string>, int> OnRun { get; set; } = (_, _, _) => 0;

    public Task<int> RunAsync(string file, string arguments, string folder, Action<string> line, TimeSpan limit)
    {
        lock (Calls) Calls.Add(Path.GetFileName(file.Replace('\\', '/')) + " " + arguments);
        return Task.FromResult(OnRun(file, arguments, line));
    }
}

// The helper on the other end of a pipe, in this process.
internal sealed class FakeHelperStarter(Rig rig) : IHelperStarter
{
    public bool IsAvailable { get; set; } = true;
    public bool Refuse { get; set; }
    public Task? Server { get; private set; }

    public async Task<Stream> StartAsync(CancellationToken ct)
    {
        if (Refuse) throw new UpdateException("rights_refused");
        var name = "rktools_test_" + Guid.NewGuid().ToString("N")[..12];
        var window = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var helper = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await Task.WhenAll(window.WaitForConnectionAsync(ct), helper.ConnectAsync(ct));
        Server = new HelperServer(helper, rig.Installer, new CatalogLoader(new UpdateHttp(rig.HelperNet), []), rig.Keys, rig.Wifi, null, rig.Devices, rig.Hardware).RunAsync();
        return window;
    }
}

internal sealed class FakeUserInstaller : IUserInstaller
{
    public List<string> Calls { get; } = [];
    public Task<int> RunAsync(string file, string arguments, CancellationToken ct)
    {
        Calls.Add(Path.GetFileName(file) + " " + arguments);
        return Task.FromResult(0);
    }
}

// A TaishanPi 3M with some drivers, in a folder of its own.
internal sealed class Rig : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "rktools-test-" + Guid.NewGuid().ToString("N")[..12]);
    public FakeRegistry Registry { get; } = new();
    public FakeRegistry User { get; } = new();
    public FakeNet Net { get; } = new();
    // What the helper sees; the same net unless a test says otherwise.
    public FakeNet HelperNet { get; set; }
    public FakeRunner Runner { get; } = new();
    public FakeUserInstaller UserInstaller { get; } = new();
    public List<string> Keys { get; } = [];
    public WifiFix? Wifi { get; set; }
    public Devices.DeviceChanger? Devices { get; set; }
    public HardwareChanger? Hardware { get; set; }
    public Func<string, bool> Admins { get; set; } = _ => true;
    public AppLayout Layout { get; }
    public Machine Machine { get; }
    // As the elevated helper reads it.
    public Machine HelperMachine { get; }
    // Has the control file opened "other-rk3576"?
    public bool AnyRk3576 { get; set; }
    public UpdateInstaller Installer { get; }
    public FakeHelperStarter Helper { get; }
    // What install.cmd writes, and the ACPI table of this made-up Windows.
    public string SetupRecord => Path.Combine(Root, "ProgramData", "rk3588", "installed.json");
    public string AcpiTable => Path.Combine(Root, "acpitabl.dat");
    public string AppVersion { get; }
    public DateTimeOffset Now { get; set; } = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

    private readonly Dictionary<string, List<string>> _releases = [];

    public Rig(string product = "JLCLab (LCKFB) TaishanPi 3M", string firmware = "rk3576-TaishanPi3M-0.6.3", string appVersion = "0.1.0")
    {
        AppVersion = appVersion;
        HelperNet = Net;
        var programFiles = Path.Combine(Root, "Program Files");
        Layout = new AppLayout(Path.Combine(programFiles, AppLayout.FolderName));
        Directory.CreateDirectory(Layout.VersionFolder("0.1.0"));
        Directory.CreateDirectory(Path.Combine(Root, "INF"));
        Registry.SetString(RegistryPaths.Bios, "SystemProductName", product);
        Registry.SetString(RegistryPaths.Bios, "BIOSVersion", firmware);
        Registry.SetString(RegistryPaths.CurrentVersion, "CurrentBuildNumber", "22631");
        Machine Read(Func<bool> other) => new()
        {
            TakesOtherRk3576 = other,
            LocalMachine = Registry, CurrentUser = User, InfFolder = Path.Combine(Root, "INF"),
            DriverStore = Path.Combine(Root, "store"),
            ProgramFiles = programFiles, Arch = "arm64", AppVersion = appVersion, AcpiTable = AcpiTable, SystemDrive = Root,
        };
        Machine = Read(() => AnyRk3576);
        var tool = Path.Combine(Root, "rockchip-firmware-update.exe");
        File.WriteAllText(tool, "");
        HelperMachine = Read(() => true);
        Installer = new UpdateInstaller(HelperMachine, Layout, Runner, Path.Combine(Root, "Windows"))
        {
            FirmwareTool = tool, FollowUpFile = Path.Combine(Root, "expected.json"),
            SetupPackage = Path.Combine(Root, "ProgramData", "drivers"), IsAdmins = f => Admins(f),
            SetupRecord = SetupRecord,
        };
        Helper = new FakeHelperStarter(this);
        foreach (var repo in Products.Repos(Machine.Board, true)) Publish(repo);
    }

    public UpdateStore Store => new(Path.Combine(Root, "user"));

    public UpdateService Service() => new(Machine, new UpdateHttp(Net), Store, Helper, UserInstaller, Keys, () => Now)
    {
        RetryDelay = TimeSpan.Zero,
    };

    // Adds a release; the API answer and the files follow.
    public void Release(string repo, string tag, bool pre, params (string Name, byte[] Data)[] files)
    {
        var assets = files.Select(f =>
        {
            Net.Files[$"https://github.com/{repo}/releases/download/{tag}/{f.Name}"] = f.Data;
            return $"{{\"name\":\"{f.Name}\",\"size\":{f.Data.Length},\"digest\":\"sha256:{Sha(f.Data)}\"}}";
        });
        if (!_releases.TryGetValue(repo, out var list)) _releases[repo] = list = [];
        list.Add($"{{\"tag_name\":\"{tag}\",\"draft\":false,\"prerelease\":{(pre ? "true" : "false")},\"assets\":[{string.Join(',', assets)}]}}");
        Publish(repo);
    }

    private void Publish(string repo) =>
        Net.Files[$"https://api.github.com/repos/{repo}/releases?per_page=30"] =
            Encoding.UTF8.GetBytes("[" + string.Join(',', _releases.GetValueOrDefault(repo) ?? []) + "]");

    // A driver package Windows holds.
    public void Driver(string oem, string inf, byte[] content, bool inUse = true)
    {
        File.WriteAllBytes(Path.Combine(Root, "INF", oem), content);
        var folder = Directory.CreateDirectory(Path.Combine(Root, "store", $"{inf}_arm64_{oem[..^4]}")).FullName;
        File.WriteAllBytes(Path.Combine(folder, inf), content);
        if (inUse) Registry.SetString($@"{InstalledDrivers.Classes}\{{c}}\{oem[3..^4].PadLeft(4, '0')}", "InfPath", oem);
    }

    public static byte[] Inf(string name, string date, string version) =>
        Encoding.ASCII.GetBytes($"; {name}\r\n[Version]\r\nDriverVer = {date},{version} ; made up\r\n");

    // A driver package zip like the real one.
    public static byte[] DriverZip(string version, params (string Dir, byte[] Inf)[] drivers) => DriverZipFor("tspi3m", version, drivers);

    public static byte[] DriverZipFor(string board, string version, params (string Dir, byte[] Inf)[] drivers) => DriverZipFor(board, version, 0, drivers);

    public static byte[] DriverZipFor(string board, string version, int knows, params (string Dir, byte[] Inf)[] drivers)
    {
        var files = new List<(string, byte[])>
        {
            ("install.cmd", "x"u8.ToArray()),
            ($"boards/{board}.txt", Encoding.ASCII.GetBytes(string.Join('\n', drivers.Select(d => d.Dir)))),
            ($"boards/{board}-builds.txt", Encoding.ASCII.GetBytes(string.Join('\n', drivers.Select(d => d.Dir + "\t0\t99999").Append("old10\t0\t21999")))),
            ("manifest.json", Encoding.ASCII.GetBytes($"{{\"version\":\"{version}\",{(knows > 0 ? $"\"interface\":{knows}," : "")}\"drivers\":[" + string.Join(',',
                drivers.Select(d => $"{{\"dir\":\"{d.Dir}\",\"what\":\"What {d.Dir}\",\"infs\":[\"{d.Dir}.inf\"]}}")) + "]}")),
        };
        if (board == "rk3588" && knows >= 0) files.Add((DriverPackage.Table, "SSDT"u8.ToArray()));
        files.AddRange(drivers.Select(d => ($"drivers/{d.Dir}/{d.Dir}.inf", d.Inf)));
        files.Add(("SHA256SUMS.txt", Encoding.ASCII.GetBytes(string.Concat(files.Select(f => $"{Sha(f.Item2)}  {f.Item1}\n")))));
        return Zip("rockchip-drivers", files);
    }

    public static byte[] Zip(string top, IEnumerable<(string Name, byte[] Data)> files)
    {
        using var m = new MemoryStream();
        using (var zip = new ZipArchive(m, ZipArchiveMode.Create, true))
        {
            foreach (var (name, data) in files)
            {
                using var s = zip.CreateEntry(top.Length > 0 ? top + "/" + name : name).Open();
                s.Write(data);
            }
        }
        return m.ToArray();
    }

    public static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public void Dispose()
    {
        try { Directory.Delete(Root, true); }
        catch (IOException) { }
    }
}
