// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using RockchipTools.Core.Devices;

namespace RockchipTools.Core.Update;

// The elevated side. The window says which product and which version, and
// sends the bytes of the file. The helper finds the hash itself, in a signed
// list or from GitHub, and nothing the window says can change it.
//   window: list {manifest, signature} | install {id, version, way} | cancel | bye |
//           end (of the file) | fix {id, language} | ssh {change, key} |
//           repair {way} (the driver package on this disk) | devices {change, ids} |
//           prepare {change} (test signing or hibernation, for a board of others) |
//           settings {values} (of data/settings.json)
//   helper: send | step {step, percent, cancel} | done {restart} |
//           failed {code, detail, undone} | fixed {report}
public sealed class HelperServer(
    Stream stream, UpdateInstaller installer, CatalogLoader loader, IReadOnlyList<string> publicKeys, WifiFix? wifi = null,
    SshScript? ssh = null, DeviceChanger? devices = null, HardwareChanger? hardware = null)
{
    private readonly HelperWire _wire = new(stream);
    private readonly Channel<(byte Kind, byte[] Content)> _in = Channel.CreateBounded<(byte, byte[])>(16);
    private readonly Dictionary<string, Catalog> _asked = [];
    private Catalog? _signed;
    private CancellationTokenSource? _cancel;

    public async Task RunAsync()
    {
        var reading = Task.Run(ReadAsync);
        while (await _in.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            var (kind, content) = await _in.Reader.ReadAsync().ConfigureAwait(false);
            // Pieces of a file that was refused meanwhile.
            if (kind != HelperWire.Json) continue;
            JsonElement m;
            try { m = HelperWire.ReadJson(content); }
            catch (JsonException) { break; }
            var what = Text(m, "do");
            if (what == "bye") break;
            if (what == "list") ReadList(m);
            else if (what == "install") await InstallAsync(Text(m, "id") ?? "", Text(m, "version") ?? "", Way(m)).ConfigureAwait(false);
            else if (what == "repair") await RunAsync("repair", ct => installer.RepairDriversAsync(StepAsync, ct, Way(m))).ConfigureAwait(false);
            else if (what == "prepare") await PrepareAsync(Text(m, "change") ?? "").ConfigureAwait(false);
            else if (what == "settings") await AnswerAsync(hardware is null ? "not_allowed" : await hardware.ApplyAsync(Values(m)).ConfigureAwait(false)).ConfigureAwait(false);
            else if (what == "devices") await DevicesAsync(m).ConfigureAwait(false);
            else if (what == "fix") await FixAsync(Text(m, "id") ?? "", Text(m, "language") ?? "").ConfigureAwait(false);
            else if (what == "ssh") await SshAsync(Text(m, "change") ?? "", Text(m, "key")).ConfigureAwait(false);
            else if (what is not ("cancel" or "end")) break;
        }
        _in.Writer.TryComplete();
        await stream.DisposeAsync().ConfigureAwait(false);
        try { await reading.ConfigureAwait(false); }
        catch (Exception e) when (e is IOException or ObjectDisposedException or ChannelClosedException or InvalidDataException) { }
    }

    // Only the names of DriverWay; without one it is an update.
    private static DriverWay Way(JsonElement m) =>
        Text(m, "way") is string w && Enum.GetNames<DriverWay>().Contains(w) ? Enum.Parse<DriverWay>(w) : DriverWay.Update;

    // Only the names of SshChange, and only a line that is a public key.
    private async Task SshAsync(string change, string? key)
    {
        var report = ssh is not null && Enum.GetNames<SshChange>().Contains(change)
            ? await ssh.ChangeAsync(Enum.Parse<SshChange>(change), key).ConfigureAwait(false) : null;
        try { await _wire.SendAsync(new JsonObject { ["say"] = "fixed", ["report"] = report }).ConfigureAwait(false); }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { }
    }

    // Answers "ok" or a code. DeviceChanger decides what may be changed.
    private async Task DevicesAsync(JsonElement m)
    {
        var ids = m.TryGetProperty("ids", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.String).Select(i => i.GetString()!).Take(200).ToList() : [];
        string answer;
        try { answer = devices is null ? "not_allowed" : await devices.ChangeAsync(Text(m, "change") ?? "", ids).ConfigureAwait(false) ?? "ok"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            installer.Log("devices: " + e.Message);
            answer = "change_failed";
        }
        try { await _wire.SendAsync(new JsonObject { ["say"] = "fixed", ["report"] = answer }).ConfigureAwait(false); }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { }
    }

    // Answers "ok" or a code. The installer knows the two changes there are.
    private async Task PrepareAsync(string change) => await AnswerAsync(await installer.PrepareAsync(change).ConfigureAwait(false)).ConfigureAwait(false);

    // Id and number, or null for the default. HardwareSettings knows what may be written.
    private static Dictionary<string, long?> Values(JsonElement m)
    {
        var all = new Dictionary<string, long?>();
        if (!m.TryGetProperty("values", out var v) || v.ValueKind != JsonValueKind.Object) return all;
        foreach (var p in v.EnumerateObject().Take(100))
        {
            if (p.Value.ValueKind == JsonValueKind.Null) all[p.Name] = null;
            // Something else than a whole number is no allowed value.
            else all[p.Name] = p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt64(out var n) ? n : long.MinValue;
        }
        return all;
    }

    private async Task AnswerAsync(string? code)
    {
        try { await _wire.SendAsync(new JsonObject { ["say"] = "fixed", ["report"] = code ?? "ok" }).ConfigureAwait(false); }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { }
    }

    private async Task ReadAsync()
    {
        try
        {
            while (await _wire.ReceiveAsync().ConfigureAwait(false) is (byte Kind, byte[] Content) frame)
            {
                if (frame.Kind == HelperWire.Json && frame.Content.Length < 200 && IsCancel(frame.Content))
                    _cancel?.Cancel();
                await _in.Writer.WriteAsync(frame).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidDataException or ChannelClosedException) { }
        finally
        {
            // The window is gone: stop what may still be stopped.
            _cancel?.Cancel();
            _in.Writer.TryComplete();
        }
    }

    private void ReadList(JsonElement m)
    {
        try
        {
            _signed = CatalogFormat.ReadSigned(
                Convert.FromBase64String(Text(m, "manifest") ?? ""),
                Convert.FromBase64String(Text(m, "signature") ?? ""), publicKeys);
        }
        catch (Exception e) when (e is UpdateException or FormatException)
        {
            _signed = null;
        }
    }

    private Task InstallAsync(string id, string version, DriverWay way) => RunAsync($"{id} {version}", async ct =>
    {
        var product = Products.Find(id, installer.Machine.Board, installer.Machine.Arch);
        if (product is null || !product.NeedsRights) throw new UpdateException("bad_item", id);
        var catalog = await CatalogAsync(product.Repo, ct).ConfigureAwait(false);
        var offer = catalog.Exact(product, version) ?? throw new UpdateException("not_in_list", version);
        installer.Check(product, offer, catalog.Signed, way);
        return await installer.InstallAsync(product, offer, file => ReceiveAsync(offer.Asset, file, ct), StepAsync, ct, way).ConfigureAwait(false);
    });

    // work: true when Windows has to restart.
    private async Task RunAsync(string name, Func<CancellationToken, Task<bool>> work)
    {
        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        try
        {
            var restart = await work(cancel.Token).ConfigureAwait(false);
            await _wire.SendAsync(new JsonObject { ["say"] = "done", ["restart"] = restart }).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not ObjectDisposedException)
        {
            installer.Log($"{name}: {e}");
            var (code, undone) = e switch
            {
                InstallFailedException f => (f.Code, f.Undone),
                UpdateException u => (u.Code, false),
                OperationCanceledException => ("cancelled", false),
                IOException or UnauthorizedAccessException => ("disk_error", false),
                _ => ("internal", false),
            };
            try
            {
                await _wire.SendAsync(new JsonObject
                {
                    ["say"] = "failed", ["code"] = code, ["detail"] = e.Message, ["undone"] = undone,
                }).ConfigureAwait(false);
            }
            catch (IOException) { }
        }
        finally
        {
            _cancel = null;
        }
    }

    // The one fix there is. The script is the program's own, beside the helper.
    private async Task FixAsync(string id, string language)
    {
        var report = id == "wifi" && wifi is not null ? await wifi.FixAsync(language).ConfigureAwait(false) : null;
        installer.Log($"fix {id}: {report ?? "no answer"}");
        try { await _wire.SendAsync(new JsonObject { ["say"] = "fixed", ["report"] = report }).ConfigureAwait(false); }
        catch (IOException) { }
    }

    private async Task<Catalog> CatalogAsync(string repo, CancellationToken ct)
    {
        if (_signed is not null) return _signed;
        if (!_asked.TryGetValue(repo, out var c))
            _asked[repo] = c = await loader.LoadGitHubAsync([repo], ct).ConfigureAwait(false);
        return c;
    }

    // Asks for the bytes and writes them; the installer hashes the file.
    private async Task ReceiveAsync(ReleaseAsset asset, Stream file, CancellationToken ct)
    {
        await _wire.SendAsync(new JsonObject { ["say"] = "send" }, ct).ConfigureAwait(false);
        for (long have = 0; have < asset.Size;)
        {
            if (!await _in.Reader.WaitToReadAsync(ct).ConfigureAwait(false)) throw new UpdateException("cancelled");
            var (kind, content) = await _in.Reader.ReadAsync(ct).ConfigureAwait(false);
            if (kind != HelperWire.Data || have + content.Length > asset.Size)
                throw new UpdateException(IsCancel(content) ? "cancelled" : "bad_transfer");
            await file.WriteAsync(content, ct).ConfigureAwait(false);
            have += content.Length;
        }
    }

    private async Task StepAsync(string step, int? percent, bool mayCancel)
    {
        try
        {
            await _wire.SendAsync(new JsonObject
            {
                ["say"] = "step", ["step"] = step, ["percent"] = percent, ["cancel"] = mayCancel,
            }).ConfigureAwait(false);
        }
        // A window that is gone is no reason to stop half way.
        catch (Exception e) when (e is IOException or ObjectDisposedException) { }
    }

    private static bool IsCancel(byte[] content)
    {
        try { return Text(HelperWire.ReadJson(content), "do") == "cancel"; }
        catch (JsonException) { return false; }
    }

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;
}
