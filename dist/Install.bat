@echo off
chcp 65001 >nul
set "DEST=%LOCALAPPDATA%\TaskEdit"
taskkill /f /im TaskEdit.exe >nul 2>&1
mkdir "%DEST%" >nul 2>&1
copy /y "%~dp0TaskEdit.exe" "%DEST%\TaskEdit.exe" >nul
powershell -NoProfile -Command "$s=(New-Object -ComObject WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Desktop')+'\Task Edit.lnk');$s.TargetPath='%DEST%\TaskEdit.exe';$s.Save()"
start "" "%DEST%\TaskEdit.exe"
echo Task Edit installed and started.
pause
