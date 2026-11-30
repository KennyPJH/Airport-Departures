@echo off
if exist "%~dp0outputs\chn-departures\CHN-Departures.exe" (
 start "" "%~dp0outputs\chn-departures\CHN-Departures.exe"
) else (
 echo Please run build.cmd first, or download the Windows package from GitHub Releases.
 pause
)
