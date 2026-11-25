@echo off
taskkill /f /im TaskEdit.exe >nul 2>&1
if exist "%LOCALAPPDATA%\TaskEdit\TaskEdit.exe" "%LOCALAPPDATA%\TaskEdit\TaskEdit.exe" --restore
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v TaskEdit /f >nul 2>&1
del "%USERPROFILE%\Desktop\Task Edit.lnk" >nul 2>&1
rmdir /s /q "%LOCALAPPDATA%\TaskEdit" >nul 2>&1
rmdir /s /q "%APPDATA%\TaskEdit" >nul 2>&1
echo Task Edit removed.
pause
