# Rockchip Tools

A native Windows program for Rockchip ARM64 boards (TaishanPi 1M/3M/4M,
CM5-IO, ROCK 4D) running Windows 10 19041+ or Windows 11 on ARM64.
It shows the state of the board, updates drivers and firmware, changes
hardware settings and collects logs.

- `src/RockchipTools.Core`: models, backend interface, view models (no UI)
- `src/RockchipTools.App`: the WinUI 3 window, runs as a normal user
- `src/RockchipTools.Helper`: the elevated helper, fixed list of commands
- `tests/`: unit tests of the view models with fake data
- `docs/decisions.md`, `docs/interface.md`

Build: see `.github/workflows/ci.yml`.

License: GPL-2.0-only.
