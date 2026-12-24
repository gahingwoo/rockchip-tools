<!-- SPDX-License-Identifier: GPL-2.0-only -->
# Inventory: what users can do today

Sources: woa-rockchip next-hunt 71353c5, fw-self-update 283d837, shrink-for-armbian 210d8e3; wddm-mali next-fixes f9dd0b0. "?" means not confirmed in the sources.

# Part 1: scripts and drivers (woa-rockchip)

## Inventory: what a user can do today (woa-rockchip scripts and tools)

Sources, read only:

- `gahingwoo/woa-rockchip`, ref `origin/next-hunt` = `71353c5` (main source)
- ref `origin/fw-self-update` = `283d837` (firmware update from Windows)
- ref `origin/shrink-for-armbian` = `210d8e3` (make room for Armbian)

Boards: 1M = TaishanPi 1M (RK3566); 3M = TaishanPi 3M, CM5-IO, ROCK 4D (RK3576); 4M = TaishanPi 4M (RK3588).
"?" = not confirmed in the sources. The GPU driver (maliwddm) registry settings are not covered here.
"Needs restart": none / app / device / reboot.

### Overview and monitoring (rk-monitor)

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Tray icon with the hottest temperature; popup with CPU use and clock per cluster, thermal zones, GPU use, memory, clock, throttling, NPU load per core | `rk-monitor.exe` (tray click or Ctrl+Alt+R); data from PDH counters `\Processor(*)`, `\Thermal Zone Information(*)\High Precision Temperature`, `\GPU Engine(*)`, `\GPU Adapter Memory(*)`, `\RK3576 GPU(*)`, `\RK3576 NPU(*)` | no | none | low, read only | RK3576 and RK3588 named; 1M ? | Overview | yes |
| Compact view (desktop widget): on the desktop, always on top, or only when opened; click-through | tray menu; `HKCU\Software\RK3576\Monitor`: `WidgetPlace` (0 desktop, 1 on top, 2 when opened), `CompactView`, `WidgetClickThrough`, `WidgetX`, `WidgetY`, `PopupX`, `PopupY`; machine default `HKLM\Software\RK3576\Monitor` `Widget` = 1 | no (HKLM default: yes) | none | low | as above | Overview | yes |
| Start the monitor with Windows | tray menu "Start with Windows" (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`); the installer uses the task `\Rockchip Tools\Rockchip Monitor` for all users | no (task: yes) | none | low | as above | Overview | yes |
| One sample as text (for a report) | `rk-monitor.exe --once > file.txt` | no | none | low, read only | as above | Diagnostics | yes |
| Log of widget placement decisions | `HKCU\Software\RK3576\Monitor` `DiagLog` = 1, log in `%LOCALAPPDATA%\rk-monitor\rk-monitor.log` | no | app ? | low | as above | Diagnostics | no |
| Register GPU and NPU performance counters again after a driver update | task `\Rockchip Tools\Performance counters` (SYSTEM, 30 s after every start); by hand `setup\rk3576-counters.cmd` (`/check` only looks), `maliwddm-counters.cmd install`, `npu\rknpu-perfcounters.ps1` | yes | none (rk-monitor looks again every 30 s) | low | RK3576, RK3588 | Diagnostics | yes |

### Display

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Resolution, refresh rate, orientation | Windows Settings, System, Display (no script) | no | none | low | all | Display | yes |
| Brightness of the DSI screen | 3M, 4M: slider in Windows Settings. 1M 3.1 inch screen: `powershell -ExecutionPolicy Bypass -File C:\woa-tools\brightness.ps1 -Percent 40` (gp7101 driver, `ACPI\RKCP7101`; without `-Percent` it prints the level; 0 = backlight off; kept across starts) | 1M script: yes | none | low | 1M (script); 3M, 4M (slider) | Display | yes |
| Let the desktop move to HDMI while the DSI screen is connected | `reg add "HKLM\SYSTEM\CurrentControlSet\Enum\ACPI\RKCP7402\0\Device Parameters" /v HdmiHpd /t REG_DWORD /d 3 /f` | yes | reboot | medium, changes which screen shows the desktop | TaishanPi 3M | Display | yes ? |
| USB-C monitor (DisplayPort adapter) | `reg add "HKLM\SYSTEM\CurrentControlSet\Enum\ACPI\RKCP7410\0\Device Parameters" /v UsbcDp /t REG_DWORD /d 1 /f` (1 = adapter in before power-on; 2 = any time, needs firmware newer than v1.1-tspi4m.1); driver package 0.9.0 | yes | reboot | medium, off by default; USB 3 devices on that port may stop working; two displays at most | 4M | Display | no |
| Win+P modes (PC screen only, Extend, Second screen only) | Windows itself; "Duplicate" is a maliwddm setting (not covered here) | no | none | low | 4M | Display | yes |

### Graphics (not the maliwddm registry settings)

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Take the old browser switch `--disable-direct-composition` out of Edge, Chrome, WebView2 (shortcuts, open commands, Run values, policies, `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS`) | `setup\rk3576-browser-gpu.ps1 -Action Install` (also `Uninstall`); run by `install.cmd` of the tools bundle. It only removes, never adds. Also removes task `\RK3576\Browser GPU` and `HKLM\SOFTWARE\RK3576\BrowserGpu` | yes | app (browser) ? | low, cleanup only | RK3576 (3M, CM5-IO named) | Graphics | yes (automatic, no switch needed) |
| Check that the Mali driver is in use | Device Manager, Display adapters shows "Mali"; rk-monitor says "Mali driver not installed" | no | none | low | all | Graphics | yes |
| Switch the graphics driver off and on (rescue for a white page or black screen) | `pnputil /disable-device "ACPI\RKCP7402\0"` and `pnputil /enable-device "ACPI\RKCP7402\0"`; from Armbian: `sudo bash windows-gpu-off.sh` (`tools/armbian`) | yes | reboot (if asked) | medium, the picture gets slow; rescue only | CM5-IO, 3M, ROCK 4D (`RKCP7402`) | Graphics | no |

### Audio

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Choose the output (HDMI, headphone jack, speaker, Bluetooth) | taskbar sound menu (no script) | no | none | low | HDMI: all but 1M; jack: 3M, 4M, ROCK 4D; speaker: 1M; Bluetooth headphones: 4M | Audio | yes |
| Switch to headphones automatically when plugged in, back when unplugged | rk-monitor tray menu (auto-switch to headphones), on by default; `HKCU\Software\RK3576\Monitor` `AutoSwitchHeadphones` (1/0), `AutoSwitchPrevious` (kept by the program); uses the undocumented `IPolicyConfig`; only on Windows builds 10240 to 26999 | no | none | low; turns itself off for the session on a fault | TaishanPi 3M (jack detect); CM5-IO and ROCK 4D have no jack detect line; 4M ? | Audio | yes |
| Allow the auto-switch on other Windows builds | `AutoSwitchAnyBuild` = 1 (same key ?) | no | app ? | medium, undocumented interface | as above | Audio | no |
| Jack detection driver switches | es8323 device key: `JackDetect` = 0 (off), `HpDetInvert` = 1, `JackAmpGate` = 0; read at driver start; status values `JackConnected`, `JackEdges` and others | yes | device | medium, can mute the jack | 3M | Audio | no |

### Cooling

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| See temperatures and throttling | rk-monitor (see Overview) | no | none | low | RK3576, RK3588 | Cooling | yes |
| Fan mode | nothing found in the woa-rockchip scripts; see "Not found" | ? | ? | ? | ? | Cooling | ? |
| Lower the CPU clock against heat | firmware setup only: *CPU Clock* 1416 MHz | n/a | reboot | low | 1M | Cooling | no (firmware setup, not settable from Windows per the docs) |

### Network (Wi-Fi, Bluetooth, mobile data)

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Turn SDIO Wi-Fi on | firmware setup, *ACPI / Device Tree*, *SDIO Wi-Fi (experimental)* = Enabled (off by default); then run the driver package once with a network cable (downloads the radio firmware); restart | n/a (firmware setup) | reboot | medium, experimental | CM5-IO, 3M | Network | no (not settable from Windows in the sources) |
| Download Wi-Fi radio firmware | `drivers\net\bcmwlsdio\install-firmware.ps1` (`-Source armbian` default or `rpi`, `-Chip 43752` and others; finds the module of the running board by itself); `drivers\net\rtw8852be\install-firmware.ps1`; called by `install.cmd /online` | yes | reboot | low, needs internet | CM5-IO, 3M, 1M (Broadcom); 4M with RTL8852BE card | Network | yes |
| Download Bluetooth firmware | `drivers\bluetooth\bcm4345bt\install-firmware.ps1`, `drivers\bluetooth\rtkbtusb\install-firmware.ps1`; called by `install.cmd /online` | yes | reboot | low, needs internet | 3M, CM5-IO, 1M (Broadcom); 4M (Realtek) | Network | yes |
| Keep Wi-Fi on while a network cable is in | `reg add HKLM\SOFTWARE\Policies\Microsoft\Windows\WcmSvc\GroupPolicy /v fMinimizeConnections /t REG_DWORD /d 0 /f` | yes | ? | low | all with Wi-Fi | Network | yes |
| EC20 mobile data module: read or set the USB network mode, connect | `tools\ec20\ec20-mode.ps1` `-Status` (default, changes nothing), `-Mode rndis` / `mbim` / `qmi`, `-Revert`, `-Connect` (RNDIS only, `-Pin`, `-Apn`). The mode is stored in the module. MBIM does not work on the tested module | ? | device ? | medium, changes a setting stored in the module | 3M ? | Network | no ? |
| Third-party EHCI driver for the top USB port | `tools\woa-deploy\ehci-3rdparty.ps1` | ? | ? | ? | 1M | Network | no |

### Video and AI

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Check hardware video decoding | `edge://gpu` or `chrome://gpu` ("Video Decode: Hardware accelerated"); mpv `--hwdec=d3d11va` | no | none | low, read only | CM5-IO, 3M, ROCK 4D, 4M; 1M has none | Video and AI | yes |
| Turn the video decoder on | firmware setup, *Video decoder (experimental)*, off by default; driver package 0.9.0 | n/a (firmware setup) | reboot | medium, experimental | 4M | Video and AI | no |
| Install the optional video encoder driver | firmware setup *Video encoder (experimental)* first; then `install.cmd /online tspi4m /optional` | yes | reboot | medium, experimental; "if Windows hangs with it, turn the firmware option off" | 4M | Video and AI | no |
| Video encoder on / off / remove | `powershell -ExecutionPolicy Bypass -File drivers\rkvenc\encoder.ps1 -On` / `-Off` / `-Remove`; no switch = show state, changes nothing; `-On -Store` also for Store apps | yes | ? | medium, experimental | 4M per the user page; the script also names the RK3576 device (`RKCP0510`) | Video and AI | no |
| Record with the encoder | `ffmpeg -i in.mp4 -c:v h264_mf -hw_encoding 1 -profile:v 100 -b:v 6M out.mp4`; `-c:v hevc_mf` for HEVC | no | none | low | 4M | Video and AI | no |
| NPU: chat with a language model | `charsiu pull`, `charsiu pull <name>`, `charsiu "question"`, `charsiu` (conversation), `charsiu run`, `charsiu serve` (used by Charsiu Desktop); models and config in `%LOCALAPPDATA%\charsiu` | no (after the next restart, see below) | none | low | CM5-IO, 3M, ROCK 4D; 4M work in progress; 1M none | Video and AI | yes |
| NPU: say what is missing | `charsiu doctor`; `charsiu --show` prints the NPU variables | no | none | low, read only | as above | Video and AI | yes |
| NPU: let ordinary users open the device | `Device Parameters\UserAccess` = 1 on `ACPI\RKCP3576` and `ACPI\RKCP3588` (set by the tools installer only where no value is set) | yes | reboot (read when the device starts) | medium on a machine with several users | RK3576, RK3588 | Video and AI | yes (done by the installer) |
| NPU driver test tool | `npu\rknputest.exe info`, `rknputest m6` | ? | none | low ? | RK3576, RK3588 | Video and AI | no |
| NPU on / off | firmware setup, *NPU (experimental)*, Enabled by default | n/a (firmware setup) | reboot | low | RK3576 | Video and AI | no |

### Boot

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Start once into Armbian / MaskROM / firmware setup from Windows | no script in woa-rockchip sets a UEFI variable for this; see "Not found". The 1M board page says "Change firmware settings in the firmware setup: Windows cannot save them" | ? | reboot | ? | ? | Boot | ? |
| Test signing on (needed by the drivers) | `bcdedit /set testsigning on` then restart; the installers turn it on; Secure Boot has to be off | yes | reboot | medium, lowers driver signature checks | all | Boot | yes (as a check) |
| Hibernation off (slow shutdown, blue screen at shutdown, NVMe) | `powercfg /h off` | yes | none | low | all; advised on 4M with NVMe | Boot | yes |
| RECOVERY key = power button: make it do nothing | `powercfg /setacvalueindex scheme_current sub_buttons pbuttonaction 0` then `powercfg /setactive scheme_current` (3 = shut down again) | yes | none | low | TaishanPi 3M | Boot | yes |
| Make room for Armbian next to Windows | `shrink-for-armbian.cmd -Check -SizeGB 16` (look only), `shrink-for-armbian.cmd -SizeGB 16` and type `YES`; options `-PreparePagefile`, `-MoveRecovery`; log in `C:\ProgramData\woa-shrink`; at least 8 GB, 16 recommended (ref `origin/shrink-for-armbian` only) | yes | reboot only for some messages (13, 14, 16) | high, changes partitions; the script compares before and after and takes changes back on failure | boards with Windows on eMMC ? | Boot | no (branch only) |
| Repair a Windows that does not start (INACCESSIBLE_BOOT_DEVICE) | from the WinPE stick: `E:\woa-deploy\add-drivers.cmd` | n/a (WinPE) | reboot | medium, "nothing is erased" | all | Boot | no (WinPE, outside Windows) |

### Update

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Install or update all drivers | `install.cmd /online <board>` then `shutdown /r /t 0`; `<board>` = `cm5io`, `tspi1m`, `tspi3m`, `tspi4m`, `rock4d`, `rk3588` (other RK3588 boards); needs a network cable for firmware downloads; checks itself two minutes after the restart | yes | reboot | medium, replaces drivers (a black screen after a GPU update is described) | all | Update | yes |
| Install optional drivers | `install.cmd /online tspi4m /optional` | yes | reboot | medium, experimental drivers | 4M | Update | no |
| Follow-up check after a driver install (marks a device again if the new driver did not bind) | `tools\rk3576-drivers\verify-bound.ps1`, run as SYSTEM by the task `rk3576-drivers-verify` two minutes after each start until it removes itself | automatic (SYSTEM) | reboot, if a driver needs one more | low | all ? | Update | yes (automatic) |
| Remove the drivers | `tools\rk3576-drivers\uninstall-online.ps1` (leaves test signing on) | yes ? | reboot ? | high, removes drivers of a running system | all ? | Update | no |
| Mark drivers for reinstall | `tools\rk3576-drivers\mark-reinstall.ps1`; `drivers\null\null-devices-reinstall.ps1` | ? | ? | ? | ? | Update | no |
| Download GPU firmware | `tools\rk3576-drivers\install-gpu-firmware.ps1` (called by the installer) | yes ? | reboot ? | low, needs internet | 4M ? | Update | yes (automatic) |
| Install or update the tools bundle (rk-monitor, charsiu) | `install.cmd` of `rockchip-tools-arm64-<version>.zip` (asks for administrator rights); `/quiet /nostart`; log `%ProgramData%\Rockchip Tools\setup.log`; installs to `%ProgramFiles%\Rockchip Tools` | yes | reboot (for NPU access by ordinary users) | low | RK3576, RK3588 | Update | yes |
| Remove the tools bundle | Settings, Apps, Rockchip Tools; or `uninstall.cmd` | yes | none ? | low, drivers are not touched | as above | Update | yes |
| Update the UEFI firmware from Windows | `rockchip-firmware-update.cmd` (double-click); `-Check` (look only), `-File x.img -Sums SHA256SUMS.txt`, `-Lang zh`; shows installed and new version and asks before writing; saves the old firmware in `C:\ProgramData\rockchip-firmware-update` (ref `origin/fw-self-update` only) | yes ? | reboot | high, one copy of the firmware: a power cut during the write (about a minute) leaves the board unable to start until rewritten from a PC; BitLocker needs the recovery key | 1M, 3M, 4M, CM5-IO; not ROCK 4D (SPI flash) | Update | no (branch only) ? |
| Go back to the old firmware | same tool with `-File old-firmware-....img -Sums old-firmware-....img.sha256` | yes ? | reboot | high, same as above | as above | Update | no |
| Fix the clock before installing ("not within its validity period") | `w32tm /resync /force` | yes | none | low | all | Update | yes |
| Windows 10 NVMe helper | `tools\rk3576-drivers\win10-nvme.cmd` (for a Windows that is not running, from WinPE) | n/a | reboot | ? | ROCK 4D ? | Update | no |

### Diagnostics

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Report data for an issue | by hand: board, `winver`, firmware version, driver package version; `VERSION.txt` in the tools folder | no | none | low | all | Diagnostics | yes |
| Collect logs from WinPE to the stick | `tools\woa-debug\collect.cmd <stick drive>` (writes only to `<stick>\woa-debug\out\`, touches no disk; started by `autounattend.xml`) | n/a (WinPE) | none | low | all | Diagnostics | no (WinPE tool) |
| Network, USB, power state debug scripts | `tools\woa-debug\net-debug.cmd`, `usb-debug.cmd`, `net-update.cmd`, `power-states.ps1` | ? | ? | ? | ? | Diagnostics | no |
| Regression run | `tools\regress\regress.ps1` with `boards\cm5io.json`, `rock4d.json`, `tspi3m.json` | ? | ? | low ? | CM5-IO, ROCK 4D, 3M | Diagnostics | no (test tool) |
| Boot time measurement | `tools\boot-measure\boot-measure.ps1` | ? | reboot ? | low ? | ? | Diagnostics | no (test tool) |
| 40-pin header examples | `tools\pin40\gpio-blink.ps1`, `tools\pin40\i2c-scan.ps1` | ? | none | medium, drives pins | ? | Diagnostics | no |
| Video decoder conformance, encoder tests, NVMe tests, other test tools | `tools\vdpu383test\*.ps1`, `tools\mftenctest\*`, `tools\rkvenctest`, `tools\nvme-test\*.ps1`, `tools\adctest`, `tools\serialtest`, `tools\eeprom`, `tools\pageverify`, `tools\wdthang` | ? | ? | ? | ? | Diagnostics | no (test tools) |
| Registry fixes shipped as files | `drivers\storage_fix\StorNvmeCoalescing.reg`, `drivers\whea_shutdown_fix\PowerSimulateHiberBugcheck.reg`, `drivers\net\dwc_eqos\AutoLogger.reg` | yes | reboot ? | ? | ? | Diagnostics | no |

### Not found

- Fan mode: no command, registry value or tray item for a fan mode in the woa-rockchip tools at `origin/next-hunt`. The docs only say "fit a heatsink or a fan".
- UEFI variables set from Windows (start once into Armbian, MaskROM or firmware setup): no script in woa-rockchip at the three refs sets a firmware variable (grep for OsIndications, `shutdown /fw`, SetFirmwareEnvironmentVariable gave nothing). In the firmware tree (edk2-rk3576 checkout, tracked files under `edk2_port/`, current branch only) a grep for variable names such as NextBoot, RebootTo, MaskRom, Armbian, FanMode, OsIndications also gave nothing; other firmware branches and repositories were not searched.
- Audio output switching by command: only the rk-monitor headphone auto-switch; no script that sets the default device.
- A log collection script for the running Windows (only the WinPE `collect.cmd` and `rk-monitor.exe --once`).
- Bluetooth settings beyond the firmware download scripts.

# Part 2: GPU driver settings (wddm-mali)

## Inventory: GPU driver (maliwddm) settings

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

### Reasons for "no"

- `Displays4`: needs four-screen firmware; no board record.
- `HdmiDuplicate` on 3588: known bug, rotation does not work while duplicating.
- `HdmiAudioJack` / `HdmiJack`: marked "do not test yet"; the audio side callback has a blue screen bug to fix first.
- `WddmProbe`: debug and test switch; no board record; needs Windows 26100 or later.
- `HitchMs`, `LastStep`, `CrashStep`, `TraceFlush`, `glstats`: debug tools, off by default (LastStep and CrashStep always record).
- Browser GPU flag script: not present in the wddm-mali source at this ref, so nothing to offer from this inventory.

### Features with no switch (cannot be offered)

- Event queries answer "done" only when the GPU has finished (all chips, patch 0178; CI only).
- GPU reset is retried on failure (3566, 3576; no board record).
- No fallback to WDDM 1.3 because of driver install (all chips; 4M PASS). Check value: `WddmVersion` should read 8192.

### Read-only values named in the source document

`WddmVersion`, `CsfMmuFaults` (4M), `Wd_GpuLosses`: counters to read, not settings. Candidates for the Diagnostics page; key location is "?".

### Check against the driver source

- Every value name in the document was found by `git grep -w` at f9dd0b0: all 37 setting names, plus `glstats`, `MALI_VK_PRESENT`, `WddmVersion`, `CsfMmuFaults`, `Wd_GpuLosses`. None missing.
- `drivers/maliwddm/maliwddm.inf` writes no user-facing setting. Its AddReg lines only register driver files (`UserModeDriverName`, `OpenGLDriverName`, `VulkanDriverName`, `OpenCLDriverName`, `InstalledDisplayDrivers`, `OpenGLVersion`, `OpenGLFlags` and their Wow variants). So the INF has nothing the document lacks.
- `HdmiJack` appears in the wddm-mali source only as a reference to the audio driver (csaudiork3x in woa-rockchip); its key was not looked up.
- The INF also sets `HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers\Scheduler` `EnablePreemption` = 0 (per SETTINGS.md; not a user setting).
- Not checked: per-name defaults and accepted data in the C source (only SETTINGS.md was read, partly).

### Settings in the source (docs/dev/SETTINGS.md) that the document lacks

Not classified here; meaning and safety of each is "?" until SETTINGS.md is read row by row. All default to "no" for the first version.

- Display: `DisplayOffHoldMs`, `Displays4MaxMHz`, `HdmiDefault60`, `HdmiDiag`, `HdmiExclusive`, `HdmiHpdDebounceMs`, `HdmiHpdPollMs`, `HdmiHpdSource`, `HdmiMaxPixels`, `HdmiScrambling`, `PanelEdid`, `Rk3588HdmiPort`, `RotateFlips`, `ScaledModes`, `VsyncTimer`, `Rk356xIommuGuard`.
- GPU clock and scheduling: `GpuClk`, `GpuClkHigh`, `GpuClkR88`, `GpuClkRestoreHoldSec`, `GpuDvfsPreset`, `GpuRailUv`, `GpuMmuPtSegment`, `IgnorePmu`, `PerfData`, `PerfTemp`, `PollMs`, `PreemptAnswer`, `TimeSlice`, `OpenCLSliceMs`, `CsfGpu`, `CsfHangTest`, `CsfWorkerPrio`, `PagingMarker`.
- User-mode driver and video: `UmdAv1Synth`, `UmdCompute`, `UmdCopyBatch`, `UmdCopyOnGpu`, `UmdDdi`, `UmdDxgi12`, `UmdFeatureLevel`, `UmdMergeSubmit`, `UmdMsaa`, `UmdReadbackOneCopy`, `UmdRedirect`, `UmdReportFL11`, `UmdVideoCodecs`, `UmdVideoKmd`, `UmdVideoZeroCopy`, `UmdVp9Mpp`.
- Service key: `WddmProbeKeep`, `Wddm2AcquireHandle`, `Wddm2Budget`, `Wddm2LocalBudget`, `Wddm2PowerDdis`, `Wddm2RotOffset`, `Wddm2Shape`, `ProbeJournalMax`, `ProbeUart`, `ProbeUartBase`, `ProbeWatchdog`, plus read-only `CrashSteps`, `CrashStepThreads0`, `CrashStepWddm`.
- Environment: `MALI_WGL_PRESENT` (per-process override of `UmdGlPresent`: `async` or `map`), `MALIKM_OPENCL=0` (OpenCL off for one program), and CI or debug variables `D3D10UMD_*`, `MALIKM_FAKE*`, `MALIKM_TRACE`.
- Group placement above is by name, not verified against the SETTINGS.md sections.
