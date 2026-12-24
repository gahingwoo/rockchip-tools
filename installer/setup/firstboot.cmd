@echo off
rem firstboot.cmd - finish offline-install.cmd on the first start. Run it once
rem as SYSTEM, from %WINDIR%\Setup\Scripts\SetupComplete.cmd:
rem
rem   call "%ProgramFiles%\Rockchip Tools\setup\firstboot.cmd"
rem
rem It returns 0 also when something failed, so it never holds up Windows
rem setup. Log: %ProgramData%\Rockchip Tools\setup.log. Running it again, or
rem the setup program of Rockchip Tools, repairs what is missing.
rem
rem Copyright (c) 2026 Ga Hing Woo
rem SPDX-License-Identifier: GPL-2.0-only
setlocal
if not exist "%ProgramData%\Rockchip Tools" mkdir "%ProgramData%\Rockchip Tools"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0app-setup.ps1" -Do FirstBoot >> "%ProgramData%\Rockchip Tools\firstboot.log" 2>&1
exit /b 0
