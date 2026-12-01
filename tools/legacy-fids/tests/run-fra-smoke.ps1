param([switch]$Live, [switch]$RequireUnivers)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$repository = Split-Path -Parent (Split-Path -Parent $root)
$source = Join-Path $repository 'src\ui\fra-departures'
$shared = Join-Path $repository 'src\shared'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$framework = Split-Path -Parent $compiler
$result = Join-Path $root ('test-results\fra-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $result -Force | Out-Null
$exe = Join-Path $result 'FraSmoke.exe'
$fontResource = Join-Path $result 'univers.resources'
try {
    $fontArgument = & (Join-Path $root 'write-univers-resource.ps1') -ResourceFile $fontResource -Executable $exe
    & $compiler /nologo /target:exe /codepage:65001 /warnaserror+ "/out:$exe" $fontArgument "/reference:$framework\System.Net.Http.dll" `
    "/reference:$framework\System.Web.Extensions.dll" "/reference:$framework\WPF\PresentationCore.dll" `
    "/reference:$framework\WPF\WindowsBase.dll" "/reference:$framework\WPF\PresentationFramework.dll" "/reference:$framework\System.Xaml.dll" `
    "$source\FraBoard.cs" "$source\FraBoard.Rendering.cs" "$repository\src\data\fra\FraFeed.cs" `
    "$repository\src\data\fra\FraRules.cs" "$source\FraTileFont.cs" "$shared\DestinationLanguages.cs" "$shared\RuntimeAssets.cs" "$shared\NativeStatus.cs" "$PSScriptRoot\FraSmoke.cs"
    if ($LASTEXITCODE -ne 0) { throw 'FRA test build failed.' }
} finally { Remove-Item -LiteralPath $fontResource -Force -ErrorAction SilentlyContinue }
Write-Output "FRA test results in $result"
$options = @()
if ($Live) { $options += '--live' }
if ($RequireUnivers) { $options += '--require-univers' }
& $exe $result @options
if ($LASTEXITCODE -ne 0) { throw 'FRA smoke check failed.' }
