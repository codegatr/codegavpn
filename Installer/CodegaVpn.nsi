Unicode true
!include "MUI2.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"

!ifndef PAYLOAD
  !error "PAYLOAD is required."
!endif
!ifndef OUTPUT
  !error "OUTPUT is required."
!endif
!ifndef APP_ICON
  !error "APP_ICON is required."
!endif
!ifndef APP_VERSION
  !error "APP_VERSION is required."
!endif

!ifndef RELEASE_LABEL
  !define RELEASE_LABEL "${APP_VERSION}"
!endif

!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\CODEGA.VPN"
Name "CODEGA VPN"
OutFile "${OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\CODEGA VPN"
InstallDirRegKey HKCU "${UNINSTALL_KEY}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
SetCompressorDictSize 16
SetOverwrite on
CRCCheck force
BrandingText "CODEGA"
VIProductVersion "${APP_VERSION}.0"
VIAddVersionKey /LANG=1055 "ProductName" "CODEGA VPN"
VIAddVersionKey /LANG=1055 "FileDescription" "CODEGA VPN Windows Kurulumu"
VIAddVersionKey /LANG=1055 "CompanyName" "CODEGA"
VIAddVersionKey /LANG=1055 "LegalCopyright" "CODEGA"
VIAddVersionKey /LANG=1055 "FileVersion" "${APP_VERSION}"
VIAddVersionKey /LANG=1055 "ProductVersion" "${RELEASE_LABEL}"

!define MUI_ABORTWARNING
!define MUI_ICON "${APP_ICON}"
!define MUI_UNICON "${APP_ICON}"
!define MUI_FINISHPAGE_RUN "$INSTDIR\CODEGA-VPN.exe"
!define MUI_FINISHPAGE_RUN_NOTCHECKED
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH
!insertmacro MUI_LANGUAGE "Turkish"

Var Updating
Var PortableUpdate

!macro RequireClosed
  System::Call 'kernel32::OpenMutexW(i 0x00100000, i 0, w "Local\CODEGA-VPN-Browser") p.r0'
  ${If} $0 != 0
    System::Call 'kernel32::CloseHandle(p r0)'
    IfSilent +2
    MessageBox MB_OK|MB_ICONEXCLAMATION "Devam etmek için bildirim alanındaki CODEGA VPN simgesine sağ tıklayıp Çıkış seçeneğini seçin."
    SetErrorLevel 5
    Abort
  ${EndIf}
!macroend

Function .onInit
  ${IfNot} ${IsNativeAMD64}
    MessageBox MB_OK|MB_ICONSTOP "Bu paket Windows x64 içindir."
    Abort
  ${EndIf}
  ${IfNot} ${AtLeastWin10}
    MessageBox MB_OK|MB_ICONSTOP "CODEGA VPN için Windows 10 veya daha yeni bir sürüm gerekiyor."
    Abort
  ${EndIf}
  SetShellVarContext current
  SetRegView 64
  ${GetParameters} $R0
  ${GetOptions} $R0 "/CODEGAWAIT=" $R1
  ${IfNot} ${Errors}
    StrCpy $Updating 1
    ${GetOptions} $R0 "/CODEGAPORTABLE" $R2
    ${IfNot} ${Errors}
      StrCpy $PortableUpdate 1
    ${EndIf}
  ${EndIf}
FunctionEnd

