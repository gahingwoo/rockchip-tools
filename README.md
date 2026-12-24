# Rockchip Tools

A native Windows program for Rockchip ARM64 boards (TaishanPi 1M/3M/4M,
CM5-IO, ROCK 4D) running Windows 10 19041+ or Windows 11 on ARM64.
It is meant to show the state of the board, update drivers and firmware,
change hardware settings and collect logs.

Status: early development, no release yet. The window shows the board, what
is installed, temperatures and clocks, and updates itself, the drivers, the
tools and Charsiu Desktop ([docs/updates.md](docs/updates.md)). Firmware
versions are shown; writing firmware is a switch that is off. Changing
settings and start entries is not connected yet.

To look at it: the pre-release
[ci](https://github.com/gahingwoo/rockchip-tools/releases/tag/ci) has an
installer and a zip of the newest `main`, for ARM64 and x64. They are not
signed, so Windows SmartScreen warns when you open them.

- `src/RockchipTools.Core`: models, backend interface, view models (no UI)
- `src/RockchipTools.App`: the WinUI 3 window, runs as a normal user
- `src/RockchipTools.Helper`: the elevated helper, fixed list of commands
- `tests/`: unit tests, with a made-up network and registry
- `src/RockchipTools.Starter`: starts the current version, or the one before
- `src/RockchipTools.Cli`: `rktool`, the same on a console
- `installer/`: the installer
- `docs/decisions.md`, `docs/interface.md`, `docs/updates.md`

Build: see `.github/workflows/ci.yml`.

License: GPL-2.0-only.
