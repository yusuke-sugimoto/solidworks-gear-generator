@echo off
if not exist "%~dp0setup\uninstall.ps1" (
  echo Please extract the whole ZIP file first, then run uninstall.bat again.
  pause
  exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup\uninstall.ps1"
pause
