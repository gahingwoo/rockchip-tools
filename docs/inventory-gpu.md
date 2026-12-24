# Inventory: GPU driver (maliwddm) settings

Sources: `work-2026-12-22/rel090/gpu-features.md` (dated 2026-12-24) and the driver source gahingwoo/wddm-mali at `origin/next-fixes` = f9dd0b0f770c (driver 3.13.28.844).

- Unless stated, each setting is a DWORD in the display adapter's `Device Parameters` key and takes effect after a restart. Only `WddmProbe` is in `Services\maliwddm\Parameters`.
- "Needs restart" follows `docs/dev/SETTINGS.md` in the driver source: display, GPU clock and Mali-G610 values are read at adapter start (device); user-mode driver values are read at each adapter query, so new processes see the change (app); video decode values need a full restart (reboot); the service key is read once per boot (reboot). The Chinese document only says "after restart". Per-row exceptions in SETTINGS.md ("unless noted") were not checked.
- Key paths (SETTINGS.md): `HKLM\SYSTEM\CurrentControlSet\Enum\ACPI\RKCP7402\0\Device Parameters` (RK3576), `RKCP6402` on the RK3566, `RKCP7410` on the RK3588; service key `HKLM\SYSTEM\CurrentControlSet\Services\maliwddm\Parameters`. Deleting a value returns it to the default. Example: `reg add "<key>" /v HdmiHpd /t REG_DWORD /d 3 /f`.
- "Needs administrator": the source does not say; "yes" is assumed because both keys are under HKLM.
- Chips: 3566 = 1M; 3576 = 3M, CM5-IO, ROCK 4D; 3588 = 4M.
- "PASS" in the source refers to the version tested then, not to the current package. "Next package" = not in package 1.35.13.373, first in f9dd0b0.
- Settings marked "turns off" are on by default; the rest are off by default.

