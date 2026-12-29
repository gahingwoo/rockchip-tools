<!-- SPDX-License-Identifier: GPL-2.0-only -->
# Offline install

For an installer that puts Windows on a disk (Maskrom Studio, WinPE scripts) or
changes a mounted `install.wim`. It works for all five boards; the first boot
leaves out what is not for the board.

## File

`rockchip-tools-<version>-windows-arm64.zip` of the newest release of
`gahingwoo/rockchip-tools`, a name that fits
`^rockchip-tools-\d+\.\d+\.\d+-windows-arm64\.zip$`. Its SHA-256 is in the
release's `SHA256SUMS`, and in the `digest` that api.github.com gives.
`latest` never points at the rolling pre-release `ci`.

The zip has one folder, `rockchip-tools\`, with `offline-install.cmd` at its
top. Keep the whole folder together.

## Into the image

    offline-install.cmd W:\ [/hook]

`W:\` is the root of the new Windows. It needs `cmd`, `xcopy` and `reg`, no
PowerShell and no network. It asks nothing. `/hook` appends the first-boot line
below to `W:\Windows\Setup\Scripts\SetupComplete.cmd`, or makes that file.
Leave `/hook` out when you write that file yourself.

| Exit code | Meaning |
|---|---|
| 0 | done |
| 1 | no path given |
| 2 | no Windows at that path, or the folder of the zip is not complete |
| 3 | copying or the registry failed; the hive is unloaded again |

An older Rockchip Tools in the image is replaced. Running it twice is fine.

## First boot

Once, as SYSTEM, after Windows setup:

    call "%ProgramFiles%\Rockchip Tools\setup\firstboot.cmd"

It always returns 0 and may run again. It is done when
`HKLM\SOFTWARE\RK3576` has no value `FirstBootPending` any more. On a board the
task `\Rockchip Tools\Rockchip Monitor` is there then. It makes the Start menu
entries, the desktop shortcut "Rockchip Tools", the tasks, and on boards with
an NPU driver the Path entry of `charsiu` and the access of normal users to the
NPU. Logs: `%ProgramData%\Rockchip Tools\setup.log` and `firstboot.log`.

## The driver package

"Reinstall" on the Drivers page needs the driver package. An installer that has
it can leave it on the new Windows, so that this works without a network: the
whole unpacked package (`install.cmd`, `manifest.json`, `SHA256SUMS.txt`,
`boards\`, `drivers\` and the rest) in

    W:\ProgramData\Rockchip Tools\drivers

It is used only when the system or administrators own all of its files, as it
is when WinPE copies them. Else the package is downloaded.

The graphics guard also watches the first setup of Windows when it is open there
([drivers.md](drivers.md#open-it-on-one-computer)).

## What not to do beside it

- Do not install `rockchip-tools-arm64-*.zip` or `rk3576-tools-arm64-*.zip` of
  woa-rockchip too: this program has all of it. That bundle's `install.cmd`
  replaces the whole folder.
- Do not make a desktop folder "Rockchip Tools" or "Rockchip 工具". The window
  has its entries: it shows "Fix SSH" and "Self-test" when
  `%WINDIR%\Setup\Scripts\woa-ssh-fix.ps1` and `woa-selftest.ps1` are there.
  Later runs of the setup program remove such a folder.

## On a running Windows

    rockchip-tools-<version>-windows-arm64-setup.exe /S [/KEEPCLOSED]
    "%ProgramFiles%\Rockchip Tools\uninstall.exe" /S

Both need administrator rights. The same version again is a repair.
`/KEEPCLOSED` does not start the monitor before the next sign-in.

| Exit code | Meaning |
|---|---|
| 0 | done |
| 1, 2 | stopped by the user |
| 3 | not Windows 10 19041 or later on ARM64 |
| 4 | the old version is in use, nothing was changed |
| 5 | the files could not be written |
| 6 | a newer version is installed, nothing was changed |
| 7 | the program is installed, the monitor could not be set up; run it again |

Installed or not, and which version:
`HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\RockchipTools`,
`DisplayVersion`.
