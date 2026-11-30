param([string]$OutputPath, [switch]$QualityCheck, [switch]$ScreenSaver)

$ErrorActionPreference = 'Stop'
if ($QualityCheck -and $ScreenSaver) { throw 'Choose either QualityCheck or ScreenSaver.' }

$source = $PSScriptRoot
$shared = Join-Path (Split-Path -Parent $source) 'shared-departures'
$root = Split-Path -Parent (Split-Path -Parent $source)
$destination = Join-Path $root 'bin'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}

Add-Type -AssemblyName System.Drawing
$iconFile = Join-Path $source 'app.ico'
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

New-Item -ItemType Directory -Path $destination -Force | Out-Null
$fileName = if ($QualityCheck) { 'QualityCheck.exe' } elseif ($ScreenSaver) { 'FIDS.scr' } else { 'FIDS-Desktop.exe' }
$executable = if ($OutputPath) { [IO.Path]::GetFullPath($OutputPath) } else { Join-Path $destination $fileName }
New-Item -ItemType Directory -Path (Split-Path -Parent $executable) -Force | Out-Null
$defines = @()
$defines += '/define:PKX_HD,PKX_SAVER'
$entryPoint = 'PkxDepartures.Program'
$manifest = Join-Path $source 'app.manifest'
$sources = @("$source\Program.cs", "$source\BoardView.cs", "$source\BoardView.Hd.cs", "$source\FlightData.cs", "$source\DestinationResolver.cs", "$source\BoardPages.cs", "$source\DisplayFonts.cs", "$source\BoardView.Saver.cs")
$sources += @("$source\XmnBoard.cs", "$source\XmnBoard.Portrait.cs", "$source\XmnFeed.cs", "$source\AirlineArtwork.cs", "$source\FraBoard.cs", "$source\FraFeed.cs")
$sources += @("$source\FraBoard.Rendering.cs", "$source\FraRules.cs", "$source\FraTileFont.cs")
$sources += @("$source\DisplaySettings.cs", "$source\ItamiBoard.cs", "$source\ItamiSources.cs", "$source\BeijingFeed.cs", "$source\HanedaFeed.cs", "$source\ItamiFeed.cs")

if ($QualityCheck) {
    $entryPoint = 'PkxDepartures.QualityCheck'
    $sources += (Join-Path $source 'QualityCheck.cs')
}
if ($ScreenSaver) {
    $defines += '/define:FIDS_SCREEN_SAVER'
    $entryPoint = 'PkxDepartures.FraScreenSaver'
    $sources += (Join-Path $source 'FraScreenSaver.cs')
    $manifest = Join-Path $source 'screen-saver.manifest'
}
$framework = Split-Path -Parent $compiler
$resources = @("/resource:$source\destinations.tsv,Can.Destinations","/resource:$source\airports.tsv,Pkx.Airports")
foreach ($family in @('SourceHanCNMedium', 'RobotoBlack')) {
    $resources += "/resource:$source\fonts\$family.gz,Pkx.Font.$family.gz"
}
$resources += @(Get-ChildItem -LiteralPath "$source\logos" -Filter '*.png' | ForEach-Object {
    "/resource:$($_.FullName),Pkx.Logo.$($_.Name)"
})
$resources += @(Get-ChildItem -LiteralPath "$source\symbols" -Filter '*.png' | ForEach-Object { "/resource:$($_.FullName),Can.Symbol.$($_.Name)" })
$languageSource = Join-Path (Split-Path -Parent $source) 'shared-departures'
$sources += @("$languageSource\DestinationLanguages.cs", "$languageSource\NativeStatus.cs", "$languageSource\ScriptText.cs")
$resources += "/resource:$languageSource\native-destinations.tsv,Native.Destinations"
$resources += "/resource:$languageSource\native-status.tsv,Native.Statuses"
$resources += "/resource:$source\xmn-assets\airport.png,Xmn.Airport.png"
$resources += "/resource:$source\xmn-assets\aero-dili.png,Xmn.AeroDili.png"
$resources += "/resource:$source\xmn-assets\batik-air-malaysia.png,Xmn.Airline.OD.png"
$resources += @(Get-ChildItem -LiteralPath "$source\xmn-assets\airlines" -Filter '*.png' | ForEach-Object {
    "/resource:$($_.FullName),Xmn.Airline.$($_.Name)"
})
$resources += @(Get-ChildItem -LiteralPath "$source\itami-assets\plates" -Filter '*.png' | ForEach-Object {
    "/resource:$($_.FullName),Itami.Plate.$($_.Name)"
})
$target = if ($QualityCheck) { '/target:exe' } else { '/target:winexe' }
$arguments = @('/nologo', $target, '/optimize+', '/platform:anycpu', '/warnaserror+', '/codepage:65001',
    "/out:$executable", "/main:$entryPoint", "/win32manifest:$manifest", "/win32icon:$iconFile",
    "/reference:$framework\System.Net.Http.dll", "/reference:$framework\System.Web.Extensions.dll",
    "/reference:$framework\WPF\PresentationCore.dll", "/reference:$framework\WPF\WindowsBase.dll")
$responsePath = Join-Path $destination ([guid]::NewGuid().ToString('N') + '.rsp')
try {
    $lines = ($arguments + $defines + $resources + $sources) | ForEach-Object { '"' + $_ + '"' }
    [System.IO.File]::WriteAllLines($responsePath, [string[]]$lines, [System.Text.UTF8Encoding]::new($true))
    & $compiler "@$responsePath"
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }
}
finally { Remove-Item -LiteralPath $responsePath -Force }
$fontName = 'UniversLTStd-Cn.otf'
$projectFont = Join-Path $root "local-fonts\$fontName"
$outputFont = Join-Path (Split-Path -Parent $executable) $fontName
if ((Test-Path -LiteralPath $projectFont -PathType Leaf) -and $projectFont -ne $outputFont) {
    Copy-Item -LiteralPath $projectFont -Destination $outputFont -Force
}
Get-Item -LiteralPath $executable






