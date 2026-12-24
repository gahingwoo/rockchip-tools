// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Firmware;

namespace RockchipTools.Core.Tests;

public class FirmwareSettingsTests
{
    // Two options in the shape scripts/features.py writes (settings.schema 1):
    // a whole UINT8 variable, and a field of a larger variable without runtime access.
    private const string Json = """
    {"boards":{"TaishanPi3M":{"settings":{"schema":1,"options":[
     {"id":"BootStyle","prompt":{"en-US":"Boot Style","zh-Hans":"启动方式"},"help":{},
      "variable":{"name":"BootStyle","guid":"11111111-2222-3333-4444-555555555555","attributes":7,"attributeNames":["NV","BS","RT"],"size":1},
      "standalone":true,"offset":0,"width":1,"type":"oneof","resetRequired":true,"default":0,
      "values":[{"value":0,"label":{"en-US":"Quick start (system picker)"}},{"value":1,"label":{"en-US":"Normal boot"}}]},
     {"id":"OsPickerTimeout","prompt":{"en-US":"OS Selection Timeout"},
      "variable":{"name":"OsPickerTimeout","guid":"11111111-2222-3333-4444-555555555555","attributes":7,"size":1},
      "standalone":true,"offset":0,"width":1,"type":"numeric","default":3,"min":0,"max":30,"step":1,
      "grayedOutWhen":["BootStyle@0 == 1"]},
     {"id":"Net@2","prompt":{"en-US":"PXE"},
      "variable":{"name":"Net","guid":"11111111-2222-3333-4444-555555555555","attributes":3,"size":4},
      "standalone":false,"offset":2,"width":1,"type":"checkbox","default":0,
      "values":[{"value":0,"label":{"en-US":"Disabled"}},{"value":1,"label":{"en-US":"Enabled"}}]}
    ]}}}}
    """;

    private sealed class Recorded : IFirmwareVariables
    {
        public readonly Dictionary<string, (byte[] Data, uint Attributes)> Store = new();
        public int Writes;
        public (byte[] Data, uint Attributes)? Read(string name, Guid guid) =>
            Store.TryGetValue(name, out var v) ? v : null;
        public void Write(string name, Guid guid, byte[] data, uint attributes)
        {
            Writes++;
            Store[name] = (data, attributes);
        }
    }

    private static FirmwareOption Opt(string id) =>
        FirmwareSettings.Parse(Json, "TaishanPi3M").Single(o => o.Id == id);

    [Fact]
    public void ReadsAndWritesAWholeVariable()
    {
        var vars = new Recorded { Store = { ["BootStyle"] = ([0], 7) } };
        Assert.Equal(0, FirmwareSettings.Get(vars, Opt("BootStyle")));
        FirmwareSettings.Set(vars, Opt("BootStyle"), 1);
        Assert.Equal(new byte[] { 1 }, vars.Store["BootStyle"].Data);
        FirmwareSettings.Set(vars, Opt("BootStyle"), 1);
        Assert.Equal(1, vars.Writes);   // same value: no second write
    }

    [Fact]
    public void RefusesAValueOutsideTheDescription()
    {
        var vars = new Recorded { Store = { ["BootStyle"] = ([0], 7), ["OsPickerTimeout"] = ([3], 7) } };
        Assert.Equal("value_not_allowed",
            Assert.Throws<FirmwareSettingException>(() => FirmwareSettings.Set(vars, Opt("BootStyle"), 2)).Code);
        Assert.Equal("value_not_allowed",
            Assert.Throws<FirmwareSettingException>(() => FirmwareSettings.Set(vars, Opt("OsPickerTimeout"), 31)).Code);
        Assert.Equal(0, vars.Writes);
    }

    [Fact]
    public void RefusesAVariableWithoutRuntimeAccess()
    {
        var vars = new Recorded { Store = { ["Net"] = ([0, 0, 0, 0], 3) } };
        Assert.Equal("not_reachable",
            Assert.Throws<FirmwareSettingException>(() => FirmwareSettings.Set(vars, Opt("Net@2"), 1)).Code);
    }

    [Fact]
    public void RefusesAMissingVariableAndAnotherBuildsSize()
    {
        var vars = new Recorded();
        Assert.Null(FirmwareSettings.Get(vars, Opt("BootStyle")));
        Assert.Equal("variable_missing",
            Assert.Throws<FirmwareSettingException>(() => FirmwareSettings.Set(vars, Opt("BootStyle"), 1)).Code);
        vars.Store["BootStyle"] = ([0, 0], 7);
        Assert.Equal("description_mismatch",
            Assert.Throws<FirmwareSettingException>(() => FirmwareSettings.Get(vars, Opt("BootStyle"))).Code);
    }
}
