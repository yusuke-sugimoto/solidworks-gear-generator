@echo off
if not exist "%~dp0setup\install.ps1" (
  echo Please extract the whole ZIP file first, then run install.bat again.
  pause
  exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup\install.ps1"
pause
