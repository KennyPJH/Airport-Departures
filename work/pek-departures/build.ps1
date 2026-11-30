param([string]$OutputPath)

$ErrorActionPreference = 'Stop'

$source = $PSScriptRoot
$shared = Join-Path (Split-Path -Parent $source) 'shared-departures'
$root = Split-Path -Parent (Split-Path -Parent $source)
$destination = Join-Path $root 'outputs\pek-departures'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}

Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Path $destination -Force | Out-Null
$iconFile = Join-Path $destination 'app.ico'
$bitmap = [System.Drawing.Bitmap]::new(64, 64)
$drawing = [System.Drawing.Graphics]::FromImage($bitmap)
$blue = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(42, 85, 158))
$yellow = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(212, 111, 58))
$white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(234, 243, 255))
$png = [System.IO.MemoryStream]::new()
try {
    $drawing.Clear([System.Drawing.Color]::FromArgb(13, 19, 43))
    foreach ($row in @(11, 26, 41)) {
        $drawing.FillRectangle($blue, 7, $row, 50, 12)
        $drawing.FillRectangle($white, 12, ($row + 4), 22, 4)
        $drawing.FillRectangle($yellow, 43, $row, 9, 12)
    }
    $bitmap.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
    $file = [System.IO.File]::Create($iconFile)
    $writer = [System.IO.BinaryWriter]::new($file)
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]1)
        $writer.Write([byte[]]@(64, 64, 0, 0))
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$png.Length)
        $writer.Write([uint32]22)
        $writer.Write($png.ToArray())
    }
    finally { $writer.Dispose() }
}
finally {
    $png.Dispose()
    $white.Dispose()
    $yellow.Dispose()
    $blue.Dispose()
    $drawing.Dispose()
    $bitmap.Dispose()
}

$executable = if ($OutputPath) { [IO.Path]::GetFullPath($OutputPath) } else { Join-Path $destination 'PEK-T3-Departures.exe' }
$framework = Split-Path -Parent $compiler
$library = Join-Path (Split-Path -Parent $source) 'pkx-departures'
$resources = @("/resource:$library\airports.tsv,Pkx.Airports")
$resources += "/resource:$source\destinations.tsv,Pek.Destinations"
$resources += "/resource:$source\native-status.tsv,Pek.Statuses"
foreach ($family in @('HarmonyOS', 'Tahoma', 'Nirmala UI', 'Leelawadee UI', 'Segoe UI', 'Ebrima', 'Malgun Gothic')) {
    $font = Join-Path $source "fonts\$family.gz"
    if (-not (Test-Path -LiteralPath $font)) { throw "Missing bundled font: $family" }
    $resources += "/resource:$font,Pek.Font.$family.gz"
}
$local = Join-Path $source 'logos'
$logos = @{}
foreach ($directory in @((Join-Path $library 'logos'), $local)) {
    if (Test-Path -LiteralPath $directory) {
        Get-ChildItem -LiteralPath $directory -Filter '*.png' | ForEach-Object { $logos[$_.Name] = $_.FullName }
    }
}
foreach ($logo in $logos.Keys) { $resources += "/resource:$($logos[$logo]),Pkx.Logo.$logo" }
Get-ChildItem -LiteralPath (Join-Path $source 'symbols') -Filter '*.png' | ForEach-Object {
    $resources += "/resource:$($_.FullName),Pek.Symbol.$($_.Name)"
}
$arguments = @(
    '/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', '/warnaserror+', '/codepage:65001', '/define:PEK_HD,PEK_RENDER', '/main:PekDepartures.Program'
    "/out:$executable", "/win32manifest:$source\app.manifest", "/win32icon:$iconFile"
    "/reference:$framework\System.Net.Http.dll", "/reference:$framework\System.Web.Extensions.dll", "$source\..\shared-departures\FlightDisplayRules.cs"
    (Join-Path $root 'fids-desktop\src\shared-departures\AirlineLogos.cs')
    $resources
    "$source\..\shared-departures\PekFlightTransport.cs", "$source\Program.cs", "$source\BoardView.cs", "$source\BoardView.Hd.cs", "$source\BoardView.Saver.cs"
    "$source\FlightData.cs", "$source\DisplayFonts.cs", "$source\AirportFeed.cs", "$source\GateDistances.cs", "$source\AirlineBadges.cs"
    "$source\DestinationNames.cs", "$source\TextLayout.cs"
)
& (Join-Path $shared 'Invoke-CSharpCompiler.ps1') -Compiler $compiler -Destination $destination -Arguments $arguments
Get-Item -LiteralPath $executable

