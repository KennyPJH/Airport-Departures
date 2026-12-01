param([switch]$ScreenSaver, [string]$OutputPath)

$ErrorActionPreference = 'Stop'

$source = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $source))
$shared = Join-Path $root 'src\shared\legacy'
$destination = Join-Path $root 'outputs\hkg-departures'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}

Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Path $destination -Force | Out-Null
$iconFile = Join-Path $destination 'app.ico'
$bitmap = [System.Drawing.Bitmap]::new(64, 64)
$drawing = [System.Drawing.Graphics]::FromImage($bitmap)
$blue = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(31, 45, 137))
$yellow = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 212, 53))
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

$name = if ($ScreenSaver) { 'HKG Departures.scr' } else { 'HKG Departures.exe' }
$executable = if ($OutputPath) { [IO.Path]::GetFullPath($OutputPath) } else { Join-Path $destination $name }
$entryPoint = if ($ScreenSaver) { 'HkgDepartures.ScreenSaver' } else { 'HkgDepartures.Program' }
$manifest = if ($ScreenSaver) { Join-Path $shared 'screen-saver.manifest' } else { Join-Path $source 'app.manifest' }
$framework = Split-Path -Parent $compiler
$arguments = @(
    '/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', '/warnaserror+', '/codepage:65001'
    "/out:$executable", "/main:$entryPoint", "/win32manifest:$manifest", "/win32icon:$iconFile"
    "/reference:$framework\System.Net.Http.dll", "/reference:$framework\System.Web.Extensions.dll", "$shared\FlightDisplayRules.cs", "$shared\PlaybackCadence.cs"
    "$source\Program.cs", "$source\BoardView.cs", "$root\src\data\hkg\FlightData.cs", "$shared\ScreenSaver.cs", "$shared\StatusFooterLayout.cs"
)
& (Join-Path $root 'tools\build\Invoke-CSharpCompiler.ps1') -Compiler $compiler -Destination $destination -Arguments $arguments
Get-Item -LiteralPath $executable
