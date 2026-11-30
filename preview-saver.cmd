@echo off
if exist "%~dp0outputs\chn-departures\CHN-Departures.scr" (
 start "" "%~dp0outputs\chn-departures\CHN-Departures.scr" /s
) else (
 start "" "%~dp0bin\CHN-Departures.scr" /s
)
