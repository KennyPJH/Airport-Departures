@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1"
if errorlevel 1 (echo Build failed.) else (echo Build complete. See the bin folder.)
pause
