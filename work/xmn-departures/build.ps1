param([string]$OutputPath, [switch]$Check)
$ErrorActionPreference = 'Stop'
$source = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent $source)
$destination = Join-Path $root 'outputs\xmn-departures'
New-Item -ItemType Directory -Path $destination -Force | Out-Null
$executable = if ($OutputPath) { [IO.Path]::GetFullPath($OutputPath) } else { Join-Path $destination 'XMN-Departures.exe' }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$framework = Split-Path -Parent $compiler
$arguments = @('/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', '/warnaserror+', '/codepage:65001',
    "/out:$executable", $(if ($Check) { '/main:PkxDepartures.XmnChecks' } else { '/main:PkxDepartures.Program' }), "/win32manifest:$source\app.manifest", "/win32icon:$source\app.ico",
    "/reference:$framework\System.Net.Http.dll", "/reference:$framework\System.Web.Extensions.dll",
    "/resource:$source\airports.tsv,Pkx.Airports", "/resource:$source\destinations.tsv,Can.Destinations")
foreach ($name in @('SourceHanCNMedium', 'RobotoBlack')) { $arguments += "/resource:$source\fonts\$name.gz,Pkx.Font.$name.gz" }
foreach ($pair in @(@('logos','Pkx.Logo.'), @('symbols','Can.Symbol.'), @('xmn-assets\airlines','Xmn.Airline.'))) {
    $arguments += @(Get-ChildItem -LiteralPath (Join-Path $source $pair[0]) -Filter '*.png' | ForEach-Object { "/resource:$($_.FullName),$($pair[1])$($_.Name)" })
}
$arguments += "/resource:$source\xmn-assets\airport.png,Xmn.Airport.png"
$arguments += "/resource:$source\xmn-assets\aero-dili.png,Xmn.AeroDili.png"
$arguments += "/resource:$source\xmn-assets\batik-air-malaysia.png,Xmn.Airline.OD.png"
foreach ($name in @('Program.cs', 'Support.cs', 'DisplayFonts.cs', 'XmnBoard.cs', 'XmnBoard.Portrait.cs', 'XmnBoard.Animation.cs', 'XmnBoard.Status.cs', 'XmnFeed.cs', 'AirlineArtwork.cs')) { $arguments += (Join-Path $source $name) }
$arguments += (Join-Path $root 'fids-desktop\src\shared-departures\AirlineLogos.cs')
if ($Check) { $arguments += (Join-Path $source 'XmnChecks.cs'); $arguments += (Join-Path $source 'XmnStatusChecks.cs') }
$responsePath = Join-Path $destination ([guid]::NewGuid().ToString('N') + '.rsp')
try {
    [IO.File]::WriteAllLines($responsePath, [string[]]@($arguments | ForEach-Object { '"' + $_ + '"' }), [Text.UTF8Encoding]::new($true))
    & $compiler "@$responsePath"
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }
} finally { Remove-Item -LiteralPath $responsePath -Force }
Get-Item -LiteralPath $executable
