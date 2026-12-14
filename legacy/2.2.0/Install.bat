@echo off
chcp 65001 >nul
set "DEST=%LOCALAPPDATA%\TaskEdit"
rem Put the original taskbar back BEFORE replacing anything: the clip lives on Explorer's window, not in
rem our process, so a killed Task Edit leaves the real taskbar clipped with nothing left to undo it.
if exist "%DEST%\TaskEdit.exe" "%DEST%\TaskEdit.exe" --restore
taskkill /f /im TaskEdit.exe >nul 2>&1
mkdir "%DEST%" >nul 2>&1
copy /y "%~dp0TaskEdit.exe" "%DEST%\TaskEdit.exe" >nul
if not exist "%DEST%\TaskEdit.exe" goto failed
powershell -NoProfile -Command "$s=(New-Object -ComObject WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Desktop')+'\Task Edit.lnk');$s.TargetPath='%DEST%\TaskEdit.exe';$s.Save()"
start "" "%DEST%\TaskEdit.exe"
echo Task Edit installed and started.
pause
exit /b 0
:failed
echo Install failed: could not copy TaskEdit.exe to "%DEST%".
echo Keep this file in the same folder as TaskEdit.exe (extract the whole zip first), then run it again.
pause
exit /b 1