| Function | Today's command or registry value (value name, data, key kind) | Needs administrator | Needs restart (none / app / device / reboot) | Risk (low / medium / high, few words) | Boards | Page (Display, Graphics, Video and AI, Diagnostics) | First version (yes / no / experimental) |
|---|---|---|---|---|---|---|---|
| HDMI hot plug, resolution and refresh change (both HDMI ports) | `HdmiHpd` = 0 turns off (default on); DWORD, Device Parameters | yes | device | medium, display may not follow plug events | 3588 (4M) | Display | yes |
| HDMI picture when plugged in after boot | `Rk3588LateHdmi` = 0 turns off (default on); DWORD, Device Parameters | yes | device | medium, no board record | 3588 (4M) | Display | experimental |
| Small panel + HDMI extend (Win+P) | `HdmiExtend` = 0 turns off (default on); DWORD, Device Parameters | yes | device | medium, one screen lost when off | 3588 (4M) | Display | yes |
| Small panel + HDMI + USB-C, three screens | `UsbcDp` = 1 plus `HdmiExtend` = 1 (default off); DWORD, Device Parameters | yes | device | medium, no board record, next package | 3576 (3M, CM5-IO, ROCK 4D) | Display | experimental |
| USB-C display (second, third screen) | `UsbcDp` = 1, or 2 for hot plug (default off); DWORD, Device Parameters | yes | device | low, 4M PASS | 3588 (4M) | Display | experimental |
| Four screens | `Displays4` = 1 (default off); DWORD, Device Parameters | yes | device | high, needs four-screen firmware | 3588 (4M) | Display | no |
| Duplicate screens (Win+P) | `HdmiDuplicate` = 1 (default off); DWORD, Device Parameters | yes | device | medium, known bug: rotation ignored while duplicating | 3588 (4M) | Display | no |
| Duplicate screens (Win+P) | `HdmiDuplicate` = 1 plus `HdmiExtend` = 1 plus `HdmiHpd` = 3 (default off); DWORD, Device Parameters | yes | device | medium, no board record, next package | 3576 (3M, CM5-IO, ROCK 4D) | Display | experimental |
| Drop signal when screen turns off so the monitor can sleep | `DisplayOffSignal` = 1 (default off); DWORD, Device Parameters | yes | device | medium, no board record | 3576, 3588 | Display | experimental |
| HDMI 10 bit output | `Hdmi10Bit` = 1 (default off); DWORD, Device Parameters | yes | device | medium, no board record, needs 10 bit monitor | 3576, 3588 | Display | experimental |
| Hardware mouse pointer | `HwCursor` = 1 (default off); DWORD, Device Parameters | yes | device | medium, ran on 4M without errors, look not checked | 3576, 3588 | Display | experimental |
| Night light and colour calibration in hardware | `VopGamma` = 1 (default off); DWORD, Device Parameters | yes | device | medium, ran on 4M without errors, colours not checked | 3576, 3588 | Display | experimental |
| Monitor brightness (DDC/CI) | `DdcCi` = 1 (default off); DWORD, Device Parameters | yes | device | low, no board record, needs DDC monitor | 3576, 3588 | Display | experimental |
| Tell the audio driver whether a monitor is present | `HdmiAudioJack` = 1 (display adapter Device Parameters) plus `HdmiJack` = 1 on the audio driver (key ?); DWORD | yes | device | high, audio side callback has a blue screen bug | 3576, 3588 | Display | no |
| Scan out compressed frames directly (AFBC) | `AfbcScanOut` = 1 (once only) or 2 (default off); DWORD, Device Parameters | yes | device | medium, tested on 4M, no long run | 3588 (4M) | Display | experimental |
| Driver drives HDMI itself | `Rk356xDisplay` = 0 turns off (default on); DWORD, Device Parameters | yes | device | medium, on 1M with older versions only | 3566 (1M) | Display | experimental |
| Direct scan out without copy | `Rk356xIommu` = 1 (default off); DWORD, Device Parameters | yes | device | high, old approach failed on 12-12, no board record | 3566 (1M) | Display | experimental |
| Display interrupt instead of timer | `Rk356xVopIrq` = 1 (default off); DWORD, Device Parameters | yes | device | medium, no board record | 3566 (1M) | Display | experimental |
| Direct3D 11 fixes; browser GPU process gets feature level 11_0 | `UmdD3D11Fixes` = 0 turns off, `UmdCompute` included (default on RK3588: mask 111); DWORD, Device Parameters | yes | app | medium, quick test PASS, 11_0 not tested on its own | 3588 (4M) | Graphics | yes |
| One hung program restarts only itself, not the GPU | `CsfIsolate` = 0 turns off (default on); DWORD, Device Parameters | yes | device | medium, off means a hang affects all programs | 3588 (4M) | Graphics | yes |
| Desktop priority | `G610Csg` = 1 (default); 0 turns off; DWORD, Device Parameters | yes | device | low, 4M PASS | 3588 (4M) | Graphics | yes |
| Desktop on its own GPU node | `G610Csg` = 3 (default is 1); DWORD, Device Parameters | yes | device | low, 4M PASS, FurMark 6 % lower | 3588 (4M) | Graphics | experimental |
| GPU frequency scaling, up to 750 MHz | `GpuDvfs` = 0 turns off (default on); DWORD, Device Parameters | yes | device | medium, PASS was on preset 0, default preset 2 untested | 3588 (4M) | Graphics | yes |
| GPU frequency scaling | `GpuDvfs` = 1 (default off); DWORD, Device Parameters | yes | device | medium, no board record | 3576 (3M, CM5-IO, ROCK 4D) | Graphics | experimental |
| OpenCL | `OpenCL` = 0 turns off (default on); DWORD, Device Parameters | yes | ? | low, ran on 4M, docs call it unfinished | 3588 (4M) | Graphics | experimental |
| Separate GPU memory per program | `G610ProcessAs` = 1 (default off); DWORD, Device Parameters | yes | device | medium, no board record | 3588 (4M) | Graphics | experimental |
| Separate GPU memory per program | `G52ProcessAs` = 1 (default off); DWORD, Device Parameters | yes | device | medium, no board record, next package | 3566, 3576 | Graphics | experimental |
| OpenGL present without waiting for the frame | `UmdGlPresent` = 1 (default off); DWORD, Device Parameters | yes | app | medium, no board record | 3588 (4M) | Graphics | experimental |
| OpenGL present without waiting for the frame | `UmdGlPresent` = 1 (default off); DWORD, Device Parameters | yes | app | medium, no board record, next package | 3566, 3576 | Graphics | experimental |
| GPU timing (OpenGL and D3D11 timestamp queries) | `GpuTimestamps` = 1 (default off); DWORD, Device Parameters | yes | device | low, no board record, next package | 3566, 3576 | Graphics | experimental |
| Vulkan | `G610Vulkan` = 1 (default off); DWORD, Device Parameters | yes | device | medium, no board record found | 3588 (4M) | Graphics | experimental |
| Vulkan presents by flip | environment variable `MALI_VK_PRESENT=flip`, read per program (scope user or system: ?) | ? | app | medium, no board record | 3576, 3588 | Graphics | experimental |
| WDDM 2.4, Task Manager shows GPU temperature | `WddmProbe` = 0x2400; DWORD, `Services\maliwddm\Parameters` | yes | reboot | medium, no board record, next package, Windows 26100 or later | 3588 (4M) | Graphics | no |
| Browser GPU flag script | no script in the wddm-mali source; its docs only name the browser switch `--disable-direct-composition` (docs/dev/CHROMIUM-VIDEO.md) | ? | ? | ? | ? | Graphics | no |
| Hardware video decode H.264, HEVC, VP9, AV1 | `UmdVideo` = 0 turns off (default on); DWORD, Device Parameters | yes | reboot | low, 4M PASS, off means software decode | 3588 (4M) | Video and AI | yes |
| AV1 hardware decode only | `UmdVideoAv1` = 0 turns off (default on); DWORD, Device Parameters | yes | reboot | low, 4M PASS | 3588 (4M) | Video and AI | yes |
| Queued (asynchronous) decode | `UmdVideoAsync` = 0 turns off (default on); DWORD, Device Parameters | yes | reboot | low, tested with decode | 3588 (4M) | Video and AI | yes |
| 10 bit video | `UmdVideo10Bit` = 1 (default off); DWORD, Device Parameters | yes | reboot | low, 4M PASS (HEVC, AV1) | 3588 (4M) | Video and AI | experimental |
| 10 bit video | `UmdVideo10Bit` = 1 (default off); DWORD, Device Parameters | yes | reboot | medium, no board record, next package | 3576 (3M, CM5-IO, ROCK 4D) | Video and AI | experimental |
| Video processor (scale, rotate, blend) | `UmdVideoProcessor` = 1 (default off); DWORD, Device Parameters | yes | reboot | medium, no board record | 3566, 3576, 3588 | Video and AI | experimental |
| Record hitches around long dwm waits | `HitchMs` = 5 to 5000 (ms), 0 off (default); read with `m5test hitch`; DWORD, Device Parameters | yes | device | low, debug tool | ? | Diagnostics | no |
| Record the step where the driver died | `LastStep`, `CrashStep`: values the driver writes, read only; listed in the service key section of SETTINGS.md | yes | none | low, debug tool | ? | Diagnostics | no |
| Control trace flush to disk | `TraceFlush` = 0 (Windows decides), 1 (default, one flush per batch), 2 (every value, only to compare); DWORD, Device Parameters | yes | device | low, debug tool | ? | Diagnostics | no |
| Record OpenGL frame times | create directory `C:\mali\glstats`; each OpenGL program writes present times into it every 5 s | ? | app | low, debug tool | ? | Diagnostics | no |

