# Rockchip Tools

English | [简体中文](README.zh-CN.md)

A Windows program for Rockchip boards: TaishanPi 1M, 3M and 4M, CM5-IO and
ROCK 4D, with Windows 10 (19041 and later) or Windows 11 on ARM64.

- the state of the board: firmware, Windows, drivers, temperatures, disks
- updates: drivers, the program itself, Charsiu Desktop; new firmware versions
  are shown, and written from a PC with Maskrom Studio
- fixes: Wi-Fi, SSH, self-test, and one file with diagnostics for a report
- the monitor in the tray and on the desktop, and the NPU tools

**[Download](https://github.com/gahingwoo/rockchip-tools/releases)** the
`-windows-arm64-setup.exe` and run it. How to use it, what each board gets and
what to do without access to GitHub: [user guide](docs/use.md).

It takes the place of the older Rockchip Tools that came with woa-rockchip and
Maskrom Studio (monitor and NPU tools). The monitor's settings stay.

The files are not signed, so Windows SmartScreen warns when you open them.
[What to do](docs/use.md#the-smartscreen-warning).

## Another RK3588 board

For a ROCK 5B, Orange Pi 5 and every other RK3588 or RK3588S board with Windows 11:
install it, open **Overview** and follow the card with the name of your board. It
installs the drivers for the GPU and the video decoder, also when the firmware has
no GPU, and takes them out again. [Step by step](docs/use.md#another-rk3588-board).

## For developers

- `src/RockchipTools.Core`: models, updates, view models (no UI)
- `src/RockchipTools.App`: the WinUI 3 window, runs as a normal user
- `src/RockchipTools.Helper`: the elevated helper, one command
- `src/RockchipTools.Starter`: starts the current version, or the one before
- `src/RockchipTools.Cli`: `rktool`, the same on a console
- `installer/`: setup program, offline install, and the tests CI runs on Windows
- `docs/`: [scope of 0.1.0](docs/0.1.0.md), [interface](docs/interface.md),
  [updates](docs/updates.md), [devices and the graphics guard](docs/drivers.md), [hardware settings](docs/hardware.md), [offline install](docs/offline-install.md),
  [decisions](docs/decisions.md)

Every push is built and tested in `.github/workflows/ci.yml`. The newest build
of `main` is the pre-release
[ci](https://github.com/gahingwoo/rockchip-tools/releases/tag/ci). A tag with
the version in `Directory.Build.props` makes a draft of that release.

License: GPL-2.0-only.
