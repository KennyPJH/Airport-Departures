param([switch]$Check)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$buildRoot = Join-Path $root 'outputs'
[IO.Directory]::CreateDirectory($buildRoot) | Out-Null
$buildRoot = (Resolve-Path -LiteralPath $buildRoot).Path
$output = Join-Path $buildRoot 'airport-departures'
$stage = Join-Path $buildRoot ('.airport-departures-' + [guid]::NewGuid().ToString('N'))
$modules = Join-Path $stage 'modules'
[IO.Directory]::CreateDirectory($modules) | Out-Null
$stage = (Resolve-Path -LiteralPath $stage).Path
if ([IO.Path]::GetDirectoryName($stage) -ne $buildRoot) { throw 'Unexpected staging directory.' }
$shell = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
function Invoke-Build([string]$script, [string[]]$options = @()) {
    & $shell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root $script) @options
    if ($LASTEXITCODE -ne 0) { throw "Build failed: $script (exit $LASTEXITCODE)" }
}
$definitions = [ordered]@{
    HKG = @('hkg-departures')
    PKX = @('pkx-departures', '-Hd')
    PEK_T3 = @('pek-t3-departures')
    PEK_T2 = @('pek-t2-departures')
    CAN_T2 = @('can-t2-departures', '-Hd')
    CAN_T3 = @('can-t3-departures', '-Hd')
}
$previousRuntimeRoot = $env:AIRPORT_DEPARTURES_RUNTIME_ROOT
$env:AIRPORT_DEPARTURES_RUNTIME_ROOT = $stage
try {
    $manifest = @("Module`tVersion`tSHA256`tFile")
    foreach ($id in $definitions.Keys) {
        $config = $definitions[$id]
        $module = Join-Path $modules "$id.dll"
        Write-Host "Building $id ..."
        $options = @('-OutputPath', $module) + @($config | Select-Object -Skip 1)
        Invoke-Build "src\ui\$($config[0])\build.ps1" $options
        $version = [Reflection.AssemblyName]::GetAssemblyName($module).Version
        $hash = (Get-FileHash -LiteralPath $module).Hash
        $manifest += "$id`t$version`t$hash`tmodules/$id.dll"
    }
    foreach ($id in @('Fids.Core', 'XMN', 'FRA_T1', 'ITM', 'HND')) {
        $module = Join-Path $modules "$id.dll"
        Write-Host "Building $id ..."
        Invoke-Build 'tools\build\build-fids-module.ps1' @('-Module', $id, '-OutputPath', $module)
        $version = [Reflection.AssemblyName]::GetAssemblyName($module).Version
        $hash = (Get-FileHash -LiteralPath $module).Hash
        $manifest += "$id`t$version`t$hash`tmodules/$id.dll"
    }
    $manifestPath = Join-Path $stage 'modules.tsv'
    [IO.File]::WriteAllLines($manifestPath, $manifest, [Text.UTF8Encoding]::new($false))
    Invoke-Build 'src\app\build.ps1'
    Invoke-Build 'src\app\build.ps1' @('-ScreenSaver')
    $exe = Join-Path $stage 'Airport-Departures.exe'
    $fileVersion = [version](Get-Item -LiteralPath $exe).VersionInfo.FileVersion
    $version = $fileVersion.ToString(3)
    Copy-Item -LiteralPath $exe -Destination (Join-Path $stage "Airport-Departures-$version.exe")
    Copy-Item -LiteralPath (Join-Path $stage 'Airport-Departures.scr') -Destination (Join-Path $stage "Airport-Departures-$version.scr")
    foreach ($extension in 'exe','scr') {
        Copy-Item -LiteralPath (Join-Path $stage "Airport-Departures.$extension.config") -Destination (Join-Path $stage "Airport-Departures-$version.$extension.config")
    }

    if ($Check) {
        $test = Join-Path $stage 'Airport-Checks.exe'
        Invoke-Build 'src\app\build.ps1' @('-Check', '-OutputPath', $test)
        $results = Join-Path $stage 'validation'
        $argsLine = '"' + $results + '" "' + $manifestPath + '"'
        $process = Start-Process -FilePath $test -ArgumentList $argsLine -WorkingDirectory $env:WINDIR -WindowStyle Hidden -PassThru -Wait
        if ($process.ExitCode -ne 0) { throw "Validation failed. See $results" }
        Get-Content -LiteralPath (Join-Path $results 'result.txt')
    }
} finally {
    $env:AIRPORT_DEPARTURES_RUNTIME_ROOT = $previousRuntimeRoot
}

if (Test-Path -LiteralPath $output) {
    $resolvedOutput = (Resolve-Path -LiteralPath $output).Path
    if ($resolvedOutput -ne $output -or [IO.Path]::GetDirectoryName($resolvedOutput) -ne $buildRoot -or
        (Get-Item -LiteralPath $output).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        throw 'Unexpected existing runtime directory.'
    }
    $backup = Join-Path $buildRoot ('airport-departures.previous-' + [guid]::NewGuid().ToString('N'))
    Move-Item -LiteralPath $output -Destination $backup
}
try {
    Move-Item -LiteralPath $stage -Destination $output
} catch {
    if ($backup) { Move-Item -LiteralPath $backup -Destination $output }
    throw
}
if ($backup) {
    if ((Resolve-Path -LiteralPath $backup).Path -ne $backup -or [IO.Path]::GetDirectoryName($backup) -ne $buildRoot) {
        throw 'Unexpected previous runtime directory.'
    }
    Remove-Item -LiteralPath $backup -Recurse -Force
}
Write-Host "Ready: $(Join-Path $output 'Airport-Departures.exe')"
