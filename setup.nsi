Unicode true
!include "MUI2.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!define APP "Telvio IPTV Player"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\TelvioIPTV"
Name "${APP}"
OutFile "Telvio-IPTV-Player-Setup.exe"
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\TelvioIPTV"
SetCompressor zlib
!define MUI_ICON "src\TelvioIPTV\Assets\Logo.ico"
!define MUI_UNICON "src\TelvioIPTV\Assets\Logo.ico"
VIProductVersion "1.0.3.0"
VIAddVersionKey "ProductName" "${APP}"
VIAddVersionKey "FileDescription" "Telvio IPTV Player Setup"
VIAddVersionKey "FileVersion" "1.0.3"
VIAddVersionKey "LegalCopyright" "© 2026 TelvioIPTV"
VIAddVersionKey "CompanyName" "TelvioIPTV"
!define MUI_WELCOMEFINISHPAGE_BITMAP "welcome.bmp"
!define MUI_LANGDLL_WINDOWTITLE "Telvio IPTV Player"
!define MUI_LANGDLL_INFO "Тилни танланг / Выберите язык / Select language"
!define MUI_LANGDLL_ALLLANGUAGES
!define MUI_LANGDLL_ALWAYSSHOW
!define MUI_LANGDLL_REGISTRY_ROOT "HKCU"
!define MUI_LANGDLL_REGISTRY_KEY "Software\TelvioIPTV"
!define MUI_LANGDLL_REGISTRY_VALUENAME "InstallerLanguage"
InstallDirRegKey HKCU "${KEY}" "InstallLocation"
!insertmacro MUI_PAGE_WELCOME
!define MUI_LICENSEPAGE_CHECKBOX
!insertmacro MUI_PAGE_LICENSE "$(Terms)"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\TelvioIPTVPlayer.exe"
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGEEX "installer" "Uzbek"
!insertmacro MUI_LANGUAGE "Russian"
!insertmacro MUI_LANGUAGE "English"
LicenseLangString Terms ${LANG_UZBEK} "Terms\uz.txt"
LicenseLangString Terms ${LANG_RUSSIAN} "Terms\ru.txt"
LicenseLangString Terms ${LANG_ENGLISH} "Terms\en.txt"
LangString Desk ${LANG_UZBEK} "Иш столига ёрлиқ қўйиш"
LangString Desk ${LANG_RUSSIAN} "Ярлык на рабочем столе"
LangString Desk ${LANG_ENGLISH} "Desktop shortcut"
LangString SystemRequired ${LANG_UZBEK} "Дастур учун Windows 10 ёки Windows 11 керак."
LangString SystemRequired ${LANG_RUSSIAN} "Требуется Windows 10 или Windows 11."
LangString SystemRequired ${LANG_ENGLISH} "Windows 10 or Windows 11 is required."
LangString Notices ${LANG_UZBEK} "Лицензиялар"
LangString Notices ${LANG_RUSSIAN} "Лицензии"
LangString Notices ${LANG_ENGLISH} "Licenses"
Function un.onInit
 !insertmacro MUI_UNGETLANGUAGE
FunctionEnd
Function .onInit
 ${Unless} ${Silent}
  !insertmacro MUI_LANGDLL_DISPLAY
 ${EndUnless}
 ${IfNot} ${AtLeastWin10}
 MessageBox MB_OK "$(SystemRequired)"
 Abort
 ${EndIf}
FunctionEnd
Section "Telvio IPTV Player"
 SectionIn RO
 SetShellVarContext current
 IfFileExists "$INSTDIR\TelvioIPTVPlayer.exe" 0 doneCleanup
 IfFileExists "$INSTDIR\TelvioIPTVPlayer.deps.json" 0 doneCleanup
 ${If} ${RunningX64}
  !include "locales-x64.nsh"
 ${Else}
  !include "locales-x86.nsh"
 ${EndIf}
 doneCleanup:
 SetOutPath "$INSTDIR"
 ${If} ${RunningX64}
  File /r "${PAYLOAD_x64}\*"
 ${Else}
  File /r "${PAYLOAD_x86}\*"
 ${EndIf}
 WriteUninstaller "$INSTDIR\Uninstall.exe"
 CreateDirectory "$SMPROGRAMS\Telvio IPTV Player"
 CreateShortcut "$SMPROGRAMS\Telvio IPTV Player\Telvio IPTV Player.lnk" "$INSTDIR\TelvioIPTVPlayer.exe" "" "$INSTDIR\TelvioIPTVPlayer.exe" 0
 Delete "$SMPROGRAMS\Telvio IPTV Player\Licenses.lnk"
 Delete "$SMPROGRAMS\Telvio IPTV Player\Лицензиялар.lnk"
 Delete "$SMPROGRAMS\Telvio IPTV Player\Лицензии.lnk"
 CreateShortcut "$SMPROGRAMS\Telvio IPTV Player\$(Notices).lnk" "$INSTDIR\Licenses"
 Delete "$DESKTOP\Telvio IPTV.lnk"
 Delete "$SMPROGRAMS\Telvio IPTV\Telvio IPTV.lnk"
 Delete "$SMPROGRAMS\Telvio IPTV\Licenses.lnk"
 RMDir "$SMPROGRAMS\Telvio IPTV"
 Delete "$INSTDIR\TelvioIPTV.exe"
 Delete "$INSTDIR\TelvioIPTV.dll"
 Delete "$INSTDIR\TelvioIPTV.deps.json"
 Delete "$INSTDIR\TelvioIPTV.runtimeconfig.json"
 WriteRegStr HKCU "${KEY}" "Publisher" "TelvioIPTV"
 WriteRegStr HKCU "${KEY}" "DisplayName" "${APP}"
 WriteRegStr HKCU "${KEY}" "DisplayVersion" "1.0.3"
 WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\TelvioIPTVPlayer.exe,0"
 WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
 WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
 WriteRegDWORD HKCU "${KEY}" "NoModify" 1
 WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
SectionEnd
Section "$(Desk)"
 CreateShortcut "$DESKTOP\Telvio IPTV Player.lnk" "$INSTDIR\TelvioIPTVPlayer.exe" "" "$INSTDIR\TelvioIPTVPlayer.exe" 0
SectionEnd
Section "Uninstall"
 SetShellVarContext current
 Delete "$DESKTOP\Telvio IPTV Player.lnk"
 Delete "$SMPROGRAMS\Telvio IPTV Player\Telvio IPTV Player.lnk"
 Delete "$SMPROGRAMS\Telvio IPTV Player\Licenses.lnk"
 Delete "$SMPROGRAMS\Telvio IPTV Player\Лицензиялар.lnk"
 Delete "$SMPROGRAMS\Telvio IPTV Player\Лицензии.lnk"
 RMDir "$SMPROGRAMS\Telvio IPTV Player"
 ${If} ${RunningX64}
  !include "remove-x64.nsh"
 ${Else}
  !include "remove-x86.nsh"
 ${EndIf}
 Delete "$INSTDIR\Uninstall.exe"
 RMDir "$INSTDIR"
 DeleteRegKey HKCU "${KEY}"
SectionEnd
