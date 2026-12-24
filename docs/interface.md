<!-- SPDX-License-Identifier: GPL-2.0-only -->
# Interface between the window and the backend

Status: version 1, backend side, 2026-12-24. Built on the UI proposal
(same envelope, snake_case keys, exit codes, helper rules). Differences
to that proposal are listed at the end; the window's author decides.

## Shape

Two executables. `rktools.exe` only reads and runs as the normal user.
`rktools-helper.exe` is the only thing that changes the system and asks
for administrator rights in its manifest.

- Output: UTF-8 JSON on stdout, one object per line. Logs go to stderr.
- Exit code: 0 ok, 1 failed, 2 bad arguments. No prompts, no colour.
- Envelope: `{"schema":1,"ok":true,"data":{...}}` or
  `{"schema":1,"ok":false,"error":{"code":"snake_case","message":"English"}}`.
- Streaming commands print several lines, each with `"event"` beside
  `"schema"`: first `start`, then `sample` or `progress`, last `end`.
- Unknown value is `null`, never a missing key. New keys may be added;
  `schema` rises only on a breaking change. The window refuses a reply
  whose `schema` it does not know.

## Read-only commands (`rktools`, no rights needed)

| Command | data | State |
| --- | --- | --- |
| `status` | `chip` (`rk3566`, `rk3576`, `rk3588`, `unknown`), `board`, `windows_build`, `firmware_version`, `drivers[{name,version,present}]` | written |
| `sensors` | `time` (ISO 8601 UTC), `sensors[{id,kind,unit,value,status,label{en,zh}}]`; `kind` is `temperature`, `fan_rpm`, `fan_percent`, `frequency`, `load`, `power`, `voltage`; `unit` is `C`, `rpm`, `%`, `MHz`, `W`, `V`; `status` is `ok` or `unavailable` (then `value` is `null`) | library and tests with fake sources; not wired into `rktools`, no real Windows source yet |
| `sensors --watch MS` | stream: `start` with `interval_ms` and `sensors[]` (ids), one `sample` per interval with the data above, `end`. MS is clamped to 250..60000 | library and tests with fake sources; not wired into `rktools`, no real Windows source yet |
| `settings list` | `settings[{id,page,type,values[{value,en,zh}],restart,experimental,title{en,zh},description{en,zh},supported,current,default,is_default}]`; `type` is `bool`, `enum` or `int`; `restart` is `none`, `app`, `device` or `reboot` | written |
| `settings get ID` | one entry as above | written |
| `update check` | `updates[{id,kind,name,installed,available}]`; `kind` is `drivers`, `graphics` or `firmware` | not written |
| `boot list` | `entries[{id,name,is_default}]` | not written |

Settings are the entries of `data/settings.json`, built into both
executables. Texts are in that file in English and Simplified Chinese,
so the window needs no own sentence per setting.

## Commands that change something (`rktools-helper` only)

| Command | Effect | State |
| --- | --- | --- |
| `set ID VALUE` | change one setting; reply `{id,value,restart}` | written |
| `reset ID` | delete the value, the driver default applies | written |
| `update run ID` | install one update from `update check`; stream of `progress` with `step`, `percent` | not written |
| `boot set-default ID` | change the default start entry | not written |
| `logs collect` | write logs to one fixed folder, reply `{path}` | not written |

The helper accepts nothing else. ID must be in the built-in list and
VALUE in that setting's allowed values for this chip and Windows build.
No registry path, file path, URL or script text crosses from the window.

## Error codes

`usage`, `unknown_command`, `unknown_setting`, `bad_value`,
`not_supported` (wrong chip or Windows build), `needs_elevation`,
`access_denied`, `device_not_found`, `io`, `internal`.
`message` is English for logs; the window shows its own text per code.

## Different from the UI proposal

- `overview` is `status`, `monitor` is `sensors` with a flat sensor list
  (a new sensor needs no new key). Temperatures are degrees Celsius with
  a decimal point, not milli-degrees.
- Arguments are positional (`set ID VALUE`), not `--id`, `--value`.
- Two executables, `rktools` and `rktools-helper`, not one `rktool`.
- Setting ids are `area.name` (`gpu.hdmi_extend`), texts come with the list.

## Open

- A helper started through UAC cannot have its stdout read. The UI
  proposal (result file named by `--result ID` in a folder only
  administrators can write) is accepted but not written.
- `backend/RockchipTools.Core` and `backend/RockchipTools.Helper` have the
  same names as `src/RockchipTools.Core` and `src/RockchipTools.Helper` on
  main. One of the two must be renamed or they must be joined at merge.
- The settings in `docs/settings.md` on main (touch, NPU, monitor widget,
  USB-C PD) are not in `data/settings.json` yet: only GPU settings are.
- `disks`, `problems list` from the UI proposal: not planned in the
  backend yet.
