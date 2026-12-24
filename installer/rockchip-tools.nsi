; SPDX-License-Identifier: GPL-2.0-only
; The installer of the window and its helper.
;   makensis /DVERSION=0.1.0-ci.1 /DARCH=arm64 /DSOURCE=folder /DOUTFILE=setup.exe rockchip-tools.nsi
; Silent: setup.exe /S, and uninstall.exe /S.
; The folder is fixed: the helper asks for administrator rights and runs only
; from Program Files, where a normal user cannot replace it.

Unicode true
SetCompressor /SOLID lzma
RequestExecutionLevel admin
!include MUI2.nsh
!include LogicLib.nsh
!include WinVer.nsh
!include x64.nsh

!define NAME "Rockchip Tools App"
!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\RockchipToolsApp"

Name "Rockchip Tools"
OutFile "${OUTFILE}"
InstallDir "$PROGRAMFILES64\${NAME}"
BrandingText " "
ShowInstDetails nevershow
ShowUninstDetails nevershow

!define MUI_ABORTWARNING
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_NOAUTOCLOSE
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "SimpChinese"

LangString OldWindows ${LANG_ENGLISH} "Windows 10 version 2004 (build 19041) or later is needed."
LangString OldWindows ${LANG_SIMPCHINESE} "需要 Windows 10 2004（内部版本 19041）或更高版本。"
LangString WrongArch ${LANG_ENGLISH} "This package is for Windows on ARM64. Take the x64 package for this PC."
LangString WrongArch ${LANG_SIMPCHINESE} "这个安装包用于 ARM64 版 Windows。这台电脑请使用 x64 安装包。"
LangString InUse ${LANG_ENGLISH} "The old version is still in use. Close Rockchip Tools and try again."
LangString InUse ${LANG_SIMPCHINESE} "旧版本仍在使用。请关闭 Rockchip Tools 后重试。"

!macro CloseApp
  nsExec::Exec '"$SYSDIR\taskkill.exe" /im RockchipTools.exe'
  Pop $0
  ${If} $0 == 0
    Sleep 2000
    nsExec::Exec '"$SYSDIR\taskkill.exe" /f /im RockchipTools.exe'
    Pop $0
    Sleep 500
  ${EndIf}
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
FunctionEnd

Function un.onInit
  SetRegView 64
  SetShellVarContext all
  StrCpy $INSTDIR "$PROGRAMFILES64\${NAME}"
FunctionEnd

Section
  !insertmacro CloseApp
  ; Nothing of an older version stays between the files of this one. The
  ; helper's logs and saved firmware do.
  RMDir /r "$INSTDIR\versions"
  Delete "$INSTDIR\*.*"
  ${If} ${FileExists} "$INSTDIR\versions\*.*"
  ${OrIf} ${FileExists} "$INSTDIR\*.exe"
    MessageBox MB_ICONSTOP "$(InUse)" /SD IDOK
    SetErrorLevel 4
    Abort "$(InUse)"
  ${EndIf}
  ClearErrors
  SetOutPath "$INSTDIR"
  File /r "${SOURCE}\*.*"
  ${If} ${Errors}
    SetErrorLevel 5
    Abort
  ${EndIf}
  WriteUninstaller "$INSTDIR\uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Rockchip Tools.lnk" "$INSTDIR\RockchipTools.exe"
  WriteRegStr HKLM "${ARP}" "DisplayName" "${NAME}"
  WriteRegStr HKLM "${ARP}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKLM "${ARP}" "Publisher" "gahingwoo"
  WriteRegStr HKLM "${ARP}" "URLInfoAbout" "https://github.com/gahingwoo/rockchip-tools"
  WriteRegStr HKLM "${ARP}" "DisplayIcon" "$INSTDIR\RockchipTools.exe"
  WriteRegStr HKLM "${ARP}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${ARP}" "UninstallString" '"$INSTDIR\uninstall.exe"'
  WriteRegStr HKLM "${ARP}" "QuietUninstallString" '"$INSTDIR\uninstall.exe" /S'
  WriteRegDWORD HKLM "${ARP}" "NoModify" 1
  WriteRegDWORD HKLM "${ARP}" "NoRepair" 1
  SectionGetSize 0 $0
  WriteRegDWORD HKLM "${ARP}" "EstimatedSize" $0
SectionEnd

Section Uninstall
  !insertmacro CloseApp
  SetOutPath "$TEMP"
  Delete "$SMPROGRAMS\Rockchip Tools.lnk"
  RMDir /r "$INSTDIR"
  DeleteRegKey HKLM "${ARP}"
  ; The settings and logs of the user who uninstalls.
  SetShellVarContext current
  RMDir /r "$LOCALAPPDATA\${NAME}"
SectionEnd
