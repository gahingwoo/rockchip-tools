# settings.json

The list of driver settings Rockchip Tools shows. The backend reads it as is; `tools/check_settings.py` checks it.

```
python3 tools/check_settings.py data/settings.json [--wddm-mali DIR] [--woa DIR]
```

## Fields

| Field | Meaning |
|---|---|
| `id` | `area.name`, lowercase, unique |
| `page` | overview, display, graphics, audio, cooling, network, video_ai, boot, update, diagnostics |
| `driver` | service name |
| `registry` | `location` (device_parameters, service_parameters, hklm), `path` (hklm only: subkey under HKLM), `value`, `type` (dword) |
| `type` | bool, enum (both with `values`), int (with `min`, `max`) |
| `chips` | subset of rk3566, rk3576, rk3588 |
| `defaults` | per chip and Windows build range (`max_build` null = no upper end); each chip covered exactly once for every build |
| `restart` | none, app, device, reboot |
| `experimental` | true if the feature has not run on a board |
| `in_force` | optional: what the driver says it runs with. `value`: a DWORD below `Device Parameters\\maliwddm`; `map`: pairs of its number and the setting's |
| `not_with` | optional: the setting is not shown while the DWORD `value` below `Device Parameters\\maliwddm` is `is`, because the driver then does not read it. `D4_Setting` 1: four displays at once (`Displays4`, the default on the TaishanPi 4M) |
| `title`, `description` | `en` and `zh` (Simplified Chinese) |
| `source` | `repo` (wddm-mali, woa-rockchip), `file`, `symbol`: where the checker finds the name and default |

## Sources

wddm-mali `next-fixes` (f9dd0b0). Defaults come from `MwSetting(A, L"Name", default)` in the driver sources; the INF sets none of these values. All are read at driver start, hence `restart: reboot`.

Name only (default is not a plain number in the source): `HdmiExtend` (1 on RK3566 and RK3588, else 0), `Hdmi10Bit` (`MW_DEEP_OFF`, which is 0).

## Left out

| Setting | Why |
|---|---|
| HitchMs, LastStep, CrashStep, TraceFlush, glstats, WddmProbe | test and debug tools |
| HdmiAudioJack, HdmiJack | marked do not test yet (blue screen in the audio callback) |
| HdmiDuplicate | known bug: rotation has no effect while duplicating |
| Displays4 | needs special firmware |
| HdmiHpd | default is not a plain value (unset state), meaning of 1 to 3 not confirmed |
| GpuDvfs | values are presets whose meaning differs per chip; RK3588 default preset not tested |
| G610Csg, CsfIsolate, G610ProcessAs, G52ProcessAs, AfbcScanOut, UmdGlPresent, GpuTimestamps, UmdVideoAsync, UmdD3D11Fixes | internal tuning, nothing a user gains by switching |
| OpenCL | name not found as a driver setting in the sources read |
| Rk356xDisplay, Rk356xIommu, Rk356xVopIrq | turning them wrong can leave RK3566 without a picture |
| HdmiExtend, UsbcDp, UmdVideo10Bit on RK3576 | never run on a board, and need combinations of several values |
| MALI_VK_PRESENT | environment variable, not a registry value |
