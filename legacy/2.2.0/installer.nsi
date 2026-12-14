; Task Edit installer (NSIS)
; Per-user install: no admin rights needed, installs under %LOCALAPPDATA%.

!define APPNAME "Task Edit"
!define APPEXE "TaskEdit.exe"
!define APPVERSION "2.2.0"
!define PUBLISHER "himareda778-pixel"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\TaskEdit"

Unicode true
Name "${APPNAME} ${APPVERSION}"
OutFile "TaskEdit-Setup-2.2.0.exe"
InstallDir "$LOCALAPPDATA\TaskEdit"
RequestExecutionLevel user
SetCompressor /SOLID lzma

!include "MUI2.nsh"

!define MUI_ICON "..\taskedit.ico"
!define MUI_UNICON "..\taskedit.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APPEXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Launch ${APPNAME}"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "English"

Section "Task Edit (required)" SecMain
    SectionIn RO

    ; Put the original taskbar back BEFORE stopping the old copy: a killed process leaves the real
    ; taskbar clipped, because the clip lives on Explorer's window, not in our process.
    IfFileExists "$INSTDIR\${APPEXE}" 0 taskedit_install_norestore
        ExecWait '"$INSTDIR\${APPEXE}" --restore'
    taskedit_install_norestore:

    ; Stop a running copy so the files can be replaced.
    nsExec::ExecToStack 'taskkill /f /im ${APPEXE}'
    Pop $0
    Pop $1

    SetOutPath "$INSTDIR"
    File "payload\${APPEXE}"
    File "payload\Restore-Taskbar.bat"

    ; Shortcuts
    CreateDirectory "$SMPROGRAMS\${APPNAME}"
    CreateShortcut "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk" "$INSTDIR\${APPEXE}"
    CreateShortcut "$SMPROGRAMS\${APPNAME}\Uninstall ${APPNAME}.lnk" "$INSTDIR\Uninstall.exe"

    ; Add or Remove Programs entry
    WriteRegStr HKCU "${UNINSTKEY}" "DisplayName" "${APPNAME}"
    WriteRegStr HKCU "${UNINSTKEY}" "DisplayVersion" "${APPVERSION}"
    WriteRegStr HKCU "${UNINSTKEY}" "Publisher" "${PUBLISHER}"
    WriteRegStr HKCU "${UNINSTKEY}" "DisplayIcon" '"$INSTDIR\${APPEXE}",0'
    WriteRegStr HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegStr HKCU "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
    WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
    WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1
    WriteRegDWORD HKCU "${UNINSTKEY}" "EstimatedSize" 64500

    WriteUninstaller "$INSTDIR\Uninstall.exe"
SectionEnd

Section "Desktop shortcut" SecDesktop
    CreateShortcut "$DESKTOP\${APPNAME}.lnk" "$INSTDIR\${APPEXE}"
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
    !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "Put a ${APPNAME} shortcut on the Desktop."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "Uninstall"
    ; Put the original Windows taskbar back before removing the app. --restore now works even while
    ; Task Edit is running: it asks that instance to quit and restore itself, then does what is left.
    IfFileExists "$INSTDIR\${APPEXE}" 0 taskedit_uninstall_norestore
        ExecWait '"$INSTDIR\${APPEXE}" --restore'
    taskedit_uninstall_norestore:

    ; Stop any running copy.
    nsExec::ExecToStack 'taskkill /f /im ${APPEXE}'
    Pop $0
    Pop $1

    ; Remove startup entry if the user enabled one.
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "TaskEdit"

    Delete "$DESKTOP\${APPNAME}.lnk"
    RMDir /r "$SMPROGRAMS\${APPNAME}"

    Delete "$INSTDIR\${APPEXE}"
    Delete "$INSTDIR\Restore-Taskbar.bat"
    Delete "$INSTDIR\Uninstall.exe"
    RMDir "$INSTDIR"

    ; App settings folder, if present.
    RMDir /r "$APPDATA\TaskEdit"

    DeleteRegKey HKCU "${UNINSTKEY}"
SectionEnd

