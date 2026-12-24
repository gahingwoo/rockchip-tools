// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Firmware;

public sealed record StatusText(string English, string Chinese);

// What the firmware says about the last update try, in plain words.
// The numbers are the UEFI LastAttemptStatus values.
public static class LastAttemptText
{
    private static readonly StatusText[] Table =
    [
        new("The firmware update worked.",
            "固件更新成功。"),
        new("The firmware update did not work. Restart and try again.",
            "固件更新失败。请重启后再试一次。"),
        new("The board had too little free memory or storage for the update. Restart and try again.",
            "更新时内存或存储空间不足。请重启后再试一次。"),
        new("This firmware is older than the board allows. Download the newest version.",
            "这个固件版本太旧，开发板不接受。请下载最新版本。"),
        new("The firmware file is damaged or is not for this board. Download it again.",
            "固件文件损坏或不适用于这块开发板。请重新下载。"),
        new("The board did not accept the signature of the firmware. Download it again from the official release.",
            "开发板不接受这个固件的签名。请从官方发布页重新下载。"),
        new("The power supply was not good enough for the update. Use a stronger power supply and try again.",
            "供电不足，无法更新。请换用更可靠的电源后再试。"),
        new("The battery was too low for the update. Charge it and try again.",
            "电池电量太低，无法更新。请充电后再试。"),
        new("Another part must be updated first. Install all other updates, then try again.",
            "需要先更新其他组件。请先安装其他更新，然后再试。"),
    ];

    private static readonly StatusText Unknown = new(
        "The firmware update did not work (code {0}). Collect the logs and report the problem.",
        "固件更新失败（代码 {0}）。请收集日志并反馈问题。");

    public static bool IsSuccess(uint status) => status == 0;

    public static StatusText For(uint status) =>
        status < Table.Length
            ? Table[status]
            : new StatusText(
                string.Format(Unknown.English, status),
                string.Format(Unknown.Chinese, status));

    // Null when the board has no ESRT entry for its firmware.
    public static StatusText? For(BoardIdentity board)
    {
        var entry = BoardTable.FirmwareEntry(board);
        return entry is null ? null : For(entry.LastAttemptStatus);
    }
}
