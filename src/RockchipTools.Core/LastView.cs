// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json;
using System.Text.Json.Nodes;
using RockchipTools.Core.Update;

namespace RockchipTools.Core;

// What the pages showed last, null where nothing is known.
public sealed record KnownView(IReadOnlyList<DriverInfo>? Drivers, UpdateOverview? Updates, SshState? Ssh)
{
    public static readonly KnownView Nothing = new(null, null, null);
}

// Keeps it in %LOCALAPPDATA%, so that a page has something to show while the
// real answer is on its way. Only for showing: nothing is decided or installed
// by it. key: what this computer runs; after a change of that it counts no more.
public sealed class LastView(string folder, Func<string> key)
{
    private readonly UpdateStore _store = new(folder);
    private readonly Dictionary<string, string> _written = [];

    public KnownView Read() => new(ReadDrivers(), ReadUpdates(), ReadSsh());

    public void Write(IReadOnlyList<DriverInfo> drivers)
    {
        var list = new JsonArray();
        foreach (var d in drivers)
            list.Add((JsonNode)new JsonObject { ["id"] = d.Id, ["name"] = d.Name, ["version"] = d.Version, ["date"] = d.Date, ["status"] = d.Status });
        Write("drivers", new JsonObject { ["drivers"] = list });
    }

    public void Write(UpdateOverview o)
    {
        var list = new JsonArray();
        foreach (var i in o.Items)
        {
            list.Add((JsonNode)new JsonObject
            {
                ["id"] = i.Id, ["status"] = i.Status.ToString(), ["installed"] = i.Installed, ["available"] = i.Available,
                ["changes"] = i.Changes, ["note"] = i.Note, ["link"] = i.Link,
            });
        }
        Write("updates", new JsonObject { ["checked"] = o.CheckedAt, ["items"] = list });
    }

    // Without the keys: they are none of a file's business.
    public void Write(SshState s) => Write("ssh", new JsonObject
    {
        ["installed"] = s.Installed, ["on"] = s.On, ["password"] = s.Password, ["port"] = s.Port,
    });

    private IReadOnlyList<DriverInfo>? ReadDrivers() => Read("drivers", r => r.GetProperty("drivers").EnumerateArray().Select(d =>
        new DriverInfo(d.GetProperty("id").GetString()!, d.GetProperty("name").GetString()!, d.GetProperty("version").GetString(),
            d.GetProperty("date").GetString(), d.GetProperty("status").GetString()!)).ToList());

    private UpdateOverview? ReadUpdates() => Read("updates", r => new UpdateOverview(r.GetProperty("items").EnumerateArray().Select(i =>
        new UpdateItem(i.GetProperty("id").GetString()!, Enum.Parse<UpdateStatus>(i.GetProperty("status").GetString()!),
            i.GetProperty("installed").GetString(), i.GetProperty("available").GetString(), i.GetProperty("changes").GetInt32(),
            i.GetProperty("note").GetString(), i.GetProperty("link").GetString())).ToList(),
        r.GetProperty("checked") is { ValueKind: JsonValueKind.String } t ? t.GetDateTimeOffset() : null, null));

    private SshState? ReadSsh() => Read("ssh", r => new SshState(r.GetProperty("installed").GetBoolean(), r.GetProperty("on").GetBoolean(),
        r.GetProperty("password").GetBoolean(), r.GetProperty("port").GetInt32(), null));

    private string FileOf(string name) => Path.Combine(folder, $"last-{name}.json");

    private T? Read<T>(string name, Func<JsonElement, T> make) where T : class
    {
        if (UpdateStore.Read(FileOf(name)) is not JsonElement r) return null;
        try { return r.GetProperty("key").GetString() == key() ? make(r) : null; }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    private void Write(string name, JsonObject o)
    {
        o["key"] = key();
        var text = o.ToJsonString();
        lock (_written)
        {
            // The same again is no reason to write on an eMMC.
            if (_written.GetValueOrDefault(name) == text) return;
            _written[name] = text;
            _store.Write(FileOf(name), o);
        }
    }
}
