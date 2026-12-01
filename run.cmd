@echo off
if exist "%~dp0outputs\airport-departures\Airport-Departures.exe" (
 start "" "%~dp0outputs\airport-departures\Airport-Departures.exe" %*
) else if exist "%~dp0bin\Airport-Departures.exe" (
 start "" "%~dp0bin\Airport-Departures.exe" %*
) else (
 echo Please run build.cmd first, or download the Windows package from GitHub Releases.
 pause
)
