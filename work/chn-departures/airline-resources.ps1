param([Parameter(Mandatory=$true)][string]$Root, [switch]$CompactOnly)
$fids = Join-Path $Root 'fids-desktop\src\can-t2-departures'
$custom = Join-Path $Root 'fids-desktop\src\shared-departures\airline-assets'
$work = Join-Path $Root 'work'
$curated = @(Get-ChildItem -LiteralPath "$custom\symbols" -File -Filter '*.png')
foreach ($image in $curated) {
    "/resource:$($image.FullName),Airline.Compact.$($image.Name)"
}
# Batik Air Indonesia and Batik Air Malaysia use the same compact emblem.
$batik = Join-Path $work 'can-t3-departures\symbols\OD.png'
foreach ($code in @('ID', 'OD')) {
    "/resource:$batik,Airline.Compact.$code.png"
}
$symbols = @(
    "$work\can-t3-departures\symbols",
    "$work\pek-departures\symbols",
    "$fids\symbols",
    "$fids\xmn-assets\airlines",
    "$work\xmn-departures\xmn-assets\airlines",
    "$work\can-t2-departures\symbols",
    "$work\xmn-departures\symbols"
)
$artwork = @(
    "$fids\itami-assets\artwork",
    "$fids\logos",
    "$work\pkx-departures\logos",
    "$work\pek-departures\logos",
    "$work\can-t3-departures\logos",
    "$work\can-t2-departures\logos",
    "$work\xmn-departures\logos",
    "$fids\itami-assets\plates"
)
$seenSymbols = @{}
foreach ($group in @(@('Symbol', $symbols), @('Wordmark', $artwork))) {
    $seen = @{}
    if ($group[0] -eq 'Symbol') {
        foreach ($image in $curated) { $seen[$image.BaseName] = $true }
        $seen['ID'] = $true
        $seen['OD'] = $true
    }
    foreach ($folder in $group[1]) {
        # Git omits empty optional artwork directories on a clean checkout.
        if (!(Test-Path -LiteralPath $folder -PathType Container)) { continue }
        foreach ($image in (Get-ChildItem -LiteralPath $folder -File -Filter '*.png')) {
            $code = $image.BaseName.ToUpperInvariant()
            if ($code -notmatch '^[A-Z0-9]{2}$' -or $seen.ContainsKey($code)) { continue }
            if ($group[0] -eq 'Wordmark' -and $CompactOnly -and $seenSymbols.ContainsKey($code)) { continue }
            $seen[$code] = $true
            "/resource:$($image.FullName),Airline.Shared.$($group[0]).$code.png"
        }
    }
    if ($group[0] -eq 'Symbol') { $seenSymbols = $seen }
}
