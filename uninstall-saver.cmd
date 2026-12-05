@echo off
setlocal
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -Command ^
    "$ErrorActionPreference = 'Stop';" ^
    "$desktop = 'HKCU:\Control Panel\Desktop';" ^
    "$path = (Get-ItemProperty -LiteralPath $desktop -Name 'SCRNSAVE.EXE' -ErrorAction SilentlyContinue).'SCRNSAVE.EXE';" ^
    "if (!$path -or [IO.Path]::GetFileName($path.Trim().Trim([char]34)) -notmatch '^Airport-Departures(?:-\d+\.\d+\.\d+)?\.scr$') { Write-Host 'No Airport-Departures screensaver registration for this Windows user.'; exit 0 };" ^
    "$signature = '[DllImport(' + [char]34 + 'user32.dll' + [char]34 + ', SetLastError = true)] public static extern bool SystemParametersInfo(uint action, uint value, IntPtr data, uint flags);';" ^
    "Add-Type -Namespace AirportDepartures -Name NativeMethods -MemberDefinition $signature;" ^
    "Remove-ItemProperty -LiteralPath $desktop -Name 'SCRNSAVE.EXE';" ^
    "$setScreenSaveActive = 17; $updateAndBroadcast = 3;" ^
    "if (![AirportDepartures.NativeMethods]::SystemParametersInfo($setScreenSaveActive, 0, [IntPtr]::Zero, $updateAndBroadcast)) { throw 'Windows could not update the screensaver active state.' };" ^
    "Write-Host 'Airport-Departures was removed from Windows screensaver settings.'"
if errorlevel 1 (
    pause
    exit /b 1
)
