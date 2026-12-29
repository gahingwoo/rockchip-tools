; SPDX-License-Identifier: GPL-2.0-only
; The setup program of Rockchip Tools.
;   makensis /DVERSION=0.1.0-ci.1 /DNUMBER=0.1.0.1 /DARCH=arm64 /DSOURCE=folder
;            /DOUTFILE=setup.exe [/DUNINSTALLER=copy of uninstall.exe] rockchip-tools.nsi
;
;   setup.exe /S            without questions; again: a repair
;   setup.exe /KEEPCLOSED   does not start the monitor (it starts at the next sign-in)
;   uninstall.exe /S
; Exit code: 0 done, 1 or 2 stopped by the user, 3 not for this Windows,
; 4 the old version is in use, 5 copying failed, 6 a newer version is installed,
; 7 the program is there, but a part of the setup failed (see the log).
;
; The folder is fixed: the helper asks for administrator rights and runs only
; from Program Files, where a normal user cannot replace it.
; setup\app-setup.ps1 does everything besides the files.

Unicode true
SetCompressor /SOLID lzma
RequestExecutionLevel admin
; Else its pages and messages are blurred on a screen with scaling.
ManifestDPIAware true
!include MUI2.nsh
!include LogicLib.nsh
!include WinVer.nsh
!include x64.nsh
!include FileFunc.nsh
!include WordFunc.nsh

!define NAME "Rockchip Tools"
!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\RockchipTools"
!define LOG "$APPDATA\Rockchip Tools\setup.log"

Name "${NAME}"
OutFile "${OUTFILE}"
InstallDir "$PROGRAMFILES64\${NAME}"
BrandingText " "
ShowInstDetails nevershow
ShowUninstDetails nevershow
; The zip for offline-install.cmd needs the uninstaller as a file.
!ifdef UNINSTALLER
!uninstfinalize 'copy /y /b "%1" "${UNINSTALLER}"' = 0
!endif

!define MUI_ABORTWARNING
!define MUI_ICON "..\resources\icons\rockchip-tools.ico"
!define MUI_UNICON "${MUI_ICON}"
!define MUI_WELCOMEPAGE_TEXT "$(Welcome)"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_NOAUTOCLOSE
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_FUNCTION StartWindow
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "SimpChinese"

LangString Welcome ${LANG_ENGLISH} "This installs Rockchip Tools ${VERSION}: the state of the board, updates, fixes, and the monitor on the desktop.$\r$\n$\r$\nAn older version, also one that Maskrom Studio installed, is replaced. The settings of the monitor stay.$\r$\n$\r$\nClick Install to go on."
LangString Welcome ${LANG_SIMPCHINESE} "将安装 Rockchip Tools ${VERSION}：查看开发板状态、更新、修复，以及桌面上的监视器。$\r$\n$\r$\n旧版本（包括 Maskrom Studio 安装的）会被替换，监视器的设置会保留。$\r$\n$\r$\n点击“安装”继续。"
LangString OldWindows ${LANG_ENGLISH} "Windows 10 version 2004 (build 19041) or later is needed."
LangString OldWindows ${LANG_SIMPCHINESE} "需要 Windows 10 2004（内部版本 19041）或更高版本。"
LangString WrongArch ${LANG_ENGLISH} "This setup program is for Windows on ARM64."
LangString WrongArch ${LANG_SIMPCHINESE} "这个安装程序用于 ARM64 版 Windows。"
LangString InUse ${LANG_ENGLISH} "The old version is still in use. Close Rockchip Tools and try again. Nothing was changed."
LangString InUse ${LANG_SIMPCHINESE} "旧版本仍在使用。请关闭 Rockchip Tools 后重试。未做任何改动。"
LangString CopyFailed ${LANG_ENGLISH} "The files could not be written. Is there enough free space?"
LangString CopyFailed ${LANG_SIMPCHINESE} "无法写入文件。磁盘空间是否足够？"
LangString Newer ${LANG_ENGLISH} "A newer version of Rockchip Tools is installed ($1). This setup program has ${VERSION}. To go back to it, uninstall the newer one first."
LangString Newer ${LANG_SIMPCHINESE} "已经安装了更新的 Rockchip Tools（$1），这个安装程序的版本是 ${VERSION}。要换回旧版本，请先卸载新版本。"
LangString Partly ${LANG_ENGLISH} "Rockchip Tools is installed, but the monitor could not be set up. Restart Windows and run this again. Log: ${LOG}"
LangString Partly ${LANG_SIMPCHINESE} "Rockchip Tools 已安装，但监视器没有设置成功。请重启 Windows 后再运行一次。日志：${LOG}"

