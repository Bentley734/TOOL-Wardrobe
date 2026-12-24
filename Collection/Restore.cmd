@echo off
setlocal
powershell.exe -NoLogo -NoProfile -File "%~dp0Switch.ps1" -Mode Restore
set "result=%errorlevel%"
if not "%result%"=="0" echo The collection restore did not finish. See the details above.
pause
exit /b %result%
