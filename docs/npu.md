<!-- SPDX-License-Identifier: GPL-2.0-only -->
# The NPU page

For developers. `npu-page` of the control file opens it ([updates.md](updates.md#the-control-file)), on a board
whose NPU we have a driver for. The Hardware page then leaves its lines about the NPU out. On one computer, as administrator:

    reg add "HKLM\SOFTWARE\Rockchip Tools\Features" /v npu-page /t REG_DWORD /d 1 /f

| Part | Comes from |
|---|---|
| State, driver | the device of the service `rknpumcdm` or `rknpu`. Only when there is none, the list of all devices, which takes ten seconds after a start of Windows |
| Temperature | the thermal zone of the NPU; the RK3576 has none |
| Models | the `.gguf` files in charsiu's folder (`CHARSIU_MODELS`, `CHARSIU_HOME`, else `%LOCALAPPDATA%\charsiu\models`), each with its cache and step table |
| Delete | `charsiu rm -f MODEL` |
| Test speed | `charsiu run MODEL` with 64 tokens; the rate of its last line. No `staging` in that line: the CPU did it |
| Charsiu Desktop | installed here, as the Updates page does it (`update-charsiu` can close that), then opened. Since 0.4.3 it uses the service below when that is on. Opening an older one ends the service: one process at a time can use the NPU, and the second one waits |
| The command line | `charsiu` in a console |
| For other programs | `charsiu serve` in the background, on 127.0.0.1:11434 only (`CharsiuServer.cs`). `serve.txt` in `%LOCALAPPDATA%\\Rockchip Tools` has its process, `serve.log` what it said. Only that process is ended |

Delete and the test take a model of the list only, and not while `charsiu_run` or `charsiu_serve` runs.
