<!-- SPDX-License-Identifier: GPL-2.0-only -->
# The Hardware page

For developers. The settings of `data/settings.json` ([fields](../data/settings.schema.md)) that fit the chip
and have a device with their driver, in the groups display, video and graphics.

## Opening a setting

Every setting is closed in the program. The page is in the list on the left while at least one
is open that fits the computer. A setting is a function of the control file, by its id
([updates.md](updates.md#the-control-file)), for everybody or for one board:

    "boards": { "tspi4m": { "open": [ { "function": "gpu.ddc_ci", "from": "0.1.4" } ] } }

On one computer, as administrator (0 closes it); then start the window again:

    reg add "HKLM\SOFTWARE\Rockchip Tools\Features" /v gpu.ddc_ci /t REG_DWORD /d 1 /f

Closing one only hides it: a value somebody has chosen stays in the registry.

## The NPU

Below the settings, to look at only: the state of the NPU's device as on the Drivers page, the version of its
driver, and how many cores the chip has. It is there when the NPU has a driver. The function is `hardware-npu`, closed in the program; the page is there for it alone too.

## What is shown and written

- **Default** comes from the file. `gpu.usbc_dp` has none: the driver decides by the board.
- **In force** is what the driver wrote below `Device Parameters\maliwddm` when it started
  (`in_force` in the file). Seven settings have it. For the others nothing is said.
- A setting that the driver does not read as it runs now is not shown (`not_with` in the file): with four
  displays at once, as on the TaishanPi 4M, those are five of the display group.
- "Save changes" writes all of them at once through the helper, which takes only ids and values
  of the file. Choosing the default deletes the value. "Back to the defaults" deletes those of
  the settings on the page.

## Display settings go back by themselves

1. The helper notes in `state\display-trial.json` what was there before, writes the change and
   makes the task `rockchip-tools-display-trial`, which runs `rktool-helper.exe settings trial` as SYSTEM
   at the start of Windows. When the task or one of the values cannot be written, all of the change
   goes back.
2. A few seconds after the sign-in that task opens the window, which asks "Keep these display settings?" for
   30 seconds. The answer goes through `HKCU\Software\Rockchip Tools\DisplayTrial`.
3. Without a yes the old values come back and Windows restarts, once. So it does when no window
   has asked 3 minutes after the sign-in.
4. Without any picture: switch the board off and on. The second start takes the change back
   at once.

`logs\update.log` has what was changed, kept and taken back.
