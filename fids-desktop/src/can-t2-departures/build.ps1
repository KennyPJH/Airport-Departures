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

$fileName = if ($QualityCheck) { 'QualityCheck.exe' } elseif ($ScreenSaver) { 'FIDS.scr' } else { 'FIDS-Desktop.exe' }
$executable = if ($OutputPath) { [IO.Path]::GetFullPath($OutputPath) } else { Join-Path $destination $fileName }
New-Item -ItemType Directory -Path (Split-Path -Parent $executable) -Force | Out-Null
$defines = @()
$defines += '/define:PKX_HD,PKX_SAVER'
$entryPoint = 'PkxDepartures.Program'
$manifest = Join-Path $source 'app.manifest'
$inputs = & (Join-Path $source 'compiler-inputs.ps1') -Framework (Split-Path -Parent $compiler)
$sources = $inputs.Sources
$resources = $inputs.Resources
$repository = Split-Path -Parent $root
$airlineResources = Join-Path $repository 'work\chn-departures\airline-resources.ps1'
if (Test-Path -LiteralPath $airlineResources -PathType Leaf) {
    $resources += @(& $airlineResources -Root $repository)
}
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
$target = if ($QualityCheck) { '/target:exe' } else { '/target:winexe' }
$arguments = @('/nologo', $target, '/optimize+', '/platform:anycpu', '/warnaserror+', '/codepage:65001',
    "/out:$executable", "/main:$entryPoint", "/win32manifest:$manifest", "/win32icon:$iconFile") + $inputs.References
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






