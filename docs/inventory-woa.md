# Inventory: what a user can do today (woa-rockchip scripts and tools)

Sources, read only:

- `gahingwoo/woa-rockchip`, ref `origin/next-hunt` = `71353c5` (main source)
- ref `origin/fw-self-update` = `283d837` (firmware update from Windows)
- ref `origin/shrink-for-armbian` = `210d8e3` (make room for Armbian)

Boards: 1M = TaishanPi 1M (RK3566); 3M = TaishanPi 3M, CM5-IO, ROCK 4D (RK3576); 4M = TaishanPi 4M (RK3588).
"?" = not confirmed in the sources. The GPU driver (maliwddm) registry settings are not covered here.
"Needs restart": none / app / device / reboot.

## Overview and monitoring (rk-monitor)

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Tray icon with the hottest temperature; popup with CPU use and clock per cluster, thermal zones, GPU use, memory, clock, throttling, NPU load per core | `rk-monitor.exe` (tray click or Ctrl+Alt+R); data from PDH counters `\Processor(*)`, `\Thermal Zone Information(*)\High Precision Temperature`, `\GPU Engine(*)`, `\GPU Adapter Memory(*)`, `\RK3576 GPU(*)`, `\RK3576 NPU(*)` | no | none | low, read only | RK3576 and RK3588 named; 1M ? | Overview | yes |
| Compact view (desktop widget): on the desktop, always on top, or only when opened; click-through | tray menu; `HKCU\Software\RK3576\Monitor`: `WidgetPlace` (0 desktop, 1 on top, 2 when opened), `CompactView`, `WidgetClickThrough`, `WidgetX`, `WidgetY`, `PopupX`, `PopupY`; machine default `HKLM\Software\RK3576\Monitor` `Widget` = 1 | no (HKLM default: yes) | none | low | as above | Overview | yes |
| Start the monitor with Windows | tray menu "Start with Windows" (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`); the installer uses the task `\Rockchip Tools\Rockchip Monitor` for all users | no (task: yes) | none | low | as above | Overview | yes |
| One sample as text (for a report) | `rk-monitor.exe --once > file.txt` | no | none | low, read only | as above | Diagnostics | yes |
| Log of widget placement decisions | `HKCU\Software\RK3576\Monitor` `DiagLog` = 1, log in `%LOCALAPPDATA%\rk-monitor\rk-monitor.log` | no | app ? | low | as above | Diagnostics | no |
| Register GPU and NPU performance counters again after a driver update | task `\Rockchip Tools\Performance counters` (SYSTEM, 30 s after every start); by hand `setup\rk3576-counters.cmd` (`/check` only looks), `maliwddm-counters.cmd install`, `npu\rknpu-perfcounters.ps1` | yes | none (rk-monitor looks again every 30 s) | low | RK3576, RK3588 | Diagnostics | yes |

## Display

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Resolution, refresh rate, orientation | Windows Settings, System, Display (no script) | no | none | low | all | Display | yes |
| Brightness of the DSI screen | 3M, 4M: slider in Windows Settings. 1M 3.1 inch screen: `powershell -ExecutionPolicy Bypass -File C:\woa-tools\brightness.ps1 -Percent 40` (gp7101 driver, `ACPI\RKCP7101`; without `-Percent` it prints the level; 0 = backlight off; kept across starts) | 1M script: yes | none | low | 1M (script); 3M, 4M (slider) | Display | yes |
| Let the desktop move to HDMI while the DSI screen is connected | `reg add "HKLM\SYSTEM\CurrentControlSet\Enum\ACPI\RKCP7402\0\Device Parameters" /v HdmiHpd /t REG_DWORD /d 3 /f` | yes | reboot | medium, changes which screen shows the desktop | TaishanPi 3M | Display | yes ? |
| USB-C monitor (DisplayPort adapter) | `reg add "HKLM\SYSTEM\CurrentControlSet\Enum\ACPI\RKCP7410\0\Device Parameters" /v UsbcDp /t REG_DWORD /d 1 /f` (1 = adapter in before power-on; 2 = any time, needs firmware newer than v1.1-tspi4m.1); driver package 0.9.0 | yes | reboot | medium, off by default; USB 3 devices on that port may stop working; two displays at most | 4M | Display | no |
| Win+P modes (PC screen only, Extend, Second screen only) | Windows itself; "Duplicate" is a maliwddm setting (not covered here) | no | none | low | 4M | Display | yes |

## Graphics (not the maliwddm registry settings)

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Take the old browser switch `--disable-direct-composition` out of Edge, Chrome, WebView2 (shortcuts, open commands, Run values, policies, `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS`) | `setup\rk3576-browser-gpu.ps1 -Action Install` (also `Uninstall`); run by `install.cmd` of the tools bundle. It only removes, never adds. Also removes task `\RK3576\Browser GPU` and `HKLM\SOFTWARE\RK3576\BrowserGpu` | yes | app (browser) ? | low, cleanup only | RK3576 (3M, CM5-IO named) | Graphics | yes (automatic, no switch needed) |
| Check that the Mali driver is in use | Device Manager, Display adapters shows "Mali"; rk-monitor says "Mali driver not installed" | no | none | low | all | Graphics | yes |
| Switch the graphics driver off and on (rescue for a white page or black screen) | `pnputil /disable-device "ACPI\RKCP7402\0"` and `pnputil /enable-device "ACPI\RKCP7402\0"`; from Armbian: `sudo bash windows-gpu-off.sh` (`tools/armbian`) | yes | reboot (if asked) | medium, the picture gets slow; rescue only | CM5-IO, 3M, ROCK 4D (`RKCP7402`) | Graphics | no |

## Audio

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Choose the output (HDMI, headphone jack, speaker, Bluetooth) | taskbar sound menu (no script) | no | none | low | HDMI: all but 1M; jack: 3M, 4M, ROCK 4D; speaker: 1M; Bluetooth headphones: 4M | Audio | yes |
| Switch to headphones automatically when plugged in, back when unplugged | rk-monitor tray menu (auto-switch to headphones), on by default; `HKCU\Software\RK3576\Monitor` `AutoSwitchHeadphones` (1/0), `AutoSwitchPrevious` (kept by the program); uses the undocumented `IPolicyConfig`; only on Windows builds 10240 to 26999 | no | none | low; turns itself off for the session on a fault | TaishanPi 3M (jack detect); CM5-IO and ROCK 4D have no jack detect line; 4M ? | Audio | yes |
| Allow the auto-switch on other Windows builds | `AutoSwitchAnyBuild` = 1 (same key ?) | no | app ? | medium, undocumented interface | as above | Audio | no |
| Jack detection driver switches | es8323 device key: `JackDetect` = 0 (off), `HpDetInvert` = 1, `JackAmpGate` = 0; read at driver start; status values `JackConnected`, `JackEdges` and others | yes | device | medium, can mute the jack | 3M | Audio | no |

## Cooling

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| See temperatures and throttling | rk-monitor (see Overview) | no | none | low | RK3576, RK3588 | Cooling | yes |
| Fan mode | nothing found in the woa-rockchip scripts; see "Not found" | ? | ? | ? | ? | Cooling | ? |
| Lower the CPU clock against heat | firmware setup only: *CPU Clock* 1416 MHz | n/a | reboot | low | 1M | Cooling | no (firmware setup, not settable from Windows per the docs) |

## Network (Wi-Fi, Bluetooth, mobile data)

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Turn SDIO Wi-Fi on | firmware setup, *ACPI / Device Tree*, *SDIO Wi-Fi (experimental)* = Enabled (off by default); then run the driver package once with a network cable (downloads the radio firmware); restart | n/a (firmware setup) | reboot | medium, experimental | CM5-IO, 3M | Network | no (not settable from Windows in the sources) |
| Download Wi-Fi radio firmware | `drivers\net\bcmwlsdio\install-firmware.ps1` (`-Source armbian` default or `rpi`, `-Chip 43752` and others; finds the module of the running board by itself); `drivers\net\rtw8852be\install-firmware.ps1`; called by `install.cmd /online` | yes | reboot | low, needs internet | CM5-IO, 3M, 1M (Broadcom); 4M with RTL8852BE card | Network | yes |
| Download Bluetooth firmware | `drivers\bluetooth\bcm4345bt\install-firmware.ps1`, `drivers\bluetooth\rtkbtusb\install-firmware.ps1`; called by `install.cmd /online` | yes | reboot | low, needs internet | 3M, CM5-IO, 1M (Broadcom); 4M (Realtek) | Network | yes |
| Keep Wi-Fi on while a network cable is in | `reg add HKLM\SOFTWARE\Policies\Microsoft\Windows\WcmSvc\GroupPolicy /v fMinimizeConnections /t REG_DWORD /d 0 /f` | yes | ? | low | all with Wi-Fi | Network | yes |
| EC20 mobile data module: read or set the USB network mode, connect | `tools\ec20\ec20-mode.ps1` `-Status` (default, changes nothing), `-Mode rndis` / `mbim` / `qmi`, `-Revert`, `-Connect` (RNDIS only, `-Pin`, `-Apn`). The mode is stored in the module. MBIM does not work on the tested module | ? | device ? | medium, changes a setting stored in the module | 3M ? | Network | no ? |
| Third-party EHCI driver for the top USB port | `tools\woa-deploy\ehci-3rdparty.ps1` | ? | ? | ? | 1M | Network | no |

## Video and AI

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

## Boot

| Function | Today's command or registry value | Needs administrator | Needs restart | Risk | Boards | Page | First version |
|---|---|---|---|---|---|---|---|
| Start once into Armbian / MaskROM / firmware setup from Windows | no script in woa-rockchip sets a UEFI variable for this; see "Not found". The 1M board page says "Change firmware settings in the firmware setup: Windows cannot save them" | ? | reboot | ? | ? | Boot | ? |
| Test signing on (needed by the drivers) | `bcdedit /set testsigning on` then restart; the installers turn it on; Secure Boot has to be off | yes | reboot | medium, lowers driver signature checks | all | Boot | yes (as a check) |
| Hibernation off (slow shutdown, blue screen at shutdown, NVMe) | `powercfg /h off` | yes | none | low | all; advised on 4M with NVMe | Boot | yes |
| RECOVERY key = power button: make it do nothing | `powercfg /setacvalueindex scheme_current sub_buttons pbuttonaction 0` then `powercfg /setactive scheme_current` (3 = shut down again) | yes | none | low | TaishanPi 3M | Boot | yes |
| Make room for Armbian next to Windows | `shrink-for-armbian.cmd -Check -SizeGB 16` (look only), `shrink-for-armbian.cmd -SizeGB 16` and type `YES`; options `-PreparePagefile`, `-MoveRecovery`; log in `C:\ProgramData\woa-shrink`; at least 8 GB, 16 recommended (ref `origin/shrink-for-armbian` only) | yes | reboot only for some messages (13, 14, 16) | high, changes partitions; the script compares before and after and takes changes back on failure | boards with Windows on eMMC ? | Boot | no (branch only) |
| Repair a Windows that does not start (INACCESSIBLE_BOOT_DEVICE) | from the WinPE stick: `E:\woa-deploy\add-drivers.cmd` | n/a (WinPE) | reboot | medium, "nothing is erased" | all | Boot | no (WinPE, outside Windows) |

## Update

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

## Diagnostics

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

## Not found

- Fan mode: no command, registry value or tray item for a fan mode in the woa-rockchip tools at `origin/next-hunt`. The docs only say "fit a heatsink or a fan".
- UEFI variables set from Windows (start once into Armbian, MaskROM or firmware setup): no script in woa-rockchip at the three refs sets a firmware variable (grep for OsIndications, `shutdown /fw`, SetFirmwareEnvironmentVariable gave nothing). In the firmware tree (edk2-rk3576 checkout, tracked files under `edk2_port/`, current branch only) a grep for variable names such as NextBoot, RebootTo, MaskRom, Armbian, FanMode, OsIndications also gave nothing; other firmware branches and repositories were not searched.
- Audio output switching by command: only the rk-monitor headphone auto-switch; no script that sets the default device.
- A log collection script for the running Windows (only the WinPE `collect.cmd` and `rk-monitor.exe --once`).
- Bluetooth settings beyond the firmware download scripts.
