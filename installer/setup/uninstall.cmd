@echo off
rem uninstall.cmd [/quiet] - for scripts that knew the older bundle: it had its
rem uninstaller here. uninstall.exe does the work.
rem
rem Copyright (c) 2026 Ga Hing Woo
rem SPDX-License-Identifier: GPL-2.0-only
if /i "%~1"=="/quiet" (start "" /wait "%~dp0..\uninstall.exe" /S) else (start "" /wait "%~dp0..\uninstall.exe")
