param([switch]$Check)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (!(Test-Path (Join-Path $root 'work\chn-departures'))) { throw 'Run this script from the extracted source package root.' }
$shell = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
function Build-Module([string]$project, [string[]]$options = @()) {
    Write-Host "Building $project ..."
    & $shell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root "work\$project\build.ps1") @options
    if ($LASTEXITCODE -ne 0) { throw "Build failed: $project (exit $LASTEXITCODE)" }
}
Build-Module 'hkg-departures'
Build-Module 'pkx-departures' @('-Hd')
Build-Module 'pek-departures'
Build-Module 'pek-t2-departures'
Build-Module 'can-t2-departures' @('-Hd')
Build-Module 'can-t3-departures' @('-Hd')
Build-Module 'xmn-departures'
Build-Module 'chn-departures'
Build-Module 'chn-departures' @('-ScreenSaver')
$output = Join-Path $root 'outputs\airport-departures'
$fixed = Join-Path $output 'Airport-Departures.exe'
$fileVersion = [version](Get-Item -LiteralPath $fixed).VersionInfo.FileVersion
$version = "{0}.{1}.{2}" -f $fileVersion.Major,$fileVersion.Minor,$fileVersion.Build
$versioned = Join-Path $output ('Airport-Departures-' + $version + '.exe')
Copy-Item -LiteralPath $fixed -Destination $versioned -Force
if ((Get-FileHash -LiteralPath $fixed).Hash -ne (Get-FileHash -LiteralPath $versioned).Hash) { throw 'Release file hash mismatch' }
$scr = Join-Path $output 'Airport-Departures.scr'
Copy-Item -LiteralPath $scr -Destination (Join-Path $output ('Airport-Departures-' + $version + '.scr')) -Force
if ($Check) {
    $test = Join-Path $output 'Airport-Checks.exe'
    Build-Module 'chn-departures' @('-Check','-OutputPath',$test)
    $results = Join-Path $output 'validation'
    $manifest = Join-Path $output 'modules.tsv'
    $argsLine = '"' + $results + '" "' + $manifest + '"'
    $process = Start-Process -FilePath $test -ArgumentList $argsLine -WindowStyle Hidden -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "Validation failed. See $results" }
    Get-Content -LiteralPath (Join-Path $results 'result.txt')
}
Write-Host "Ready: $fixed"
