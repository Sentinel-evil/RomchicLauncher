@echo off
cd /d "%~dp0"

echo [1/3] Publishing Windows x64 (Terminal + Optional GUI)...
dotnet publish RomchicLauncher.csproj -c Release -r win-x64 --self-contained true -o dist\windows
if errorlevel 1 exit /b 1

echo [2/3] Publishing Linux x64 (Terminal + Optional GUI)...
dotnet publish RomchicLauncher.csproj -c Release -r linux-x64 --self-contained true -o dist\linux
if errorlevel 1 exit /b 1

echo [3/3] Publishing Linux x64 (Terminal-Only, No GUI Libraries)...
dotnet publish RomchicLauncher.csproj -c Release -r linux-x64 -p:IncludeGui=false --self-contained true -o dist\linux-terminal-only
if errorlevel 1 exit /b 1

echo Done! Output folders are in RomchicLauncher\distpause
