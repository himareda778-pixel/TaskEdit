@echo off
rem Brings the real Windows taskbar back if Task Edit was killed and left it hidden.
rem This works even when the app itself will not start.
setlocal
set "APP=%LOCALAPPDATA%\Programs\TaskEdit\TaskEdit.exe"
if exist "%APP%" (
  "%APP%" --restore
  goto done
)
echo Task Edit was not found in %LOCALAPPDATA%\Programs\TaskEdit
if exist "%~dp0TaskEdit.exe" (
  "%~dp0TaskEdit.exe" --restore
  goto done
)
echo Could not find Task Edit. Restarting Explorer will also bring the taskbar back.
:done
echo.
pause