## Reasons for "no"

- `Displays4`: needs four-screen firmware; no board record.
- `HdmiDuplicate` on 3588: known bug, rotation does not work while duplicating.
- `HdmiAudioJack` / `HdmiJack`: marked "do not test yet"; the audio side callback has a blue screen bug to fix first.
- `WddmProbe`: debug and test switch; no board record; needs Windows 26100 or later.
- `HitchMs`, `LastStep`, `CrashStep`, `TraceFlush`, `glstats`: debug tools, off by default (LastStep and CrashStep always record).
- Browser GPU flag script: not present in the wddm-mali source at this ref, so nothing to offer from this inventory.

## Features with no switch (cannot be offered)

- Event queries answer "done" only when the GPU has finished (all chips, patch 0178; CI only).
- GPU reset is retried on failure (3566, 3576; no board record).
- No fallback to WDDM 1.3 because of driver install (all chips; 4M PASS). Check value: `WddmVersion` should read 8192.

## Read-only values named in the source document

`WddmVersion`, `CsfMmuFaults` (4M), `Wd_GpuLosses`: counters to read, not settings. Candidates for the Diagnostics page; key location is "?".

## Check against the driver source

- Every value name in the document was found by `git grep -w` at f9dd0b0: all 37 setting names, plus `glstats`, `MALI_VK_PRESENT`, `WddmVersion`, `CsfMmuFaults`, `Wd_GpuLosses`. None missing.
- `drivers/maliwddm/maliwddm.inf` writes no user-facing setting. Its AddReg lines only register driver files (`UserModeDriverName`, `OpenGLDriverName`, `VulkanDriverName`, `OpenCLDriverName`, `InstalledDisplayDrivers`, `OpenGLVersion`, `OpenGLFlags` and their Wow variants). So the INF has nothing the document lacks.
- `HdmiJack` appears in the wddm-mali source only as a reference to the audio driver (csaudiork3x in woa-rockchip); its key was not looked up.
- The INF also sets `HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers\Scheduler` `EnablePreemption` = 0 (per SETTINGS.md; not a user setting).
- Not checked: per-name defaults and accepted data in the C source (only SETTINGS.md was read, partly).

