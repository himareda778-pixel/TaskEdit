@echo off
taskkill /f /im TaskEdit.exe >nul 2>&1
if exist "%LOCALAPPDATA%\TaskEdit\TaskEdit.exe" ("%LOCALAPPDATA%\TaskEdit\TaskEdit.exe" --restore) else ("%~dp0TaskEdit.exe" --restore)
echo Original taskbar restored.
pause
