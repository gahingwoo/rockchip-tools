<!-- SPDX-License-Identifier: GPL-2.0-only -->
# Backend branch: state on 2026-12-24 17:35

Nothing in `backend/` was compiled: no .NET on the PC where it was
written. The first CI run is the first build; expect compile fixes.

Done: `docs/inventory.md`, `docs/interface.md`, `data/settings.json`
(13 GPU settings) with `tools/check_settings.py`, C# settings, status
and sensors with tests against fake registry and fake sensors.

Open, in order:
1. Push, run `.github/workflows/backend.yml`, fix compile errors.
2. Rename `backend/RockchipTools.Core` and `.Helper` or join them with
   `src/` on main (same names).
3. Real sensor sources (PDH counters, see `backend/RockchipTools.Core/Sensors/README.md`)
   and wire `sensors` into `rktools`.
4. Settings of woa-rockchip (monitor widget, NPU, touch, USB-C PD, fan,
   audio) into `data/settings.json`; `--woa` check has no data yet.
5. `update check/run`, `logs collect`, `boot list/set-default`, helper
   result file.
6. Review (~/Desktop/rockchip-tools-review.md, B1 to B7). Fixed here,
   not compiled: B3 (no key created for a driver that is not installed),
   B4 (plain names only, hklm path only below SOFTWARE\\Rockchip* or
   SOFTWARE\\RK3576), B7 for writes (a value of another type is an error;
   `settings list` still shows it as default). Open: B1 one helper and
   one grammar with main (`settings set --id X --value Y`, `rktool`),
   B2 implement IToolBackend and match Models.cs field names, B6 keep
   the registry write code out of the read-only exe, the missing tests.
7. Inventory rows with "?"; fan mode and start-once UEFI variables were
   not found in the searched sources.
