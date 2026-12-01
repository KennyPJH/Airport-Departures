param([string]$OutputPath, [switch]$Check, [switch]$ScreenSaver)
$ErrorActionPreference = 'Stop'
$source = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent $source)
$output = Join-Path $root 'outputs\airport-departures'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$exe = if ($OutputPath) { [IO.Path]::GetFullPath($OutputPath) } else { Join-Path $output $(if($ScreenSaver){'Airport-Departures.scr'}else{'Airport-Departures.exe'}) }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$modules = [ordered]@{
    PEK_T3 = 'outputs\pek-departures\PEK-T3-Departures.exe'
    PEK_T2 = 'outputs\pek-t2-departures\PEK-T2-Departures.exe'
    HKG = 'outputs\hkg-departures\HKG Departures.exe'
    PKX = 'outputs\pkx-departures\PKX-Departures-HD.exe'
    CAN_T2 = 'outputs\can-t2-departures\CAN-T2-Departures.exe'
    CAN_T3 = 'outputs\can-t3-departures\CAN-T3-Departures.exe'
    XMN = 'outputs\xmn-departures\XMN-Departures.exe'
}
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
    "/out:$exe", "/win32icon:$icon", $(if($ScreenSaver){"/win32manifest:$root\work\shared-departures\screen-saver.manifest"}else{"/win32manifest:$source\app.manifest"}),
    $(if($Check){'/main:ChnDepartures.ChnChecks'}elseif($ScreenSaver){'/main:ChnDepartures.ChnScreenSaver'}else{'/main:ChnDepartures.Program'}),
    "/resource:$root\work\pek-departures\fonts\HarmonyOS.gz,Chn.Font.HarmonyOS.gz")
$manifest = @('Module`tVersion`tSHA256`tSource'.Replace('`t',"`t"))
foreach ($id in $modules.Keys) {
    $path = Join-Path $root $modules[$id]
    $file = Get-Item -LiteralPath $path
    $arguments += "/resource:$path,Chn.Module.$id"
    $manifest += $id+"`t"+$file.VersionInfo.FileVersion+"`t"+(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash+"`t"+$modules[$id]
}
[IO.File]::WriteAllLines((Join-Path $output 'modules.tsv'),$manifest,[Text.UTF8Encoding]::new($true))
foreach ($name in @('Program.cs','AirportCatalog.cs','AirportModule.cs','MainWindow.cs','UnifiedFooter.cs','DisplayFonts.cs','ChnScreenSaver.cs')) { $arguments += (Join-Path $source $name) }
$fids = Join-Path $root 'fids-desktop'
$inputs = & (Join-Path $fids 'src\can-t2-departures\compiler-inputs.ps1') -Framework (Split-Path -Parent $compiler)
$arguments += '/define:CHN_HOST,PKX_HD,PKX_SAVER'
$arguments += $inputs.References + $inputs.Resources + $inputs.Sources
$arguments += @(& (Join-Path $source 'airline-resources.ps1') -Root $root)
foreach ($name in @('IntegratedWindow.cs','IntegratedFeeds.cs','FidsDisplay.cs','SaverProfiles.cs','SaverOptions.cs')) {
    $arguments += (Join-Path $source $name)
}
if($Check){
    foreach ($name in @('ChnChecks.cs','ChnSaverChecks.cs','IntegratedChecks.cs','AirlineLogoChecks.cs','AirlineLogoCatalog.cs')) { $arguments += (Join-Path $source $name) }
    $arguments += "/resource:$fids\src\can-t2-departures\itami-assets\labels.tsv,Chn.LogoCatalog.Labels"
    $arguments += "/resource:$fids\src\can-t2-departures\haneda-assets\coverage.tsv,Chn.LogoCatalog.Haneda"
    $arguments += "/resource:$root\docs\pvg-airline-coverage.tsv,Chn.LogoCatalog.Pvg"
    $arguments += "/resource:$root\docs\hkg-airline-coverage.tsv,Chn.LogoCatalog.Hkg"
    $arguments += "/resource:$root\docs\fra-airline-coverage.tsv,Chn.LogoCatalog.Fra"
    $arguments += "/resource:$root\docs\airport-airline-coverage.tsv,Chn.LogoCatalog.Airports"
    $arguments += "/resource:$root\docs\alliance-airline-coverage.tsv,Chn.LogoCatalog.Alliances"
}
$response = Join-Path $output ([guid]::NewGuid().ToString('N')+'.rsp')
$fontResource = [IO.Path]::ChangeExtension($response, 'resources')
try {
    $arguments += & (Join-Path $fids 'src\can-t2-departures\write-univers-resource.ps1') -ResourceFile $fontResource -Executable $exe
    [IO.File]::WriteAllLines($response,[string[]]@($arguments | ForEach-Object {'"'+$_+'"'}),[Text.UTF8Encoding]::new($true))
    & $compiler "@$response"
    if($LASTEXITCODE -ne 0){throw "Build failed: $LASTEXITCODE"}
} finally { Remove-Item -LiteralPath $response,$fontResource -Force -ErrorAction SilentlyContinue }
Get-Item -LiteralPath $exe
