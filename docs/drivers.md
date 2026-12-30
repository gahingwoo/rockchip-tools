<!-- SPDX-License-Identifier: GPL-2.0-only -->
# Devices, and the graphics guard

For developers. Three functions, each closed and out of sight until the control
file ([updates.md](updates.md#the-control-file)) or this computer opens it:

| Function | What it is |
|---|---|
| `driver-reinstall` | "Reinstall" and "Reinstall all" on the Drivers page, `rktool drivers reinstall` |
| `driver-off` | "Turn off" and "Turn on", `rktool drivers off` and `on` |
| `graphics-guard` | turns the graphics driver off when Windows has no working desktop with it |

The page is in the list on the left when one of the first two is open. So is
the bar "The graphics driver is off" on the overview.

## Open it on one computer

As administrator, a DWORD with the name of the function, 1 open or 0 closed. It
goes before the control file. Start the window again afterwards; the guard
reads it at the next start of Windows.

    reg add "HKLM\SOFTWARE\Rockchip Tools\Features" /v driver-reinstall /t REG_DWORD /d 1 /f
    reg add "HKLM\SOFTWARE\Rockchip Tools\Features" /v driver-off /t REG_DWORD /d 1 /f
    reg add "HKLM\SOFTWARE\Rockchip Tools\Features" /v graphics-guard /t REG_DWORD /d 1 /f

`other-rk3576`, drivers for other RK3576 boards ([updates.md](updates.md#what-is-updated-and-from-where)),
is opened the same way. This page's functions work there too once it is open. So is
`other-rk3588`, the setup of other RK3588 boards ([updates.md](updates.md#an-rk3588-board-of-others)).

In a Windows that is not running, from WinPE, after `offline-install.cmd`:

    reg load HKLM\W W:\Windows\System32\config\SOFTWARE
    reg add "HKLM\W\Rockchip Tools\Features" /v graphics-guard /t REG_DWORD /d 1 /f
    reg unload HKLM\W

## Changes wait for the restart

Nothing is stopped, disabled or exchanged under the running Windows: a graphics
driver that changes under the desktop can hang the shutdown. The helper writes
`ConfigFlags` of the device (below `HKLM\SYSTEM\CurrentControlSet\Enum`), which
Windows reads when it starts the device the next time: 0x1 is off, 0x20 is
"install again". Only SYSTEM may write there, so the elevated helper leaves a
note in `state\devices.json` and runs itself once more in a task.

`DeviceRules.cs` says what may be done with which driver. It is asked in the
window, in the elevated helper and again in the task. Only devices with a driver
of ours are known at all.

- Never off: the hosts of eMMC, SD, NVMe and USB, GPIO, I2C, the power chip, the
  audio bus, USB-C power, and every driver the list does not know.
- Never marked for a reinstall: the hosts of disks and USB. A disk whose driver
  is not installed to its end does not start Windows. The package's own script
  brings them to a newer version in its way.
- Network, Bluetooth and graphics: only after a question that says what stops.

## Off in the firmware

The firmware menu of the RK3576 boards and the TaishanPi 4M can hide the GPU, the
NPU and the video decoder and encoder from Windows. Windows then keeps the device in its registry
and does not see it. The page lists such a device as "Off in the firmware
settings", without buttons, and the bar on the overview says where in the menu
the graphics driver is turned on (`graphics_off.by` is `firmware`).

A device that Windows never had is not listed: nothing is known of it.

## Reinstall

1. The package: the newer one of `packages\drivers`, which the last update kept,
   and `%ProgramData%\Rockchip Tools\drivers`, which an installer may leave
   ([offline-install.md](offline-install.md#the-driver-package)). Every file is
   compared with `SHA256SUMS.txt`. Without a whole one the released package is
   downloaded, as an update is.
2. Its `install.cmd /online <board>`. That marks only devices with an older
   driver or none.
3. So the chosen devices are marked too. A device that was off is on again.
   "Reinstall all" leaves off what the user turned off.

Windows installs the best driver it has: the package on the disk does not replace
a newer one.

## The graphics guard

The task `\Rockchip Tools\Graphics guard` runs `rktool-helper.exe graphics guard`
as SYSTEM at the start of Windows and when `dwm.exe` has ended (an event starts
it). It looks every 15 seconds until the desktop was there for two minutes, 20
minutes at most, and ends. `app-setup.ps1` makes the task on boards, also at the
first boot, and starts it.

It turns the adapter off and restarts Windows once, when

- `dwm`: `dwm.exe` ended 5 times within 3 minutes. Events: `Dwminit`, and
  `Application Error` 1000 for `dwm.exe`. Ends at sign-out, at shutdown and of a
  remote desktop do not count,
- `boots`: two starts in a row had no such two minutes and did not end with a
  shutdown (`Kernel-Power` 41). It acts at the start after them,
- `bugcheck`: two starts in a row ended with a crash of the graphics driver: one
  of the numbers 0x10E, 0x113, 0x116 and 0x119, or a small dump that has
  `maliwddm.sys` to do with it (blamed by Windows, an address of the crash, or on
  the stack).

It does not act

- for a driver version with which one start had its two minutes, not in the first
  setup, and ended with a shutdown,
- twice for one version. Turning the adapter on or reinstalling it on the page or
  with `rktool` begins anew; Device Manager does not,
- when the adapter is off already, whoever turned it off.

While a pass of the first setup runs (`HKLM\SYSTEM\Setup\Status\ChildCompletion`) a
restart would break the installation. Then it only turns the adapter off and
waits; setup restarts by itself.

It cannot help when Windows hangs before tasks run. Then: Automatic Repair, or
the `reg` lines the driver package prints.

What it knows is in `state\graphics.json`, what it did in
`logs\graphics-guard.log`, both below `%ProgramFiles%\Rockchip Tools` and in the
diagnostics. `rktool drivers guard` shows both and the events of now.

Nobody is signed in when it starts, so it reads the control file itself, at most
once a day, from `github.com` over TLS, and keeps it in `state\control.json`. What
that opens or closes counts from the next start.
