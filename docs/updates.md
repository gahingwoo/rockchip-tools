<!-- SPDX-License-Identifier: GPL-2.0-only -->
# Updates

## What is updated, and from where

| Item | Releases of | Installed by |
| --- | --- | --- |
| Rockchip Tools itself | rockchip-tools | the helper; the new version goes beside the old one |
| Drivers, with the graphics and NPU drivers | woa-rockchip, `rockchip-drivers-arm64-*.zip` | the package's own `install.cmd /online <board>` |
| Monitor and command line tools | woa-rockchip, `rockchip-tools-arm64-*.zip` | the bundle's own `install.cmd /quiet` |
| Charsiu Desktop | charsiu-desktop | its setup program, as the user |
| Firmware | edk2-rk3576, edk2-rk3588, quartz64_uefi | shown only; see below |

Installed versions are read from Windows each time: the driver store and the
devices' drivers, the files of the tools, the running firmware. A driver
counts as the same when its INF has the SHA-256 the package lists. For that
the window reads a few small pieces of the zip, not all of it.

The window asks once a day when it is opened, unless that is turned off, and
when "Check now" is pressed. Pre-releases, also the rolling `ci` ones, are
offered only when the user turns them on.

## Trust

The SHA-256 of every file comes from one of two places:

- `api.github.com` over TLS (the `digest` GitHub keeps for each file), or
- `updates.json`, signed with a key whose public half is built in
  (`TrustedKeys.cs`). `tools/make_manifest.py` makes and signs it. It lies in
  the latest release of this repository, and on mirrors at the same path.

A mirror is a base address that stands for `https://github.com/`, with the
same paths below it. It serves bytes and never a hash. While no public key
is built in, a mirror helps with the download only: `api.github.com` still
has to answer.

## The helper

The window downloads as the user, then Windows asks for administrator rights
and starts `rktool-helper.exe`. They talk over a named pipe: the window sends
the id, the version and the bytes. No path, address or script crosses. The
helper

- runs only from `%ProgramFiles%\Rockchip Tools App\versions\<version>`,
- finds the hash itself, from the signed list or from GitHub, and accepts
  only certificate authorities the machine knows,
- writes the file below its own folder in Program Files, compares it there,
  unpacks and starts it from there, with an environment of its own,
- refuses a version that is not newer, except for drivers, where the
  package's script leaves newer ones alone.

It is a native program, so no setting of a user makes it load a library.
Its log is `%ProgramFiles%\Rockchip Tools App\logs\update.log`.

## When something fails

- Before the install step nothing has changed, and Cancel works.
- Drivers: what the failed install added to the driver store is taken out
  again. Only packages that were not there before and that are part of the
  update go; one that a service already points at stays. The old drivers
  stay in the store all the time.
- Tools: the old files are saved first and installed again.
- Rockchip Tools: a new version has to show its window once. If it does not
  within 90 seconds, the starter runs the version before it.

## Firmware

The window shows the running and the newest version. Writing from Windows is
behind a switch that is off, and works only with a signed list. Then
`rockchip-firmware-update.exe` of woa-rockchip does it: it checks the board,
the image and the partition table, saves the old firmware and leaves the
settings and the partitions alone. The ROCK 4D has its firmware in SPI flash
and is updated from a PC.
