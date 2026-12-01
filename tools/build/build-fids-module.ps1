param(
    [Parameter(Mandatory=$true)][ValidateSet('Fids.Core','XMN','FRA_T1','ITM','HND')][string]$Module,
    [Parameter(Mandatory=$true)][string]$OutputPath
)
$ErrorActionPreference = 'Stop'
$runtime = $env:AIRPORT_DEPARTURES_RUNTIME_ROOT
if (!$runtime) { throw 'Run build-all.ps1 to assemble the runtime directory.' }

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$inputs = & (Join-Path $PSScriptRoot 'compiler-inputs.ps1') -Framework (Split-Path -Parent $compiler) -Module $Module
$arguments = @('/nologo', '/target:library', '/optimize+', '/platform:anycpu', '/warnaserror+', '/codepage:65001', "/out:$OutputPath")
$arguments += $inputs.References + $inputs.Sources + $inputs.Resources
if ($Module -ne 'Fids.Core') { $arguments += "/reference:$runtime\modules\Fids.Core.dll" }
if ($Module -eq 'HND') { $arguments += "/reference:$runtime\modules\ITM.dll" }
switch ($Module) {
    'Fids.Core' { $arguments += (Join-Path $PSScriptRoot 'FidsCore.AssemblyInfo.cs') }
    'ITM' { $arguments += (Join-Path $PSScriptRoot 'Itami.AssemblyInfo.cs') }
}
$arguments += (Join-Path $PSScriptRoot 'FidsModule.AssemblyInfo.cs')

$parameters = @{
    Compiler = $compiler
    Destination = (Split-Path -Parent $OutputPath)
    Arguments = $arguments
    UseSharedRuntimeAssets = ($Module -ne 'Fids.Core')
}
& (Join-Path $PSScriptRoot 'Invoke-CSharpCompiler.ps1') @parameters
Get-Item -LiteralPath $OutputPath
