param(
    [Parameter(Mandatory=$true)][string]$ResourceFile,
    [Parameter(Mandatory=$true)][string]$Executable
)
$ErrorActionPreference = 'Stop'
$fontPath = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'assets\fonts\UniversLTStd-Cn.otf'
$font = [IO.File]::OpenRead($fontPath)
try {
    $writer = [Resources.ResourceWriter]::new($ResourceFile)
    try { $writer.AddResource('fonts/universltstd-cn.otf', $font, $true) }
    finally { $writer.Dispose() }
} finally { $font.Dispose() }
$name = [IO.Path]::GetFileNameWithoutExtension($Executable)
"/resource:$ResourceFile,$name.g.resources"
