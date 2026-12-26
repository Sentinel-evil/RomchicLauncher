@echo off
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -STA -File "%~dp0LauncherBuilder.ps1"
if errorlevel 1 (
    echo.
    echo LauncherBuilder exited with an error. See message above.
    pause
)
