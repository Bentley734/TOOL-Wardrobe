@echo off
powershell.exe -NoLogo -NoProfile -File "%~dp0Wardrobe.ps1" -Mode Restore
if errorlevel 1 echo The switch did not finish. See the details above.
pause
