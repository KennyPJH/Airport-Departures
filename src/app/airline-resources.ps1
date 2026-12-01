param([Parameter(Mandatory=$true)][string]$Root, [switch]$CompactOnly)
$logos = Join-Path $Root 'assets\logos'
$xmn = Join-Path $Root 'assets\ui\xmn'
$custom = Join-Path $logos 'shared'
$legacyXmn = Join-Path $Root 'assets\ui\xmn-departures'
$curated = @(Get-ChildItem -LiteralPath "$custom\symbols" -File -Filter '*.png')
foreach ($image in $curated) {
    "/resource:$($image.FullName),Airline.Compact.$($image.Name)"
}
# The four short-haul AirAsia carriers use the same compact artwork.
$airAsia = @('FD', 'QZ', 'Z2')
foreach ($code in $airAsia) {
    "/resource:$custom\symbols\AK.png,Airline.Compact.$code.png"
}
# Preserve the precomposed Air Macau circle from the original FIDS Xiamen board.
$xmnAirMacau = Join-Path $xmn 'airlines\NX.png'
"/resource:$xmnAirMacau,Airline.Badge.NX.png"

# Batik Air Indonesia and Batik Air Malaysia use the same compact emblem.
$batik = Join-Path $logos 'can-t3-departures\symbols\OD.png'
foreach ($code in @('ID', 'OD')) {
    "/resource:$batik,Airline.Compact.$code.png"
}
$symbols = @(
    "$logos\can-t3-departures\symbols",
    "$logos\pek-departures\symbols",
    "$logos\legacy-can-symbols",
    "$xmn\airlines",
    "$legacyXmn\airlines",
    "$logos\can-t2-departures\symbols",
    "$logos\xmn-departures\symbols"
)
$artwork = @(
    "$logos\itami-assets\artwork",
    "$logos\legacy-can-wordmarks",
    "$logos\pkx-departures\logos",
    "$logos\pek-departures\logos",
    "$logos\can-t3-departures\logos",
    "$logos\can-t2-departures\logos",
    "$logos\xmn-departures\logos",
    "$logos\itami-assets\plates"
)
$seenSymbols = @{}
foreach ($group in @(@('Symbol', $symbols), @('Wordmark', $artwork))) {
    $seen = @{}
    if ($group[0] -eq 'Symbol') {
        foreach ($image in $curated) { $seen[$image.BaseName] = $true }
        foreach ($code in $airAsia) { $seen[$code] = $true }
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
