param(
    [Parameter(Mandatory=$true)][string]$Compiler,
    [Parameter(Mandatory=$true)][string]$Destination,
    [Parameter(Mandatory=$true)][string[]]$Arguments
)
$ErrorActionPreference = 'Stop'
$response = Join-Path $Destination ([Guid]::NewGuid().ToString('N') + '.rsp')
try {
    $lines = $Arguments | ForEach-Object { '"' + $_ + '"' }
    [IO.File]::WriteAllLines($response, [string[]]$lines, [Text.UTF8Encoding]::new($true))
    & $Compiler "@$response"
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }
} finally {
    Remove-Item -LiteralPath $response -Force
}
