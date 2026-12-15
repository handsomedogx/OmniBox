Unicode true
RequestExecutionLevel user
!include "LogicLib.nsh"
!include "FileFunc.nsh"
!include "WordFunc.nsh"
!include "x64.nsh"
!include "nsDialogs.nsh"
!include "WinMessages.nsh"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APPID}"
Name "OmniBox ${VERSION}"
Caption "OmniBox   ·   安装"
BrandingText "OmniBox   v${VERSION}   /   Windows x64"
OutFile "${OUTPUT}"
Icon "..\Assets\OmniBox.ico"
UninstallIcon "..\Assets\OmniBox.ico"
InstallDir "$LOCALAPPDATA\Programs\${APPID}"
SetCompressor /SOLID lzma
SetCompressorDictSize 32
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "OmniBox"
VIAddVersionKey "FileDescription" "OmniBox 安装程序"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "OmniBox"
AutoCloseWindow true
ShowInstDetails nevershow
ShowUninstDetails nevershow
Var Old
Var Action
Var DesktopCheck
Var DesktopOpt
Var LaunchCheck
Var Launch
Page custom Welcome Options
Page instfiles
UninstPage uninstConfirm
UninstPage instfiles
LoadLanguageFile "${NSISDIR}\Contrib\Language files\SimpChinese.nlf"
UninstallText "将移除 OmniBox 和快捷方式，保留个人设置、任务记录、媒体组件和模型。"
Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP|MB_OK "请使用 64 位 Windows。" /SD IDOK
    SetErrorLevel 11
    Abort
  ${EndIf}
  SetShellVarContext current
  SetRegView 64
  StrCpy $INSTDIR "$LOCALAPPDATA\Programs\${APPID}"
  StrCpy $DesktopOpt 1
  StrCpy $Action "立即安装"
  ReadRegStr $Old HKCU "${KEY}" "DisplayVersion"
  ${If} ${FileExists} "$INSTDIR\OmniBox.exe"
    ${GetFileVersion} "$INSTDIR\OmniBox.exe" $0
    ${If} $0 != ""
      ${VersionCompare} "$0" "$Old" $1
      ${If} $1 == 1
        StrCpy $Old $0
      ${EndIf}
    ${EndIf}
  ${EndIf}
  ${If} $Old != ""
    ${VersionCompare} "$Old" "${VERSION}" $0
    ${If} $0 == 1
      MessageBox MB_ICONSTOP|MB_OK "本机已安装更高版本 v$Old，已取消安装。" /SD IDOK
      SetErrorLevel 12
      Abort
    ${ElseIf} $0 == 0
      StrCpy $Action "修复安装"
    ${Else}
      StrCpy $Action "立即升级"
    ${EndIf}
    ${IfNot} ${FileExists} "$DESKTOP\${APPID}.lnk"
      StrCpy $DesktopOpt 0
    ${EndIf}
  ${EndIf}
FunctionEnd
Function Welcome
  nsDialogs::Create 1018
  Pop $0
  ${NSD_CreateIcon} 4u 9u 36 36 ""
  Pop $1
  ${NSD_SetIconFromInstaller} $1 $2
  ${NSD_CreateLabel} 38u 9u 248u 21u "OmniBox   v${VERSION}"
  Pop $1
  CreateFont $3 "Microsoft YaHei UI" 15 600
  SendMessage $1 ${WM_SETFONT} $3 1
  StrCpy $4 "本地工具箱   ·   仅安装到当前用户"
  ${If} $Old != ""
    StrCpy $4 "已安装 v$Old    ·    保留设置和任务记录"
  ${EndIf}
  ${NSD_CreateLabel} 39u 32u 250u 14u "$4"
  Pop $1
  ${NSD_CreateLabel} 6u 58u 286u 26u "安装位置$\r$\n$INSTDIR"
  Pop $1
  ${NSD_CreateCheckbox} 6u 91u 260u 14u "创建桌面快捷方式"
  Pop $DesktopCheck
  ${NSD_SetState} $DesktopCheck $DesktopOpt
  ${NSD_CreateCheckbox} 6u 111u 260u 14u "安装完成后启动 OmniBox"
  Pop $LaunchCheck
  ${NSD_Check} $LaunchCheck
  GetDlgItem $1 $HWNDPARENT 1
  SendMessage $1 ${WM_SETTEXT} 0 "STR:$Action"
  nsDialogs::Show
FunctionEnd
Function Options
  ${NSD_GetState} $DesktopCheck $DesktopOpt
  ${NSD_GetState} $LaunchCheck $Launch
FunctionEnd
!macro CheckRunning
  ${If} ${FileExists} "$INSTDIR\OmniBox.exe"
    ClearErrors
    FileOpen $0 "$INSTDIR\OmniBox.exe" a
    ${If} ${Errors}
      MessageBox MB_ICONSTOP|MB_OK "程序正在使用或不可写。请退出 OmniBox 后重试。" /SD IDOK
      SetErrorLevel 13
      Abort
    ${EndIf}
    FileClose $0
  ${EndIf}
!macroend
Section
  !insertmacro CheckRunning
  SetOutPath "$INSTDIR"
  File /r "${SOURCE}\*.*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\${APPID}.lnk" "$INSTDIR\OmniBox.exe"
  ${If} $DesktopOpt == 1
    CreateShortcut "$DESKTOP\${APPID}.lnk" "$INSTDIR\OmniBox.exe"
  ${ElseIf} $Old != ""
    Delete "$DESKTOP\${APPID}.lnk"
  ${EndIf}
  WriteRegStr HKCU "${KEY}" "DisplayName" "${APPID}"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\OmniBox.exe"
  WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
  ${If} $Launch == 1
    Exec '"$INSTDIR\OmniBox.exe"'
  ${EndIf}
SectionEnd
Section "Uninstall"
  SetShellVarContext current
  SetRegView 64
  !insertmacro CheckRunning
  ReadRegStr $0 HKCU "${KEY}" "InstallLocation"
  ${If} $0 != $INSTDIR
    SetErrorLevel 14
    Abort
  ${EndIf}
  Delete "$SMPROGRAMS\${APPID}.lnk"
  Delete "$DESKTOP\${APPID}.lnk"
  !include "${MANIFEST}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${KEY}"
SectionEnd
