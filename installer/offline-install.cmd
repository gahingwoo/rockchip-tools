@echo off
rem offline-install.cmd - put Rockchip Tools into a Windows that is not running:
rem an image applied to a disk (from WinPE), or a mounted install.wim. It needs
rem cmd, xcopy and reg only: WinPE has no PowerShell.
rem
rem   offline-install.cmd W:\           W:\ holds the new Windows (W:\Windows)
rem   offline-install.cmd W:\ /hook     also let that Windows' SetupComplete.cmd
rem                                     call the first-boot step
rem
rem It copies this folder to W:\Program Files\Rockchip Tools and writes the entry
rem in Settings, Apps. The first-boot step does the rest, as SYSTEM:
rem   call "%%ProgramFiles%%\Rockchip Tools\setup\firstboot.cmd"
rem docs/offline-install.md is the interface.
rem
rem Exit code: 0 done, 1 usage, 2 no Windows there or this folder is not
rem complete, 3 copying or the registry failed.
rem
rem Copyright (c) 2026 Ga Hing Woo
rem SPDX-License-Identifier: GPL-2.0-only
setlocal enableextensions disabledelayedexpansion
set "HERE=%~dp0"
set "T=%~1"
if "%T%"=="" goto :usage
if "%T:~-1%"=="\" set "T=%T:~0,-1%"
if not exist "%T%\Windows\System32\config\SOFTWARE" (
  echo No Windows at %T%\ ^(no %T%\Windows\System32\config\SOFTWARE^).
  exit /b 2
)
set VER=
set NUM=
if exist "%HERE%tools\setup\version.txt" set /p VER=<"%HERE%tools\setup\version.txt"
if exist "%HERE%tools\setup\number.txt" set /p NUM=<"%HERE%tools\setup\number.txt"
if not defined VER goto :incomplete
for %%f in (RockchipTools.exe rktool-helper.exe tools\setup\app-setup.ps1 tools\setup\firstboot.cmd tools\root\RockchipTools.exe tools\root\uninstall.exe) do if not exist "%HERE%%%f" goto :incomplete

set "D=%T%\Program Files\Rockchip Tools"
echo Copying Rockchip Tools %VER% to %D%.
if exist "%D%" rmdir /s /q "%D%"
if exist "%D%" goto :fail
xcopy "%HERE%." "%D%\versions\%VER%\" /e /i /q /y /h >nul || goto :fail
xcopy "%HERE%tools\root\*" "%D%\" /i /q /y >nul || goto :fail
xcopy "%HERE%tools\setup" "%D%\setup\" /e /i /q /y >nul || goto :fail
> "%D%\app.json" echo {"current":"%VER%","previous":null,"id":"offline"}
if errorlevel 1 goto :fail

echo Writing the registry of %T%\Windows.
reg load HKLM\RKTOOLSOFF "%T%\Windows\System32\config\SOFTWARE" >nul || goto :fail
set K=HKLM\RKTOOLSOFF
set U=%K%\Microsoft\Windows\CurrentVersion\Uninstall\RockchipTools
set E=0
reg add "%K%\RK3576" /v InstallDir /t REG_EXPAND_SZ /d "%%ProgramFiles%%\Rockchip Tools" /f >nul || set E=1
reg add "%K%\RK3576" /v FirstBootPending /t REG_DWORD /d 1 /f >nul || set E=1
reg add "%U%" /v DisplayName /t REG_SZ /d "Rockchip Tools" /f >nul || set E=1
reg add "%U%" /v DisplayVersion /t REG_SZ /d "%VER%" /f >nul || set E=1
reg add "%U%" /v Number /t REG_SZ /d "%NUM%" /f >nul || set E=1
reg add "%U%" /v Publisher /t REG_SZ /d "gahingwoo" /f >nul || set E=1
reg add "%U%" /v InstallLocation /t REG_EXPAND_SZ /d "%%ProgramFiles%%\Rockchip Tools" /f >nul || set E=1
reg add "%U%" /v DisplayIcon /t REG_EXPAND_SZ /d "%%ProgramFiles%%\Rockchip Tools\RockchipTools.exe" /f >nul || set E=1
reg add "%U%" /v UninstallString /t REG_EXPAND_SZ /d "\"%%ProgramFiles%%\Rockchip Tools\uninstall.exe\"" /f >nul || set E=1
reg add "%U%" /v QuietUninstallString /t REG_EXPAND_SZ /d "\"%%ProgramFiles%%\Rockchip Tools\uninstall.exe\" /S" /f >nul || set E=1
reg add "%U%" /v NoModify /t REG_DWORD /d 1 /f >nul || set E=1
reg add "%U%" /v NoRepair /t REG_DWORD /d 1 /f >nul || set E=1
reg delete "%K%\Microsoft\Windows\CurrentVersion\Uninstall\RK3576Tools" /f >nul 2>&1
reg unload HKLM\RKTOOLSOFF >nul || set E=1
if not "%E%"=="0" goto :fail

if /i not "%~2"=="/hook" goto :done
if not exist "%T%\Windows\Setup\Scripts" mkdir "%T%\Windows\Setup\Scripts"
if not exist "%T%\Windows\Setup\Scripts\SetupComplete.cmd" echo @echo off> "%T%\Windows\Setup\Scripts\SetupComplete.cmd"
echo call "%%ProgramFiles%%\Rockchip Tools\setup\firstboot.cmd">> "%T%\Windows\Setup\Scripts\SetupComplete.cmd"
if errorlevel 1 goto :fail
echo SetupComplete.cmd calls the first-boot step.
:done
echo Rockchip Tools %VER% put into %T%\.
exit /b 0

:usage
echo usage: %~nx0 ^<windows root, e.g. W:\^> [/hook]
exit /b 1

:incomplete
echo This folder is not complete. Unpack the whole zip.
exit /b 2

:fail
reg unload HKLM\RKTOOLSOFF >nul 2>&1
echo offline install failed.
exit /b 3
