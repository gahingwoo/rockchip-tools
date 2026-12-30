# Interface between the window and the rest

`IToolBackend` is everything the window can ask for. `WindowsBackend` reads
this Windows as the normal user; `FakeBackend` has made-up data for tests and
for `RockchipTools.exe --demo`, which a released version does not know. What needs administrator rights goes through
`rktool-helper.exe`. `rktool.exe` offers the same on a console.

## rktool

One UTF-8 JSON object on stdout, progress on stderr. Exit code: 0 ok, 1
failed, 2 bad arguments. Envelope: `{"schema":1,"ok":true,"data":{...}}` or
`{"schema":1,"ok":false,"error":{"code":"snake_case","message":"English"}}`.
An unknown value is `null`, never a missing key.

| Command | data |
| --- | --- |
| `status` | `chip`, `board`, `windows_build`, `firmware_version`, `drivers[{name,version,present}]` |
| `settings list`, `settings get ID` | the settings of `data/settings.json` with their values |
| `update check` | `error`, `updates[{id,status,installed,available,changes,note}]` |
| `update install ID` | `installed`, `restart_windows`, `restart_app` |
| `fix wifi`, `fix wifi check` | `status`, `problem`, `restart_needed`, `message` of `woa-wifi-fix.ps1` |
| `drivers list` | `devices[{id,name,inf,version,state,problem,can_turn_off,can_reinstall,warning,restart_needed}]`, `graphics_off` |
| `board` | for an RK3588 board that is none of ours: `other_board`, `open`, `name`, `gpu` and `video` (`Missing`, `NoDriver`, `Works`, `Failed`, `Foreign`), `from_table`, `last`, `waits`. `board setup` and `board remove` do what the card on the overview does |
| `drivers reinstall [ID...]` | `devices`, `restart_windows`; without an ID all of them |
| `drivers off ID`, `drivers on ID` | `device`, `restart_windows` |
| `drivers guard` | what the graphics guard knows, and the events it would read now |
| `diagnostics` | `file`: the zip it made on the desktop, with names, addresses and serial numbers masked |
| `diagnostics --full` | the same with `System.evtx`, nothing masked; as administrator with the crash dumps |

`drivers` also takes `--json`, which changes nothing: every answer is JSON.
While its function is closed it answers `closed` ([drivers.md](drivers.md)).

Settings are read only: `rktool` cannot change them.

## rktool-helper

The window has one command for it: `update install --id SESSION`. SESSION is the pipe the
window waits at (docs/updates.md), `[a-z0-9_]`, up to 64 characters; no path and
no script text. Updates, "Fix Wi-Fi" and the changes of devices go through that pipe.

Two more are for tasks that run as SYSTEM, and for nobody else: `devices apply`
and `graphics guard` ([drivers.md](drivers.md)).

## Window options

`--page Overview`, `Updates`, `Drivers`, `Monitor` or `Help`: the first page. `--lang en-US`
or `zh-Hans`: the language. `--demo`: made-up data, development builds only.

`--startup-times FILE`: writes when the window and the pages were there, one
JSON object on a line, with the milliseconds since the start of the process and
the work done until then (processor time, methods compiled, libraries, files,
registry keys, programs started, network requests). `page_shown`: the page is on
the screen; `page_values`: it has values; `page_ready`: all of them are of now.
With `--tour` the window opens every page twice and closes.
`installer/check-start.ps1` measures any version, also from outside.

## Fixes

"Fix Wi-Fi" is `woa-wifi-fix.ps1` of woa-rockchip. It comes with the program,
in the folder `fixes`, and the helper runs that copy. When the script says
that files, the driver or the device itself are at fault, Overview shows it
at the top; a radio or a service that is switched off is not shown there.
"Fix SSH" and "Self-test" are the scripts Maskrom Studio put into
`%WINDIR%\Setup\Scripts` (`woa-ssh-fix.ps1`, `woa-selftest.ps1`); the buttons
are there when the scripts are.

## The start

In this order, so that a slow board shows something soon:

1. the window with the names of its pages. Until then: no network, no other
   program, no list of drivers
2. the first page with what it showed the last time (`last-*.json` in
   `%LOCALAPPDATA%\Rockchip Tools`, only for showing)
3. the new values, each part of the page by itself. A line says what is missing
4. the look for updates when it is due, the control file, the look at Wi-Fi

CI measures it on Windows on ARM beside 0.1.0 (job "How fast it starts") and
fails when step 1 does more than that.

## Setup

[offline-install.md](offline-install.md) has the commands and exit codes for
other programs. `tools\setup\app-setup.ps1` in the folder of each version does
the work for the setup program, an update of the program and the first boot.
