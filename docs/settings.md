<!-- SPDX-License-Identifier: GPL-2.0-only -->
# Hardware settings

Setting ids shown on the Hardware page, and the registry value behind each.
Taken from woa-rk3576 at 71353c5 in a short pass: check each row against
the driver before `settings set` is allowed to write it. All values are
REG_DWORD, kind `bool` (0 or 1). No `enum` setting was found yet.

`DP` = `HKLM\SYSTEM\CurrentControlSet\Enum\ACPI\<hid>\<n>\Device Parameters`.

| Id | Registry key | Value | Default | Restart | Checked |
| --- | --- | --- | --- | --- | --- |
| `monitor_widget` | `HKLM\SOFTWARE\RK3576\Monitor` | `Widget` | 1 | no | yes (offline-install.cmd) |
| `npu_user_access` | DP of the NPU device | `UserAccess` | 1 | yes | value yes (rk3576-setup.ps1), hid not checked |
| `touch_invert_x` | DP of `RKCP5406` | `InvertX` | 0 | yes | name from the driver README only |
| `touch_invert_y` | DP of `RKCP5406` | `InvertY` | 0 | yes | name from the driver README only |
| `touch_swap_xy` | DP of `RKCP5406` | `SwapXY` | 0 | yes | name from the driver README only |
| `usbc_pd_disable` | `HKLM\SYSTEM\CurrentControlSet\Services\rkusbcpd\Parameters` | `Disable` | 0 | yes | name from the driver README only |
| `sd_crash_dump` | `HKLM\SYSTEM\CurrentControlSet\Services\dwcsdhc\Parameters` | `CrashDump` | 0 | yes | name from the driver README only |

Not yet listed (seen, need a decision): `PwmInverted` (backlight, `RKCP3006`),
`Brightness`, the Wi-Fi `W3*` values, `DownloadBaud` (Bluetooth), video
encoder `UserAccess` (1 or 2), fan mode and default GPU (firmware setup
variables, not registry values at this commit as far as this pass saw).

Names and sentences: `src/RockchipTools.App/Strings/<lang>/Hardware.resw`,
keys `<id>.Name` and `<id>.Sentence`. An id without them shows as its id.
