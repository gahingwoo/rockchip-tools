// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json;
using RockchipTools.Core;
using RockchipTools.Core.Testing;
using Xunit;

namespace RockchipTools.Core.Tests;

public class SettingsTests
{
    private const string DeviceKey = "SYSTEM\\CurrentControlSet\\Enum\\ACPI\\TEST0001\\0\\Device Parameters";
    private const string NpuKey = "SYSTEM\\CurrentControlSet\\Services\\testnpu\\Parameters";

    private sealed class Rig
    {
        public FakeRegistry Reg { get; } = new FakeRegistry();
        public FakeSystemInfo Info { get; } = new FakeSystemInfo();

        public Rig(bool device = true)
        {
            if (device)
            {
                Reg.SetString("SYSTEM\\CurrentControlSet\\Services\\maliwddm\\Enum", "0", "ACPI\\TEST0001\\0");
            }
        }

        public Backend Make()
        {
            var svc = new SettingsService(
                SettingsFile.Load(TestJson()), Reg, new RegistryDeviceLocator(Reg), Info);
            return new Backend(svc, Info);
        }

        public JsonElement Cli(params string[] args)
        {
            return Parse(Commands.RunCli(args, Make));
        }

        public JsonElement Helper(params string[] args)
        {
            return Parse(Commands.RunHelper(args, Make, true));
        }
    }

    private static string TestJson()
    {
        using Stream? s = typeof(SettingsTests).Assembly.GetManifestResourceStream("test-settings.json");
        Assert.NotNull(s);
        using var r = new StreamReader(s!);
        return r.ReadToEnd();
    }

    private static JsonElement Parse(CommandResult r)
    {
        Assert.DoesNotContain("\n", r.Line);
        JsonElement root = JsonDocument.Parse(r.Line).RootElement.Clone();
        Assert.Equal(1, root.GetProperty("schema").GetInt32());
        bool ok = root.GetProperty("ok").GetBoolean();
        if (ok) Assert.Equal(0, r.ExitCode); else Assert.InRange(r.ExitCode, 1, 2);
        if (ok)
        {
            Assert.Equal(JsonValueKind.Object, root.GetProperty("data").ValueKind);
            Assert.False(root.TryGetProperty("error", out _));
        }
        else
        {
            Assert.Matches("^[a-z_]+$", root.GetProperty("error").GetProperty("code").GetString());
            Assert.False(string.IsNullOrEmpty(root.GetProperty("error").GetProperty("message").GetString()));
            Assert.False(root.TryGetProperty("data", out _));
        }
        return root;
    }

    private static string Code(JsonElement root) => root.GetProperty("error").GetProperty("code").GetString() ?? "";

    private static JsonElement Setting(JsonElement root, string id)
    {
        foreach (JsonElement s in root.GetProperty("data").GetProperty("settings").EnumerateArray())
        {
            if (s.GetProperty("id").GetString() == id)
            {
                return s;
            }
        }
        throw new InvalidOperationException("setting not listed: " + id);
    }

    [Fact]
    public void ListShowsDefaultPerChipAndBuild()
    {
        var rig = new Rig();
        JsonElement hdmi = Setting(rig.Cli("settings", "list"), "gpu.hdmi_extend");
        Assert.True(hdmi.GetProperty("supported").GetBoolean());
        Assert.Equal(1, hdmi.GetProperty("default").GetInt64());
        Assert.Equal(1, hdmi.GetProperty("current").GetInt64());
        Assert.True(hdmi.GetProperty("is_default").GetBoolean());
        Assert.Equal("Off", hdmi.GetProperty("values")[0].GetProperty("en").GetString());
        Assert.Equal("关", hdmi.GetProperty("values")[0].GetProperty("zh").GetString());
        Assert.Equal("扩展到 HDMI", hdmi.GetProperty("title").GetProperty("zh").GetString());
        Assert.Equal("device", hdmi.GetProperty("restart").GetString());

        rig.Info.WindowsBuild = 26100;
        hdmi = Setting(rig.Cli("settings", "list"), "gpu.hdmi_extend");
        Assert.Equal(0, hdmi.GetProperty("default").GetInt64());

        rig.Info.Chip = "rk3576";
        JsonElement npu = Setting(rig.Cli("settings", "list"), "npu.mode");
        Assert.Equal(2, npu.GetProperty("default").GetInt64());
        Assert.True(npu.GetProperty("experimental").GetBoolean());
    }

