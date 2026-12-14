@echo off
cd /d "%~dp0"
if not exist "MochiDesk.ps1" (
  echo MochiDesk.ps1 not found.
  pause
  exit /b 1
)
start "" powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File "%~dp0MochiDesk.ps1"
