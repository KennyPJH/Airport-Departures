@echo off
if exist "%~dp0outputs\airport-departures\Airport-Departures.scr" (
 start "" "%~dp0outputs\airport-departures\Airport-Departures.scr" /s
) else if exist "%~dp0bin\Airport-Departures.scr" (
 start "" "%~dp0bin\Airport-Departures.scr" /s
) else (
 echo Please run build.cmd first, or download the Windows package from GitHub Releases.
 pause
)
