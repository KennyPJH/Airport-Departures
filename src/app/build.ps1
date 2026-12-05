param([string]$OutputPath, [switch]$Check, [switch]$ScreenSaver)
$ErrorActionPreference = 'Stop'
$source = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent $source)
$output = $env:AIRPORT_DEPARTURES_RUNTIME_ROOT
if (!$output) { throw 'Run build-all.ps1 to assemble the runtime directory.' }
New-Item -ItemType Directory -Path $output -Force | Out-Null
$exe = if ($OutputPath) { [IO.Path]::GetFullPath($OutputPath) } else { Join-Path $output $(if($ScreenSaver){'Airport-Departures.scr'}else{'Airport-Departures.exe'}) }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
Add-Type -AssemblyName System.Drawing
$images = @()
foreach ($size in @(16,32,48,64,128,256)) {
    $bitmap = [Drawing.Bitmap]::new($size,$size)
    $drawing = [Drawing.Graphics]::FromImage($bitmap)
    $png = [IO.MemoryStream]::new()
    try {
        $drawing.Clear([Drawing.Color]::FromArgb(13,19,43))
        $drawing.ScaleTransform($size/64.0,$size/64.0)
        $colors = @([Drawing.Color]::FromArgb(212,111,58),[Drawing.Color]::FromArgb(255,212,53),[Drawing.Color]::FromArgb(0,153,235),[Drawing.Color]::FromArgb(0,230,0))
        for ($row=0;$row -lt 4;$row++) {
            $y=5+$row*14
            foreach ($block in @(@([Drawing.Color]::FromArgb(42,85,158),7,$y,50,12),@([Drawing.Color]::FromArgb(234,243,255),12,($y+4),22,4),@($colors[$row],43,$y,9,12))) {
                $brush = [Drawing.SolidBrush]::new($block[0])
                try { $drawing.FillRectangle($brush,[single]$block[1],[single]$block[2],[single]$block[3],[single]$block[4]) } finally { $brush.Dispose() }
            }
        }
        $bitmap.Save($png,[Drawing.Imaging.ImageFormat]::Png)
        $images += ,@($size,$png.ToArray())
        if ($size -eq 256) { $bitmap.Save((Join-Path $output 'Airport-Departures-icon.png'),[Drawing.Imaging.ImageFormat]::Png) }
    } finally { $drawing.Dispose();$bitmap.Dispose();$png.Dispose() }
}
$icon = Join-Path $output 'app.ico'
$writer = [IO.BinaryWriter]::new([IO.File]::Create($icon))
try {
    $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$images.Count)
    $offset=6+16*$images.Count
    foreach ($entry in $images) {
        $dimension=if($entry[0] -eq 256){0}else{$entry[0]}
        $writer.Write([byte[]]@($dimension,$dimension,0,0));$writer.Write([uint16]1);$writer.Write([uint16]32)
        $writer.Write([uint32]$entry[1].Length);$writer.Write([uint32]$offset);$offset+=$entry[1].Length
    }
    foreach ($entry in $images) { $writer.Write([byte[]]$entry[1]) }
} finally { $writer.Dispose() }
$arguments = @('/nologo','/target:winexe','/optimize+','/platform:anycpu','/warnaserror+','/codepage:65001',
    "/out:$exe", "/win32icon:$icon", $(if($ScreenSaver){"/win32manifest:$root\src\shared\legacy\screen-saver.manifest"}else{"/win32manifest:$source\app.manifest"}),
    $(if($Check){'/main:ChnDepartures.ChnChecks'}elseif($ScreenSaver){'/main:ChnDepartures.ChnScreenSaver'}else{'/main:ChnDepartures.Program'}),
    "/resource:$root\assets\fonts\pek-departures\HarmonyOS.gz,Chn.Font.HarmonyOS.gz")
foreach ($name in @('Program.cs','AirportCatalog.cs','AirportModule.cs','MainWindow.cs','UnifiedFooter.cs','DisplayFonts.cs','ChnScreenSaver.cs')) { $arguments += (Join-Path $source $name) }
$logos = Join-Path $root 'assets\logos'
$inputs = & (Join-Path $root 'tools\build\compiler-inputs.ps1') -Framework (Split-Path -Parent $compiler) -Module Host
$arguments += '/define:CHN_HOST,PKX_HD,PKX_SAVER'
$arguments += $inputs.References + $inputs.Resources + $inputs.Sources
foreach ($module in @('Fids.Core', 'XMN', 'FRA_T1', 'ITM', 'HND')) {
    $arguments += "/reference:$output\modules\$module.dll"
}
foreach ($name in @('IntegratedWindow.cs','IntegratedFeeds.cs','FidsDisplay.cs','FidsModuleLoader.cs','SaverProfiles.cs','SaverOptions.cs','PlaybackOptions.cs')) {
    $arguments += (Join-Path $source $name)
}
if($Check){
    foreach ($name in @('ChnChecks.cs','ChnSaverChecks.cs','IntegratedChecks.cs','AirlineLogoChecks.cs','AirlineLogoCatalog.cs')) { $arguments += (Join-Path $source $name) }
    $arguments += "/resource:$logos\itami-assets\labels.tsv,Chn.LogoCatalog.Labels"
    $arguments += "/resource:$logos\haneda-assets\coverage.tsv,Chn.LogoCatalog.Haneda"
    $arguments += "/resource:$root\docs\pvg-airline-coverage.tsv,Chn.LogoCatalog.Pvg"
    $arguments += "/resource:$root\docs\hkg-airline-coverage.tsv,Chn.LogoCatalog.Hkg"
    $arguments += "/resource:$root\docs\fra-airline-coverage.tsv,Chn.LogoCatalog.Fra"
    $arguments += "/resource:$root\docs\airport-airline-coverage.tsv,Chn.LogoCatalog.Airports"
    $arguments += "/resource:$root\docs\alliance-airline-coverage.tsv,Chn.LogoCatalog.Alliances"
}
& (Join-Path $root 'tools\build\Invoke-CSharpCompiler.ps1') -Compiler $compiler -Destination $output -Arguments $arguments -UseSharedRuntimeAssets
Copy-Item -LiteralPath (Join-Path $source 'app.config') -Destination ($exe + '.config')
Get-Item -LiteralPath $exe
