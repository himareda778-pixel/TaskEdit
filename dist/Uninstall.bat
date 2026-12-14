@echo off
rem Removes Task Edit. Your settings and logs are kept unless you pass --purge-data.
setlocal
set "SETUP=%LOCALAPPDATA%\Programs\TaskEdit\TaskEdit-Setup.exe"
if exist "%SETUP%" (
  "%SETUP%" --uninstall %*
) else (
  echo Task Edit is not installed in %LOCALAPPDATA%\Programs\TaskEdit
)
pause
