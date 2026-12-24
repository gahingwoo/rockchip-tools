# Interface between the window and the rest

`IToolBackend` is everything the window can ask for. `WindowsBackend` reads
this Windows as the normal user; `FakeBackend` has made-up data for tests and
for `RockchipTools.exe --demo`. What needs administrator rights goes through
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

## rktool-helper

It takes these and nothing else. Ids and values are `[a-z0-9_]`, up to 64
characters; no path and no script text.

| Command | Effect |
| --- | --- |
| `settings set --id ID --value VALUE` | change one setting; the dot of an id is written `_` |
| `update install --id SESSION` | install updates; SESSION is the pipe the window waits at (docs/updates.md) |
| `boot set-default --id ID`, `logs collect` | known, not connected yet |

## Window options

`--demo` made-up data, `--page NAME` the first page, `--lang en-US` or
`zh-Hans` the language.

## Fixes

"Fix Wi-Fi" is `woa-wifi-fix.ps1` of woa-rockchip. It comes with the program,
in the folder `fixes`, and the helper runs that copy. When the script says
that files, the driver or the device itself are at fault, Overview shows it
at the top; a radio or a service that is switched off is not shown there.
"Fix SSH" and "Collect diagnostics" are the scripts Maskrom Studio put into
`%WINDIR%\Setup\Scripts`; the buttons are there when the scripts are.
