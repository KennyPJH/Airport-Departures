@echo off
setlocal DisableDelayedExpansion
set "saver=%~dp0outputs\airport-departures\Airport-Departures.scr"
if not exist "%saver%" set "saver=%~dp0bin\Airport-Departures.scr"
if not exist "%saver%" (
    echo Please run build.cmd first, or download the Windows package from GitHub Releases.
    pause
    exit /b 1
)
rem InstallScreenSaver uses the entire remaining command line as the path.
rem Delayed expansion preserves spaces and command characters without adding quotes.
setlocal EnableDelayedExpansion
"%SystemRoot%\System32\rundll32.exe" desk.cpl,InstallScreenSaver !saver!
