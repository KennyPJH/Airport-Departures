param([string]$OutputPath, [switch]$Hd, [switch]$ScreenSaver)

$ErrorActionPreference = 'Stop'

$source = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $source))
$shared = Join-Path $root 'src\shared\legacy'
$assets = Join-Path $root 'assets'
$destination = Join-Path $root 'outputs\can-t2-departures'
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
$accent = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(0, 153, 235))
$white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(234, 243, 255))
$png = [System.IO.MemoryStream]::new()
try {
    $drawing.Clear([System.Drawing.Color]::FromArgb(13, 19, 43))
    foreach ($row in @(11, 26, 41)) {
        $drawing.FillRectangle($blue, 7, $row, 50, 12)
        $drawing.FillRectangle($white, 12, ($row + 4), 22, 4)
        $drawing.FillRectangle($accent, 43, $row, 9, 12)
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
    $accent.Dispose()
    $blue.Dispose()
    $drawing.Dispose()
    $bitmap.Dispose()
}

$fileName = if ($ScreenSaver) { 'PKX-Departures-HD.scr' } elseif ($Hd) { 'CAN-T2-Departures.exe' } else { 'CAN-T2-Departures.exe' }
$executable = if ($OutputPath) { [IO.Path]::GetFullPath($OutputPath) } else { Join-Path $destination $fileName }
$defines = @()
$defines += '/define:PKX_HD,PKX_SAVER'
$entryPoint = 'PkxDepartures.QualityCheck'
$manifest = Join-Path $source 'app.manifest'
$sources = @("$source\Program.cs", "$source\QualityCheck.cs", "$source\BoardView.cs", "$source\BoardView.Hd.cs", "$root\src\data\can\FlightData.cs", "$source\AirlineAlliances.cs", "$root\src\data\can\DestinationResolver.cs", "$source\BoardPages.cs", "$source\DisplayFonts.cs", "$source\BoardView.Saver.cs")
$sources += (Join-Path $root 'src\shared\AirlineLogos.cs')

if ($ScreenSaver) {
    $entryPoint = 'PkxDepartures.ScreenSaver'
    $manifest = Join-Path $shared 'screen-saver.manifest'
    $sources += (Join-Path $shared 'ScreenSaver.cs')
}
$framework = Split-Path -Parent $compiler
$resources = @("/resource:$assets\data\can-destinations.tsv,Can.Destinations","/resource:$assets\data\airports.tsv,Pkx.Airports")
foreach ($family in @('SourceHanCNMedium', 'Arial')) {
    $resources += "/resource:$assets\fonts\can-t2-departures\$family.gz,Pkx.Font.$family.gz"
}
$resources += @(Get-ChildItem -LiteralPath "$assets\logos\can-t2-departures\logos" -Filter '*.png' | ForEach-Object {
    "/resource:$($_.FullName),Pkx.Logo.$($_.Name)"
})
$resources += @(Get-ChildItem -LiteralPath "$assets\logos\can-t2-departures\symbols" -Filter '*.png' | ForEach-Object { "/resource:$($_.FullName),Can.Symbol.$($_.Name)" })
$resources += @(Get-ChildItem -LiteralPath "$assets\logos\can-t2-departures\alliances" -Filter '*.png' | ForEach-Object { "/resource:$($_.FullName),Can.Alliance.$($_.Name)" })
$languageSource = $shared
$sources += @("$languageSource\DestinationLanguages.cs", "$languageSource\NativeStatus.cs", "$languageSource\ScriptText.cs")
$resources += "/resource:$assets\data\native-destinations.tsv,Native.Destinations"
$resources += "/resource:$assets\data\native-status.tsv,Native.Statuses"
foreach ($family in @('Tahoma','Nirmala UI','Leelawadee UI','Segoe UI','Ebrima','Malgun Gothic')) {
    $font = Join-Path $assets "fonts\pek-departures\$family.gz"
    $resources += "/resource:$font,Pkx.Font.$family.gz"
}
$resources += "/resource:$assets\fonts\shared-departures\Myanmar Text.gz,Pkx.Font.Myanmar Text.gz"
$arguments = @(
    '/nologo', '/target:exe', '/optimize+', '/platform:anycpu', '/warnaserror+', '/codepage:65001'
    "/out:$executable", "/main:$entryPoint", "/win32manifest:$manifest", "/win32icon:$iconFile"
    "/reference:$framework\System.Net.Http.dll", "/reference:$framework\System.Web.Extensions.dll", "$shared\FlightDisplayRules.cs", "$shared\PlaybackCadence.cs"
    $defines
    $resources
    $sources
)
& (Join-Path $root 'tools\build\Invoke-CSharpCompiler.ps1') -Compiler $compiler -Destination $destination -Arguments $arguments
Get-Item -LiteralPath $executable







