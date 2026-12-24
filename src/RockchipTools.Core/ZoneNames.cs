// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core;

// What the thermal zones of our firmware measure, one per sensor of the chip.
// The same table as in rk-monitor; the RK3566's from quartz64_uefi (Tsadc.asl).
public static class ZoneNames
{
    private static readonly Dictionary<string, string> Table = new(StringComparer.OrdinalIgnoreCase)
    {
        ["RK3566 TCPU"] = "cpu",
        ["RK3566 TGPU"] = "gpu",
        ["RK3576 TZ00"] = "soc_center",
        ["RK3576 TZ01"] = "big",
        ["RK3576 TZ02"] = "little",
        ["RK3588 TZ00"] = "soc_top",
        ["RK3588 TZ01"] = "big01",
        ["RK3588 TZ02"] = "big23",
        ["RK3588 TZ03"] = "little",
        ["RK3588 TZ04"] = "soc_center",
        ["RK3588 TZ05"] = "gpu",
        ["RK3588 TZ06"] = "npu",
    };

    public static IReadOnlyCollection<string> Places { get; } = Table.Values.Distinct().ToList();

    // Null for a zone we do not know: it is shown by its own name.
    public static string? PlaceOf(string? soc, string zone) => Table.GetValueOrDefault(soc + " " + zone);
}