    [Fact]
    public void ListShowsCurrentFromRegistry()
    {
        var rig = new Rig();
        rig.Reg.SetDword(DeviceKey, "HdmiExtend", 0);
        JsonElement hdmi = rig.Cli("settings", "get", "gpu.hdmi_extend").GetProperty("data");
        Assert.Equal(0, hdmi.GetProperty("current").GetInt64());
        Assert.Equal(1, hdmi.GetProperty("default").GetInt64());
        Assert.False(hdmi.GetProperty("is_default").GetBoolean());
    }

    [Fact]
    public void UnsupportedChipIsListedAndSetIsRefused()
    {
        var rig = new Rig();
        rig.Info.Chip = "rk3576";
        JsonElement hdmi = Setting(rig.Cli("settings", "list"), "gpu.hdmi_extend");
        Assert.False(hdmi.GetProperty("supported").GetBoolean());
        Assert.Equal(ErrorCodes.NotSupported, Code(rig.Helper("set", "gpu.hdmi_extend", "1")));
        Assert.False(rig.Reg.HasValue(DeviceKey, "HdmiExtend"));
    }

    [Fact]
    public void SetWritesAndRepliesWithRestart()
    {
        var rig = new Rig();
        JsonElement data = rig.Helper("set", "gpu.hdmi_extend", "0").GetProperty("data");
        Assert.Equal("gpu.hdmi_extend", data.GetProperty("id").GetString());
        Assert.Equal(0, data.GetProperty("value").GetInt64());
        Assert.Equal("device", data.GetProperty("restart").GetString());
        Assert.Equal(0u, rig.Reg.ReadDword(DeviceKey, "HdmiExtend"));

        // A driver that is not installed never gets a key created for it.
        Assert.Equal(ErrorCodes.DeviceNotFound, Code(rig.Helper("set", "npu.mode", "2")));
        Assert.Null(rig.Reg.ReadDword(NpuKey, "Mode"));
        rig.Info.PresentDrivers.Add("testnpu");
        rig.Helper("set", "npu.mode", "2");
        Assert.Equal(2u, rig.Reg.ReadDword(NpuKey, "Mode"));
        rig.Helper("set", "test.level", "10");
        Assert.Equal(10u, rig.Reg.ReadDword("SOFTWARE\\RockchipToolsTest", "Level"));
    }

    [Theory]
    [InlineData("gpu.hdmi_extend", "2")]
    [InlineData("gpu.hdmi_extend", "abc")]
    [InlineData("gpu.hdmi_extend", "-1")]
    [InlineData("npu.mode", "1")]
    [InlineData("test.level", "11")]
    public void BadValueIsRefused(string id, string value)
    {
        var rig = new Rig();
        Assert.Equal(ErrorCodes.BadValue, Code(rig.Helper("set", id, value)));
    }

    [Fact]
    public void UnknownIdIsRefused()
    {
        var rig = new Rig();
        Assert.Equal(ErrorCodes.UnknownSetting, Code(rig.Helper("set", "SOFTWARE\\Evil", "1")));
        Assert.Equal(ErrorCodes.UnknownSetting, Code(rig.Helper("reset", "nope")));
        Assert.Equal(ErrorCodes.UnknownSetting, Code(rig.Cli("settings", "get", "nope")));
    }

    [Fact]
    public void AccessDeniedIsReported()
    {
        var rig = new Rig();
        rig.Reg.DenyWrite = true;
        Assert.Equal(ErrorCodes.AccessDenied, Code(rig.Helper("set", "gpu.hdmi_extend", "0")));
        Assert.Equal(ErrorCodes.AccessDenied, Code(rig.Helper("reset", "gpu.hdmi_extend")));
    }

    [Fact]
    public void ResetDeletesTheValue()
    {
        var rig = new Rig();
        rig.Reg.SetDword(DeviceKey, "HdmiExtend", 0);
        JsonElement data = rig.Helper("reset", "gpu.hdmi_extend").GetProperty("data");
        Assert.Equal(1, data.GetProperty("value").GetInt64());
        Assert.False(rig.Reg.HasValue(DeviceKey, "HdmiExtend"));
    }

    [Fact]
    public void DeviceNotFound()
    {
        var rig = new Rig(device: false);
        Assert.Equal(ErrorCodes.DeviceNotFound, Code(rig.Helper("set", "gpu.hdmi_extend", "0")));
        JsonElement hdmi = Setting(rig.Cli("settings", "list"), "gpu.hdmi_extend");
        Assert.Equal(1, hdmi.GetProperty("current").GetInt64());
    }

