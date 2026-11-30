param([switch]$Live)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$app = Join-Path $root 'src\can-t2-departures'
$shared = Join-Path $root 'src\shared-departures'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$framework = Split-Path -Parent $compiler
$result = Join-Path $root ('test-results\' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $result -Force | Out-Null
$resources = @("/resource:$app\airports.tsv,Pkx.Airports", "/resource:$app\destinations.tsv,Can.Destinations", "/resource:$shared\native-destinations.tsv,Native.Destinations", "/resource:$shared\native-status.tsv,Native.Statuses")
& $compiler /nologo /target:exe /codepage:65001 /warnaserror+ "/out:$result\VerifyLookup.exe" "/reference:$framework\System.Net.Http.dll" "/reference:$framework\System.Web.Extensions.dll" @resources "$PSScriptRoot\VerifyLookup.cs" "$app\DestinationResolver.cs" "$app\FlightData.cs" "$shared\DestinationLanguages.cs"
if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
& "$result\VerifyLookup.exe" (Join-Path $result 'offline')
if ($LASTEXITCODE -ne 0) { throw 'Offline tests failed.' }
if ($Live) {
    & "$result\VerifyLookup.exe" (Join-Path $result 'live') --live
    if ($LASTEXITCODE -ne 0) { throw 'Online lookup tests failed.' }
    & "$root\build.ps1" -QualityCheck
    & "$root\bin\QualityCheck.exe" "$result\board-cn.png" "$result\board-en.png"
    if ($LASTEXITCODE -ne 0) { throw 'Flight/render checks failed.' }
}
Write-Host 'All requested checks passed.'
