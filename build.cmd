@echo off
rem Local test build only. Real releases are built by GitHub (see README "Updates").
rem This copy has no update address, so it never updates itself.
setlocal
cd /d "%~dp0"
title Building Switchboard

where dotnet >nul 2>nul
if errorlevel 1 (
  echo The .NET SDK isn't installed. Install it with this command, then run build.cmd again:
  echo.
  echo     winget install Microsoft.DotNet.SDK.10
  echo.
  pause
  exit /b 1
)

tasklist /fi "imagename eq Switchboard.exe" 2>nul | find /i "Switchboard.exe" >nul
if not errorlevel 1 (
  echo Quitting the running Switchboard...
  taskkill /im Switchboard.exe /f >nul 2>nul
  timeout /t 1 /nobreak >nul
)

echo Building a local test copy of Switchboard...
dotnet publish Switchboard.csproj -c Release -o "%~dp0dist"
if errorlevel 1 (
  echo.
  echo Build failed. Copy the red error lines above and paste them to Claude.
  pause
  exit /b 1
)

echo.
echo Done: dist\Switchboard.exe
start "" "dist\Switchboard.exe"
timeout /t 3 >nul
