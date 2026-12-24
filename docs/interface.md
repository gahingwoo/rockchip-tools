# Interface between the window and the script functions

Status: proposal by the UI side, 2026-12-24. The script side could not be
reached yet, so this is not agreed. Edit freely, the UI follows this file.

## Shape

One executable `rktool.exe`, called by the window (normal user) and by the
elevated helper: `rktool <command> [--name value ...]`.

- Output: exactly one UTF-8 JSON object on stdout. Logs go to stderr.
- Exit code: 0 ok, 1 failed, 2 bad arguments. No prompts, no colour.
- Envelope: `{"schema":1,"ok":true,"data":{...}}` or
  `{"schema":1,"ok":false,"error":{"code":"snake_case","message":"English"}}`.
- Keys are snake_case. Temperatures in milli-degrees Celsius (integer),
  frequencies in Hz, sizes in bytes. Unknown value is `null`, never a
  missing key. New keys may be added; `schema` rises only on a breaking
  change.

## Read-only commands (no rights needed)

| Command | data |
| --- | --- |
| `overview` | `board{id,name,soc}`, `firmware{version,build}`, `windows{build,edition}`, `drivers[{id,name,version,date,status}]`, `temperatures[{id,name,millicelsius}]`, `disks[{name,size_bytes,free_bytes,bus}]`, `updates[{id,kind,installed,available}]`; `kind` is `drivers`, `graphics` or `firmware` |
| `monitor` | one sample: `temperatures[]`, `cpu{load_percent,clusters[{name,freq_hz}]}`, `gpu{load_percent,freq_hz}`, `npu{load_percent,freq_hz}`, `fan{mode,rpm}` |
| `settings list` | `settings[{id,kind,value,default,choices[],restart_needed,boards[]}]`; `kind` is `bool` or `enum` |
| `boot list` | `entries[{id,name,is_default}]` |
| `problems list` | `problems[{id,title,url}]` |

The sentence shown for each setting id lives in the window's resource
files (English and Simplified Chinese), so setting ids are stable names.

## Commands that need rights (only through the helper)

| Command | Effect |
| --- | --- |
| `settings set --id ID --value VALUE` | change one setting from `settings list` |
| `update install --id ID` | install one update from `overview` |
| `boot set-default --id ID` | change the default start entry |
| `logs collect` | write logs to a fixed folder, return `{"path":...}` |

The helper accepts only these four commands. Ids and values are checked
against the lists above; no script text and no paths cross from the window.

## Open questions

- Which setting ids exist today (the registry values the scripts write).
- One exe with subcommands (assumed here) or a library.
- A helper started through UAC cannot have its stdout read by the window.
  Proposal: the helper writes the JSON result to a file in a folder only
  administrators can write, named by a random id the window passes
  (`--result ID`, same `[a-z0-9_]` rule), and the window reads it.
- `updates[]` has no display name; the window shows the id today.
- Setting ids found so far are in `docs/settings.md`; only
  `monitor_widget` is confirmed from the scripts.