Section "CODEGA VPN"
  SectionIn RO
  SetOutPath "$INSTDIR"
  ClearErrors
  File /oname=CODEGA-VPN.pending.exe "${PAYLOAD}\CODEGA-VPN.exe"
  ${If} ${Errors}
    Delete "$INSTDIR\CODEGA-VPN.pending.exe"
    MessageBox MB_OK|MB_ICONSTOP "CODEGA VPN dosyası yazılamadı."
    SetErrorLevel 5
    Abort
  ${EndIf}
  ClearErrors
  ExecWait '$\"$INSTDIR\CODEGA-VPN.pending.exe$\" --prepare-update $\"$INSTDIR\CODEGA-VPN.exe$\"' $1
  ${If} ${Errors}
    StrCpy $1 5
  ${EndIf}
  ${If} $1 == 10
    StrCpy $Updating 1
  ${ElseIf} $1 != 0
    Delete "$INSTDIR\CODEGA-VPN.pending.exe"
    MessageBox MB_OK|MB_ICONSTOP "Çalışan CODEGA VPN kopyası güncellemeye hazırlanamadı. Mevcut dosya korunuyor." /SD IDOK
    SetErrorLevel 5
    Abort
  ${EndIf}
  System::Call 'kernel32::MoveFileExW(w "$INSTDIR\CODEGA-VPN.pending.exe", w "$INSTDIR\CODEGA-VPN.exe", i 0x9) i.r0'
  ${If} $0 == 0
    Delete "$INSTDIR\CODEGA-VPN.pending.exe"
    MessageBox MB_OK|MB_ICONSTOP "CODEGA VPN dosyası değiştirilemedi. Mevcut dosya korunuyor."
    SetErrorLevel 5
    Abort
  ${EndIf}
  SetOutPath "$INSTDIR\Licenses"
  File "${PAYLOAD}\Licenses\*.txt"
  SetOutPath "$INSTDIR"
  ${If} $PortableUpdate != 1
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  CreateDirectory "$SMPROGRAMS\CODEGA VPN"
  CreateShortcut "$SMPROGRAMS\CODEGA VPN\CODEGA VPN.lnk" "$INSTDIR\CODEGA-VPN.exe"
  CreateShortcut "$SMPROGRAMS\CODEGA VPN\CODEGA VPN Kaldır.lnk" "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "CODEGA VPN"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${RELEASE_LABEL}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "CODEGA"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\CODEGA-VPN.exe,0"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '$\"$INSTDIR\Uninstall.exe$\"'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '$\"$INSTDIR\Uninstall.exe$\" /S'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
  ${EndIf}
SectionEnd

Section /o "Masaüstü kısayolu"
  CreateShortcut "$DESKTOP\CODEGA VPN.lnk" "$INSTDIR\CODEGA-VPN.exe"
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "DesktopShortcut" 1
SectionEnd

Function .onInstSuccess
  ${If} $Updating == 1
    Exec '$\"$INSTDIR\CODEGA-VPN.exe$\"'
  ${EndIf}
FunctionEnd

Function un.onInit
  SetShellVarContext current
  SetRegView 64
  !insertmacro RequireClosed
FunctionEnd

Section "Uninstall"
  IfFileExists "$INSTDIR\CODEGA-VPN.exe" 0 +2
  ExecWait '$\"$INSTDIR\CODEGA-VPN.exe$\" --restore-discord-update'
  ReadRegDWORD $0 HKCU "${UNINSTALL_KEY}" "DesktopShortcut"
  ${If} $0 == 1
    Delete "$DESKTOP\CODEGA VPN.lnk"
  ${EndIf}
  Delete "$SMPROGRAMS\CODEGA VPN\CODEGA VPN.lnk"
  Delete "$SMPROGRAMS\CODEGA VPN\CODEGA VPN Kaldır.lnk"
  RMDir "$SMPROGRAMS\CODEGA VPN"
  Delete "$INSTDIR\Licenses\SHROUDLY-LICENSE.txt"
  Delete "$INSTDIR\Licenses\SING-BOX-NOTICE.txt"
  Delete "$INSTDIR\Licenses\SING-BOX-GPL-3.0.txt"
  Delete "$INSTDIR\Licenses\NETWORK-SOURCE.txt"
  Delete "$INSTDIR\Licenses\Microsoft.NETCore.App.Runtime.win-x64-LICENSE.TXT"
  Delete "$INSTDIR\Licenses\Microsoft.NETCore.App.Runtime.win-x64-THIRD-PARTY-NOTICES.TXT"
  Delete "$INSTDIR\Licenses\Microsoft.WindowsDesktop.App.Runtime.win-x64-LICENSE.txt"
  Delete "$INSTDIR\Licenses\Microsoft.WindowsDesktop.App.Runtime.win-x64-THIRD-PARTY-NOTICES.TXT"
  RMDir "$INSTDIR\Licenses"
  Delete "$INSTDIR\CODEGA-VPN.exe"
  Delete "$INSTDIR\Uninstall.exe"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
  RMDir "$INSTDIR"
SectionEnd
