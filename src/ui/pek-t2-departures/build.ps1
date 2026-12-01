param([string]$OutputPath)

$ErrorActionPreference = 'Stop'

$source = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $source))
$shared = Join-Path $root 'src\shared\legacy'
$assets = Join-Path $root 'assets'
$destination = Join-Path $root 'outputs\pek-t2-departures'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}

Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Path $destination -Force | Out-Null
$iconFile = Join-Path $destination 'app.ico'
$bitmap = [System.Drawing.Bitmap]::new(64, 64)
$drawing = [System.Drawing.Graphics]::FromImage($bitmap)
$blue = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(105, 125, 151))
$yellow = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(0, 230, 0))
$white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(234, 243, 255))
$png = [System.IO.MemoryStream]::new()
try {
    $drawing.Clear([System.Drawing.Color]::FromArgb(25, 36, 35))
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

$executable = if ($OutputPath) { [IO.Path]::GetFullPath($OutputPath) } else { Join-Path $destination 'PEK-T2-Departures.exe' }
$framework = Split-Path -Parent $compiler
$resources = @("/resource:$assets\data\airports.tsv,Pkx.Airports")
$resources += "/resource:$assets\data\pek-t2-departures\destinations.tsv,Pek.Destinations"
$resources += "/resource:$assets\data\pek-t2-departures\native-status.tsv,Pek.Statuses"
foreach ($family in @('Tahoma', 'Nirmala UI', 'Leelawadee UI', 'Segoe UI', 'Ebrima', 'Malgun Gothic')) {
    $font = Join-Path $assets "fonts\pek-departures\$family.gz"
    if (-not (Test-Path -LiteralPath $font)) { throw "Missing bundled font: $family" }
    $resources += "/resource:$font,Pek.Font.$family.gz"
}
foreach ($family in @('Arial','Microsoft YaHei')) {
    $font = Join-Path $assets "fonts\pek-t2-departures\$family.gz"
    $resources += "/resource:$font,Pek.Font.$family.gz"
}
$arguments = @(
    '/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', '/warnaserror+', '/codepage:65001', '/define:PEK_HD,PEK_RENDER,PEK_T2', '/main:PekT2Departures.Program'
    "/out:$executable", "/win32manifest:$source\app.manifest", "/win32icon:$iconFile"
    "/reference:$framework\System.Net.Http.dll", "/reference:$framework\System.Web.Extensions.dll", "$shared\FlightDisplayRules.cs", "$shared\PlaybackCadence.cs"
    $resources
    "$root\src\data\pek\PekFlightTransport.cs", "$root\src\data\pek\CapitalFlightApi.cs", "$source\Program.cs", "$source\BoardView.cs", "$source\BoardView.Hd.cs", "$source\BoardView.Saver.cs"
    "$root\src\data\pek\FlightData.cs", "$source\DisplayFonts.cs", "$root\src\data\pek\AirportFeed.cs", "$source\GateDistances.cs", "$source\AirlineBadges.cs"
    "$root\src\data\pek\DestinationNames.cs", "$source\TextLayout.cs"
)
& (Join-Path $root 'tools\build\Invoke-CSharpCompiler.ps1') -Compiler $compiler -Destination $destination -Arguments $arguments
Get-Item -LiteralPath $executable

