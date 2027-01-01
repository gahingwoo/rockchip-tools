# User guide

English | [简体中文](use.zh-CN.md)

## Install

Download `rockchip-tools-<version>-windows-arm64-setup.exe` from the
[releases](https://github.com/gahingwoo/rockchip-tools/releases) and run it.
Nothing else is needed. An older Rockchip Tools, also one that Maskrom Studio
installed, is replaced; the monitor keeps its place and settings.

- **Repair**: run the same setup program again.
- **Uninstall**: Settings, Apps, Rockchip Tools. Drivers and models stay.
- **An older version**: uninstall the newer one first. The setup program
  refuses to go back by itself.
- Do not install an old bundle (`rk3576-tools-arm64-*.zip`) over it. If that
  happened, run the setup program again.

### The SmartScreen warning

The files have no code signing certificate, so Windows says "Windows protected
your PC". That says nothing about the file, only that Windows does not know who
made it. To be sure you have the right file, compare it with `SHA256SUMS` of
the same release:

    certutil -hashfile rockchip-tools-<version>-windows-arm64-setup.exe SHA256

Then choose **More info**, **Run anyway**.

## What each board gets

| | TaishanPi 1M | TaishanPi 3M | CM5-IO | ROCK 4D | TaishanPi 4M |
|---|---|---|---|---|---|
| State, temperatures, diagnostics | yes | yes | yes | yes | yes |
| Update of the drivers | yes | yes | yes | yes | yes |
| Graphics driver | yes | yes | yes | yes | yes |
| NPU driver and NPU tools (language models) | no | yes | yes | yes | yes |
| Fix Wi-Fi | yes | yes | yes | no | yes |
| Monitor | yes | yes | yes | yes | yes |
| New firmware shown | yes | yes | yes | yes | yes |

Other RK3588 boards get the drivers of the chip, without firmware. On a
computer that is no Rockchip board the program opens and shows what it can.

## Another RK3588 board

A ROCK 5B, Orange Pi 5, NanoPC-T6 or any other RK3588 or RK3588S board with
Windows 11 on ARM64:

1. Install Rockchip Tools and open **Overview**. A card has the name of your board
   and says whether its firmware has a GPU and a video decoder.
2. Sometimes one thing comes first: test signing, hibernation or Secure Boot. The card
   has a button for it, or says where it is in the firmware settings. After a restart
   for test signing the window opens again by itself.
3. Fit a heatsink. Read the line about the way back, then choose **Set up** or
   **Install the drivers**.
4. Choose **Restart Windows**. Afterwards the card says whether the GPU works.

| Your firmware | What you get |
|---|---|
| has the GPU, as [ours](https://github.com/gahingwoo/edk2-rk3588/releases/latest) | GPU at full speed, video decoder, USB 2.0 ports (Windows 11 24H2 or later), and the NPU where the firmware has it |
| has none | nothing to flash: Windows gets the GPU and the video decoder from a small table. 3D at about half speed, no NPU, no protection against overheating. Hibernation and fast startup stay off |

**Take it out again** on the same card removes what was installed, with the next
restart. If Windows shows no picture after the table was set up: switch the power off
and on until Automatic Repair opens, and delete `Windows\System32\acpitabl.dat` in its
command prompt.

We test this on the TaishanPi 4M; other boards have the same chip, and we have
not run them. When there is only a link on the card, the function is turned off for
now and the page behind it has the steps by hand.

## Updates

**Check now** asks GitHub, **Update all** installs. The program shows what will
change first, and Windows asks for administrator rights.

New drivers, the graphics driver too, are only prepared. They start with the
next restart of Windows. Until then do not turn devices off or on in Device
Manager: the picture can hang.

Firmware is shown, not written. Write it from a PC with
[Maskrom Studio](https://github.com/gahingwoo/maskrom-studio).

### Without access to GitHub

The versions and checksums come from `api.github.com`. There is no signed list
on other servers yet, so without that address the program cannot update
anything, also with a mirror. A mirror in the settings only helps when
`api.github.com` works and the download from `github.com` is slow or blocked.

Then get the files in another way, for example on another computer:

- Rockchip Tools: the setup program, run it.
- Drivers: `rockchip-drivers-arm64-<version>.zip` of
  [woa-rockchip](https://github.com/gahingwoo/woa-rockchip/releases). Unpack it
  and run `install.cmd /online <board>` as administrator, then restart. `<board>`
  is `tspi1m`, `tspi3m`, `tspi4m`, `cm5io` or `rock4d`.

Compare each file with the SHA-256 on the release page.

## SSH page

- **Let other computers log in with SSH** turns the SSH server on or off. When it
  is missing, Windows downloads it first. The page then shows the command for
  the other computer.
- **Fix SSH** is for when another computer cannot connect. It starts the server,
  opens the firewall and mends missing or damaged files. A configuration the
  server does not take is kept as `sshd_config.bad`.
- **Log in with a password** can be turned off once a public key is added. Keys
  work for the administrators of this Windows.

## Help page

- **Fix Wi-Fi** looks for a missing driver, missing firmware files and a device
  that does not start, and puts it right. It needs a network (a cable) or a USB
  stick with the files when firmware files are missing.
- **Self-test** is there when Maskrom Studio installed Windows.
- **Collect diagnostics** saves one zip on the desktop. Nothing is sent. It
  has a report, the logs, the events of the System log that matter for drivers
  (14 days, `events.txt`), the names of the crash dumps and the EDID of the
  monitors without serial numbers. The names of the computer, accounts and
  Wi-Fi networks, addresses and serial numbers are replaced with `<computer>`,
  `<user1>`, `<mac1>` and so on. Something can be left: look through it before
  you publish it.
- **Include the complete System log and crash dumps** adds `System.evtx` and
  the small dumps, and replaces nothing. Give that file to people you trust; do
  not publish it. Windows shows the dumps to administrators only: for those run
  `rktool diagnostics --full` as administrator.

## NPU page

Whether the NPU works and what to do when it does not, the language models on this disk, and how fast each one is.
It installs Charsiu Desktop, or opens charsiu on the command line. **Test speed** takes one to two minutes the first time with a model. **Delete** takes the model and its cache away.

**For other programs**: turn the service on, and programs that take an OpenAI address can use the model. Put in
`http://127.0.0.1:11434/v1` and any key. Only this computer can reach it. It ends when you sign out.

## Monitor page

It has the settings of the monitor: where the small view is, whether clicks go
through it, how opaque its background is, headphones, start with Windows. The readings are in the monitor
itself.

## Hardware page

Settings of the graphics driver: display, video and graphics. It shows those that fit the board, and is not in the
list when there are none. Choose, press **Save changes** and restart Windows. **Back to the defaults** takes your choices
out again.

After a change of a display setting, Windows asks after the restart whether you want to keep it. Without an answer
within 30 seconds the old settings come back and Windows restarts once more. If there is no picture at all, switch the
board off and on again: that also brings them back.

Below the settings the page says whether the NPU works, and which driver it has.

## Language

*Settings and about* at the bottom left: the language of Windows, English or
Simplified Chinese. It changes when the program starts again.

## Monitor

It starts at sign-in. Right-click its icon in the tray for the settings: on the
desktop, always on top, or only when opened.