!macro CloseApp
  ; The graphics guard runs in the first minutes after a start.
  nsExec::Exec '"$SYSDIR\schtasks.exe" /end /tn "\Rockchip Tools\Graphics guard"'
  Pop $0
  ${If} $0 == 0
    Sleep 1000
  ${EndIf}
  nsExec::Exec '"$SYSDIR\taskkill.exe" /im RockchipTools.exe'
  Pop $0
  ${If} $0 == 0
    Sleep 2000
    nsExec::Exec '"$SYSDIR\taskkill.exe" /f /im RockchipTools.exe'
    Pop $0
    Sleep 500
  ${EndIf}
!macroend

; app-setup.ps1 in the PowerShell of this machine; $0 is its exit code.
; Sysnative: this is a 32 bit program, for which System32 is another folder.
!macro AppSetup SCRIPT ARGUMENTS
  StrCpy $0 "$WINDIR\Sysnative\WindowsPowerShell\v1.0\powershell.exe"
  ${IfNot} ${FileExists} "$0"
    StrCpy $0 "$SYSDIR\WindowsPowerShell\v1.0\powershell.exe"
  ${EndIf}
  nsExec::Exec '"$0" -NoProfile -ExecutionPolicy Bypass -File "${SCRIPT}" ${ARGUMENTS}'
  Pop $0
!macroend

Function .onInit
  SetRegView 64
  SetShellVarContext all
  StrCpy $INSTDIR "$PROGRAMFILES64\${NAME}"
  ${IfNot} ${AtLeastBuild} 19041
    MessageBox MB_ICONSTOP "$(OldWindows)" /SD IDOK
    SetErrorLevel 3
    Quit
  ${EndIf}
!if "${ARCH}" == "arm64"
  ${IfNot} ${IsNativeARM64}
    MessageBox MB_ICONSTOP "$(WrongArch)" /SD IDOK
    SetErrorLevel 3
    Quit
  ${EndIf}
!endif
  ReadRegStr $0 HKLM "${ARP}" "Number"
  ReadRegStr $1 HKLM "${ARP}" "DisplayVersion"
  ${If} $0 != ""
    ${VersionCompare} "$0" "${NUMBER}" $2
    ${If} $2 == 1
      MessageBox MB_ICONSTOP "$(Newer)" /SD IDOK
      SetErrorLevel 6
      Quit
    ${EndIf}
  ${EndIf}
FunctionEnd

Function un.onInit
  SetRegView 64
  SetShellVarContext all
  StrCpy $INSTDIR "$PROGRAMFILES64\${NAME}"
FunctionEnd

; Through Explorer, so that the window does not get administrator rights.
Function StartWindow
  Exec '"$WINDIR\explorer.exe" "$INSTDIR\RockchipTools.exe"'
FunctionEnd

Section
  !insertmacro CloseApp
  ; The old version stays until the new one is there. A folder in use cannot
  ; be renamed, and then nothing has changed yet.
  RMDir /r "$INSTDIR\versions.old"
  ${If} ${FileExists} "$INSTDIR\versions\*.*"
    ClearErrors
    Rename "$INSTDIR\versions" "$INSTDIR\versions.old"
    ${If} ${Errors}
      MessageBox MB_ICONSTOP "$(InUse)" /SD IDOK
      SetErrorLevel 4
      Abort "$(InUse)"
    ${EndIf}
  ${EndIf}
  ClearErrors
  SetOutPath "$INSTDIR"
  File /r "${SOURCE}\*.*"
  WriteUninstaller "$INSTDIR\uninstall.exe"
  ${If} ${Errors}
    SetOutPath "$TEMP"
    RMDir /r "$INSTDIR\versions"
    ${If} ${FileExists} "$INSTDIR\versions.old\*.*"
      Rename "$INSTDIR\versions.old" "$INSTDIR\versions"
    ${EndIf}
    MessageBox MB_ICONSTOP "$(CopyFailed)" /SD IDOK
    SetErrorLevel 5
    Abort "$(CopyFailed)"
  ${EndIf}
  SetOutPath "$TEMP"
  RMDir /r "$INSTDIR\versions.old"

  StrCpy $1 ""
  ${GetParameters} $2
  ClearErrors
  ${GetOptions} "$2" "/KEEPCLOSED" $3
  ${IfNot} ${Errors}
    StrCpy $1 "-KeepClosed"
  ${EndIf}
  !insertmacro AppSetup "$INSTDIR\versions\${VERSION}\tools\setup\app-setup.ps1" "-Do Apply $1"
  ${If} $0 != 0
    MessageBox MB_ICONEXCLAMATION "$(Partly)" /SD IDOK
    SetErrorLevel 7
  ${EndIf}
SectionEnd

Section Uninstall
  !insertmacro CloseApp
  !insertmacro AppSetup "$INSTDIR\setup\app-setup.ps1" "-Do Remove"
  ; Also when PowerShell did not run: no entry without a program.
  DeleteRegKey HKLM "${ARP}"
  Delete "$SMPROGRAMS\Rockchip Tools.lnk"
  SetOutPath "$TEMP"
  RMDir /r "$INSTDIR"
SectionEnd
