@echo off
if exist "%~dp0outputs\airport-departures\Airport-Departures.scr" (
 %SystemRoot%\System32\rundll32.exe desk.cpl,InstallScreenSaver "%~dp0outputs\airport-departures\Airport-Departures.scr"
) else if exist "%~dp0bin\Airport-Departures.scr" (
 %SystemRoot%\System32\rundll32.exe desk.cpl,InstallScreenSaver "%~dp0bin\Airport-Departures.scr"
) else (
 echo Please run build.cmd first, or download the Windows package from GitHub Releases.
 pause
)
