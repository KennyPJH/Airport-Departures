@echo off
if exist "%~dp0outputs\chn-departures\CHN-Departures.scr" (
 %SystemRoot%\System32\rundll32.exe desk.cpl,InstallScreenSaver "%~dp0outputs\chn-departures\CHN-Departures.scr"
) else (
 %SystemRoot%\System32\rundll32.exe desk.cpl,InstallScreenSaver "%~dp0bin\CHN-Departures.scr"
)
