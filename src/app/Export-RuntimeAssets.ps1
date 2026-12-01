param(
    [Parameter(Mandatory=$true)][string]$RuntimeRoot,
    [Parameter(Mandatory=$true)][string]$AssemblyName,
    [Parameter(Mandatory=$true)][string[]]$CompilerArguments
)
$ErrorActionPreference = 'Stop'
$index = [System.Collections.Generic.SortedDictionary[string,string]]::new([StringComparer]::Ordinal)
$paths = @{}
foreach ($argument in $CompilerArguments) {
    if ($argument -notmatch '^/resource:(.+),([^,]+)$') {
        $argument
        continue
    }
    $source = $Matches[1]
    $name = $Matches[2]
    if (!$paths.ContainsKey($source)) {
        $extension = [IO.Path]::GetExtension($source).ToLowerInvariant()
        $category = switch ($extension) {
            '.gz' { 'fonts' }
            '.ttf' { 'fonts' }
            '.otf' { 'fonts' }
            { $_ -in @('.png', '.jpg', '.gif', '.bmp') } {
                if ($name -match 'Airport\.png$') { 'ui' } else { 'logos' }
            }
            default { 'data' }
        }
        $hash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant()
        $relative = 'assets/{0}/{1}{2}' -f $category, $hash, $extension
        $destination = Join-Path $RuntimeRoot $relative
        if (!(Test-Path -LiteralPath $destination)) {
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
            [IO.File]::Copy($source, $destination)
        }
        $paths[$source] = $relative
    }
    if ($index.ContainsKey($name)) { throw "Duplicate resource '$name' in $AssemblyName." }
    $index.Add($name, $paths[$source])
}
$indexDirectory = Join-Path $RuntimeRoot 'resources'
[IO.Directory]::CreateDirectory($indexDirectory) | Out-Null
$lines = foreach ($entry in $index.GetEnumerator()) { "$($entry.Key)`t$($entry.Value)" }
[IO.File]::WriteAllLines((Join-Path $indexDirectory "$AssemblyName.tsv"), [string[]]@($lines), [Text.UTF8Encoding]::new($false))
