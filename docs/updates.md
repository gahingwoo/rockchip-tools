<!-- SPDX-License-Identifier: GPL-2.0-only -->
# Updates

## What is updated, and from where

| Item | Releases of | Installed by |
| --- | --- | --- |
| Rockchip Tools itself, with the monitor and the NPU tools | rockchip-tools, `rockchip-tools-*-windows-arm64.zip` | the helper; the new version goes beside the old one, then its `app-setup.ps1` runs |
| Drivers, with the graphics and NPU drivers | woa-rockchip, `rockchip-drivers-arm64-*.zip` | the package's own `install.cmd /online <board>` |
| Charsiu Desktop | charsiu-desktop | its setup program with `/S`, from the helper: it installs for the whole computer |
| Firmware | edk2-rk3576, edk2-rk3588, quartz64_uefi | shown only; see below |

The program knows its five boards by the product name the firmware gives. Any
other board is known by the graphics device in `HKLM\SYSTEM\CurrentControlSet\Enum\ACPI`,
and gets the drivers of the chip, without firmware. An RK3588 whose firmware has no such
device is known by its eight cores: [below](#an-rk3588-board-of-others).

| Device | Board id of the driver package | |
| --- | --- | --- |
| `RKCP7410` | `rk3588` | |
| `RKCP7402` | `rk3576`, for firmware built from edk2-rk3576 | closed until `other-rk3576` is [opened](#the-control-file) |

While `other-rk3576` is closed such a board is "not supported". Once open, a driver package
without `boards\rk3576.txt` is neither offered nor installed there; the page
says that a newer one is needed. "Fix Wi-Fi" is not shown on any board of others: nobody knows its Wi-Fi chip.

Installed versions are read from Windows each time: the driver store and the
devices' drivers, the files of the tools, the running firmware. A driver
counts as the same when its INF has the SHA-256 the package lists. For that
the window reads a few small pieces of the zip, not all of it.

The window asks once a day when it is opened, unless that is turned off, and
when "Check now" is pressed. It asks after its first page has its values; until
the answer is there, the pages show what was known. Pre-releases, also the rolling `ci` ones, are
offered only when the user turns them on.

## An RK3588 board of others

`OtherBoard.cs`, and a card on the overview. It is there on an RK3588 or RK3588S that is none
of our boards, and says whether the firmware has a GPU and a video decoder and whether
they have a driver. While `other-rk3588` is closed it has only a link to the
[page about it](https://github.com/gahingwoo/woa-rockchip/blob/main/tools/rk3576-drivers/README.md#a-firmware-without-the-gpu).
Open, it has one button:

| The firmware has | The helper runs |
| --- | --- |
| no GPU | `install.cmd /online rk3588 /gputable /yes` |
| a GPU without a driver | `install.cmd /online rk3588` |
| "Take it out again" | `install.cmd /uninstall rk3588` |

Before that the card shows, one at a time, what the package would refuse: Secure Boot (it
says where in the firmware), test signing off (`bcdedit`, then a restart, after which
`RunOnce` opens the window) and, for the table, hibernation (`powercfg /h off`).
Every check is the package's own all the same: the chip, the registers, an
`acpitabl.dat` of somebody else. What it refuses is shown in its own words.
The table is in packages since 0.9.4. A package on the disk that is at least as new as
the released one goes first. A first setup that fails is taken back with `/uninstall`.
An update keeps the GPU table that is there and never brings one.

A package with `"interface": 1` in `manifest.json` knows `/window` and `/keep` and ends with a
line for programs (`PackageResult`), so its refusals have texts in both languages.

The Updates page offers "Set up" when the firmware has the GPU and nothing drives it yet.

`state\other-board.json` holds what was done and the number of the Windows start it
was done in, so the card can say "restart". Taking out works also while the
function is closed.

To test it on one of our boards, development builds (a version with a `-`) take a DWORD
`OtherBoard` 1 in `HKLM\SOFTWARE\Rockchip Tools\Test`: the board then counts as one of
others. A release does not look there.

## Trust

The SHA-256 of every file comes from one of two places:

- `api.github.com` over TLS (the `digest` GitHub keeps for each file), or
- `updates.json`, signed with a key whose public half is built in
  (`TrustedKeys.cs`). `tools/make_manifest.py` makes and signs it. It lies in
  the latest release of this repository, and on mirrors at the same path.

A mirror is a base address that stands for `https://github.com/`, with the
same paths below it. It serves bytes and never a hash. While no public key
is built in, a mirror helps with the download only: `api.github.com` still
has to answer: a user who cannot reach it gets no updates here and installs the
files by hand ([user guide](use.md#without-access-to-github)). A signing key
and a mirror that has `updates.json` would change that.

## The control file

`cloud/control.json` says what has to change after a release without a new
version of the program. Only this repository can change it, by a commit on
`main`; the workflow `control` checks it and puts it on the pre-release `cloud`.

The window reads it from `github.com` over TLS, never from a mirror, when its
first page has its values and every four hours after that, also when the daily look for updates is
off. The last good copy stays on the disk. Without a network, or with a file
that cannot be read, that copy counts, and nobody is told or has to wait.

It can

- withdraw a version: it is not offered any more, and where it is installed the
  Updates page says why,
- close a function (`update-app`, `update-drivers`, `update-charsiu`, `ssh`,
  `wifi-fix`): its button is off, with the reason beside it,
- open a function that the program has built in and keeps closed and out of
  sight: `driver-reinstall`, `driver-off`, `graphics-guard`
  ([drivers.md](drivers.md)), `other-rk3576` ([above](#what-is-updated-and-from-where)) and
  `other-rk3588` ([above](#an-rk3588-board-of-others)).
  `closed` goes before `open`,
- open what the Hardware page says about the NPU: `hardware-npu`, and the page about it that takes its
  place: `npu-page` ([npu.md](npu.md)),
- open a setting of the Hardware page by its id in `data/settings.json`, such as `gpu.vulkan`:
  all of them are closed in the program ([hardware.md](hardware.md)),
- do the first four for one kind of board only (`boards`),
- show one notice on the overview, which the user can close for good.

It cannot offer a file, change an address or a checksum, or run anything. Its texts are shown as one plain line of up to
200 characters, and its only link goes to `https://github.com/gahingwoo/`.
Reading it is a plain download: nothing about the user or the board is sent.
The helper does not know the file, so it installs drivers on an `rk3576` board when a
window asks; the window asks only where that is open. Only the graphics guard reads a copy of its own.

```json
{
  "schema": 1,
  "withdrawn": [
    { "product": "drivers", "version": "0.8.4", "reason": { "en": "Wi-Fi can stop.", "zh-Hans": "Wi-Fi 可能中断。" } }
  ],
  "closed": [
    { "function": "wifi-fix", "below": "0.2.0", "reason": { "en": "Update Rockchip Tools first.", "zh-Hans": "请先更新 Rockchip Tools。" } }
  ],
  "open": [
    { "function": "driver-reinstall", "from": "0.1.2" }
  ],
  "notice": {
    "id": "drivers-084",
    "text": { "en": "Drivers 0.8.5 repair Wi-Fi.", "zh-Hans": "驱动 0.8.5 修复了 Wi-Fi。" },
    "url": "https://github.com/gahingwoo/woa-rockchip/releases/tag/0.8.5"
  }
}
```

`product` is `app`, `drivers`, `charsiu` or `firmware`. `below` closes a function
only for versions of the program before that one; a development build such as
0.2.0-ci.7 is before 0.2.0. `from` opens one only for that version and later ones;
`open` may be left out. A new notice needs a new `id`. Leave the release of
withdrawn drivers on GitHub: the window compares the installed drivers with it.

### For one kind of board

```json
"boards": {
  "rk3588": { "closed": [ { "function": "update-drivers", "reason": { "en": "Wait for 0.9.5.", "zh-Hans": "请等 0.9.5。" } } ] },
  "tspi3m": { "open": [ { "function": "driver-reinstall" } ], "withdrawn": [ ] }
}
```

`boards` may be left out. The names are the board ids of the driver package: `tspi1m`,
`tspi3m`, `tspi4m`, `cm5io`, `rock4d`, and `rk3588` and `rk3576` for boards of others. The
lists have the same entries as the ones for everybody. In this order, the first that
names a function counts:

1. the registry of the computer ([drivers.md](drivers.md#open-it-on-one-computer)),
2. `closed`, then `open` of its board. This `open` may also name a function that is closed for everybody,
3. `closed`, then `open` for everybody.

A version that is withdrawn for everybody or for the board is withdrawn. The graphics guard
and `rktool` follow the entries of the board too. **Programs before 0.1.2 ignore
`boards`**: nothing is closed or withdrawn by it there, so what has to reach
them too belongs into the lists for everybody.

## The helper

The window downloads as the user, then Windows asks for administrator rights
and starts `rktool-helper.exe`. They talk over a named pipe: the window sends
the id, the version and the bytes. No path, address or script crosses. The
helper

- runs only from `%ProgramFiles%\Rockchip Tools\versions\<version>`,
- finds the hash itself, from the signed list or from GitHub, and accepts
  only certificate authorities the machine knows,
- writes the file below its own folder in Program Files, compares it there,
  unpacks and starts it from there, with an environment of its own,
- refuses a version that is not newer, except for drivers, where the
  package's script leaves newer ones alone.

It is a native program, so no setting of a user makes it load a library.
Its log is `%ProgramFiles%\Rockchip Tools\logs\update.log`.

## When something fails

- Before the install step nothing has changed, and Cancel works.
- Drivers: what the failed install added to the driver store is taken out
  again. Only packages that were not there before and that are part of the
  update go; one that a service already points at stays. The old drivers
  stay in the store all the time.
- Rockchip Tools: a new version has to show its window once. If it does not
  within 90 seconds, the starter runs the version before it. When its setup
  fails, the version before it stays.

## Firmware

The window shows the running and the newest version. It never writes: the code
for it needs a signed list, is off, and the program that would write
(`rockchip-firmware-update.exe` of woa-rockchip) is not in the package.