    [Fact]
    public void HelperNeedsElevationAndKnowsOnlySetAndReset()
    {
        var rig = new Rig();
        JsonElement r = Parse(Commands.RunHelper(new[] { "set", "gpu.hdmi_extend", "0" }, rig.Make, false));
        Assert.Equal(ErrorCodes.NeedsElevation, Code(r));
        Assert.Equal(ErrorCodes.UnknownCommand, Code(rig.Helper("run", "x")));
        Assert.Equal(ErrorCodes.Usage, Code(rig.Helper("set", "gpu.hdmi_extend")));
        Assert.Equal(ErrorCodes.Usage, Code(rig.Helper()));
        Assert.Equal(ErrorCodes.UnknownCommand, Code(rig.Cli("set", "gpu.hdmi_extend", "0")));
    }

    [Fact]
    public void StatusShape()
    {
        var rig = new Rig();
        rig.Info.PresentDrivers.Add("maliwddm");
        JsonElement data = rig.Cli("status").GetProperty("data");
        Assert.Equal("rk3588", data.GetProperty("chip").GetString());
        Assert.Equal("Test Board", data.GetProperty("board").GetString());
        Assert.Equal(22631, data.GetProperty("windows_build").GetInt32());
        Assert.Equal("0.0-test", data.GetProperty("firmware_version").GetString());
        JsonElement drivers = data.GetProperty("drivers");
        Assert.Equal(2, drivers.GetArrayLength());
        Assert.Equal("maliwddm", drivers[0].GetProperty("name").GetString());
        Assert.True(drivers[0].GetProperty("present").GetBoolean());
        Assert.False(drivers[1].GetProperty("present").GetBoolean());
        Assert.Equal(JsonValueKind.Null, drivers[1].GetProperty("version").ValueKind);
    }

    [Fact]
    public void RegistrySystemInfoReadsBiosKeys()
    {
        var reg = new FakeRegistry();
        reg.SetString(RegistryPaths.Bios, "SystemProductName", "Some RK3576 Board");
        reg.SetString(RegistryPaths.Bios, "BIOSVersion", "v1");
        reg.SetString(RegistryPaths.CurrentVersion, "CurrentBuildNumber", "22631");
        reg.AddKey(RegistryPaths.Services + "\\maliwddm");
        var info = new RegistrySystemInfo(reg);
        Assert.Equal("rk3576", info.Chip);
        Assert.Equal("Some RK3576 Board", info.Board);
        Assert.Equal("v1", info.FirmwareVersion);
        Assert.Equal(22631, info.WindowsBuild);
        Assert.True(info.GetDriver("maliwddm").Present);
        Assert.False(info.GetDriver("other").Present);
        Assert.Equal("unknown", new RegistrySystemInfo(new FakeRegistry()).Chip);
        // Only where the name says nothing.
        Assert.Equal("rk3576", new RegistrySystemInfo(new FakeRegistry(), "rk3576").Chip);
        Assert.Equal(info.Chip, new RegistrySystemInfo(reg, "rk3566").Chip);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"schema\":2,\"settings\":[]}")]
    [InlineData("{\"schema\":1}")]
    [InlineData("{\"schema\":1,\"settings\":[{\"id\":\"a\"}]}")]
    [InlineData("{\"schema\":1,\"settings\":[{\"id\":\"a\",\"type\":\"bool\",\"registry\":{\"location\":\"elsewhere\",\"value\":\"V\",\"type\":\"dword\"}}]}")]
    [InlineData("{\"schema\":1,\"settings\":[{\"id\":\"a\",\"type\":\"enum\",\"registry\":{\"location\":\"hklm\",\"path\":\"SOFTWARE\\\\X\",\"value\":\"V\",\"type\":\"dword\"}}]}")]
    [InlineData("{\"schema\":1,\"settings\":[{\"id\":\"a\",\"type\":\"bool\",\"registry\":{\"location\":\"hklm\",\"path\":\"SOFTWARE\\\\X\",\"value\":\"V\",\"type\":\"dword\"},\"defaults\":[{\"value\":7}]}]}")]
    public void MalformedSettingsFileIsRefused(string json)
    {
        RkException e = Assert.Throws<RkException>(() => SettingsFile.Load(json));
        Assert.Equal(ErrorCodes.Internal, e.Code);
    }
}