## Settings in the source (docs/dev/SETTINGS.md) that the document lacks

Not classified here; meaning and safety of each is "?" until SETTINGS.md is read row by row. All default to "no" for the first version.

- Display: `DisplayOffHoldMs`, `Displays4MaxMHz`, `HdmiDefault60`, `HdmiDiag`, `HdmiExclusive`, `HdmiHpdDebounceMs`, `HdmiHpdPollMs`, `HdmiHpdSource`, `HdmiMaxPixels`, `HdmiScrambling`, `PanelEdid`, `Rk3588HdmiPort`, `RotateFlips`, `ScaledModes`, `VsyncTimer`, `Rk356xIommuGuard`.
- GPU clock and scheduling: `GpuClk`, `GpuClkHigh`, `GpuClkR88`, `GpuClkRestoreHoldSec`, `GpuDvfsPreset`, `GpuRailUv`, `GpuMmuPtSegment`, `IgnorePmu`, `PerfData`, `PerfTemp`, `PollMs`, `PreemptAnswer`, `TimeSlice`, `OpenCLSliceMs`, `CsfGpu`, `CsfHangTest`, `CsfWorkerPrio`, `PagingMarker`.
- User-mode driver and video: `UmdAv1Synth`, `UmdCompute`, `UmdCopyBatch`, `UmdCopyOnGpu`, `UmdDdi`, `UmdDxgi12`, `UmdFeatureLevel`, `UmdMergeSubmit`, `UmdMsaa`, `UmdReadbackOneCopy`, `UmdRedirect`, `UmdReportFL11`, `UmdVideoCodecs`, `UmdVideoKmd`, `UmdVideoZeroCopy`, `UmdVp9Mpp`.
- Service key: `WddmProbeKeep`, `Wddm2AcquireHandle`, `Wddm2Budget`, `Wddm2LocalBudget`, `Wddm2PowerDdis`, `Wddm2RotOffset`, `Wddm2Shape`, `ProbeJournalMax`, `ProbeUart`, `ProbeUartBase`, `ProbeWatchdog`, plus read-only `CrashSteps`, `CrashStepThreads0`, `CrashStepWddm`.
- Environment: `MALI_WGL_PRESENT` (per-process override of `UmdGlPresent`: `async` or `map`), `MALIKM_OPENCL=0` (OpenCL off for one program), and CI or debug variables `D3D10UMD_*`, `MALIKM_FAKE*`, `MALIKM_TRACE`.
- Group placement above is by name, not verified against the SETTINGS.md sections.
