param(
    [Parameter(Mandatory=$true)][string]$Compiler,
    [Parameter(Mandatory=$true)][string]$Destination,
    [Parameter(Mandatory=$true)][string[]]$Arguments,
    [switch]$UseSharedRuntimeAssets
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (!$UseSharedRuntimeAssets) { $Arguments += Join-Path $root 'src\shared\RuntimeAssets.cs' }
$runtime = $env:AIRPORT_DEPARTURES_RUNTIME_ROOT
if ($runtime) {
    $output = $Arguments | Where-Object { $_.StartsWith('/out:') }
    $name = [IO.Path]::GetFileNameWithoutExtension($output.Substring(5))
    if ([IO.Path]::GetExtension($output) -eq '.dll') {
        $Arguments = @('/target:library') + @($Arguments | Where-Object { $_ -notmatch '^/(target|main|win32manifest|win32icon):' })
    }
    $Arguments = @(& (Join-Path $root 'src\app\Export-RuntimeAssets.ps1') -RuntimeRoot $runtime -AssemblyName $name -CompilerArguments $Arguments)
}
$response = Join-Path $Destination ([Guid]::NewGuid().ToString('N') + '.rsp')
try {
    $lines = $Arguments | ForEach-Object { '"' + $_ + '"' }
    [IO.File]::WriteAllLines($response, [string[]]$lines, [Text.UTF8Encoding]::new($true))
    & $Compiler "@$response"
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }
} finally {
    Remove-Item -LiteralPath $response -Force
}
