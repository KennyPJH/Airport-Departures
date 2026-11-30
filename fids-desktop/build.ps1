param([string]$OutputPath, [switch]$QualityCheck, [switch]$ScreenSaver)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'src\can-t2-departures\build.ps1') @PSBoundParameters
