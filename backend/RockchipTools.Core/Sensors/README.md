<!--
SPDX-License-Identifier: GPL-2.0-only

Where today's monitor gets its values on Windows. Read from
gahingwoo/woa-rockchip, branch next-hunt:
tools/rk-monitor/rkmon.c (header comment), tools/rk-monitor/README.md,
tools/regress/regress.ps1 (lines 404, 630-636).
Everything is a performance counter read through PDH. No IOCTL, no Wd_*
registry value.

| value | source | unit as read | file |
|---|---|---|---|
| temperature, one per thermal zone | `\Thermal Zone Information(*)\High Precision Temperature` | tenths of a kelvin | tools/rk-monitor/rkmon.c |
| (not used) | WMI `MSAcpi_ThermalZoneTemperature`: a stale cache on these boards | | tools/rk-monitor/rkmon.c, tools/regress/regress.ps1 |
| CPU clock now | `\Processor Information(*)\Processor Frequency` | MHz | tools/rk-monitor/rkmon.c |
| CPU nominal clock | registry `~MHz` under `CentralProcessor\N` | MHz | tools/regress/regress.ps1 |
| CPU load | `\Processor(*)\% Processor Time` | % | tools/rk-monitor/rkmon.c |
| GPU load | `\GPU Engine(*)\Utilization Percentage`, Mali adapter only (LUID from DXGI) | % | tools/rk-monitor/rkmon.c |
| GPU temperature, clock, busy | `\RK3576 GPU(*)\Temperature (C)`, `Clock (MHz)`, `% busy` from maliwddm (same set name on RK3588); clock 0 means not known | C, MHz, % | tools/rk-monitor/README.md |
| NPU load | `\RK3576 NPU(*)\% Busy Time` from rknpu.sys; rknpumcdm has no set | % | tools/rk-monitor/README.md |
| fan rpm, fan percent | NOT FOUND in rk-monitor or tools/ | | |
| power, voltage | NOT FOUND | | |
-->

# Sensors

`rktools sensors [--watch <ms>]`, contract version 1.

- `SensorService.ReadOnce()` + `SensorJson.SerializeOnce()`: one line.
- `SensorService.WatchLines(ms, token)`: `start`, one `sample` per interval, `end`.
  The interval is clamped to 250..60000 ms. Cancellation ends the stream.
- A source that throws, or returns NaN, becomes `"status":"unavailable"` with `"value":null`.

Lines:

```
{"schema":1,"ok":true,"data":{"time":"2026-12-24T04:30:00.000Z","sensors":[{"id":"cpu.temp","kind":"temperature","unit":"C","value":47.5,"status":"ok","label":{"en":"CPU temperature","zh":"CPU 温度"}}]}}
{"schema":1,"event":"start","ok":true,"data":{"interval_ms":1000,"sensors":["cpu.temp"]}}
{"schema":1,"event":"sample","ok":true,"data":{...}}
{"schema":1,"event":"end","ok":true}
```

## Real sources

None is implemented yet. Only `FakeSensorSource` exists.

NotImplemented:

- `ThermalZoneCounterSource` (PDH, tenths of a kelvin to C)
- `CpuFrequencyCounterSource` (PDH)
- `CpuLoadCounterSource` (PDH)
- `GpuCounterSource` (`\RK3576 GPU` set, needs maliwddm)
- `NpuCounterSource` (`\RK3576 NPU` set, needs rknpu.sys)
- `FanSource` (no source known; the fan is driven by firmware)
- `PowerSource`, `VoltageSource` (no source known)

PDH needs P/Invoke (pdh.dll) or the System.Diagnostics.PerformanceCounter
package. Put them in a Windows-only class with `[SupportedOSPlatform("windows")]`.
