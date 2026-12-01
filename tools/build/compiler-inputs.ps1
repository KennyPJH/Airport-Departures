param(
    [Parameter(Mandatory=$true)][string]$Framework,
    [ValidateSet('All','Host','Fids.Core','XMN','FRA_T1','ITM','HND')][string]$Module = 'All'
)
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$src = Join-Path $root 'src'
$ui = Join-Path $src 'ui'
$feeds = Join-Path $src 'data'
$shared = Join-Path $src 'shared'
$assets = Join-Path $root 'assets'
$logos = Join-Path $assets 'logos'
$data = Join-Path $assets 'data'
$xmn = Join-Path $assets 'ui\xmn'
$hostSources = @("$ui\shared\Program.cs", "$ui\can-fids\BoardView.cs", "$ui\can-fids\BoardView.Hd.cs",
    "$ui\can-fids\BoardView.Saver.cs", "$shared\BoardPages.cs", "$shared\ScriptText.cs")
$coreSources = @("$shared\legacy\PlaybackCadence.cs", "$feeds\can\FlightData.cs", "$feeds\can\DestinationResolver.cs", "$feeds\xmn\XmnFeed.cs",
    "$feeds\xmn\XmnDisplayData.cs", "$feeds\fra\FraFeed.cs", "$feeds\fra\FraRules.cs", "$feeds\shared\ItamiSources.cs",
    "$feeds\shared\BeijingFeed.cs", "$feeds\pek\BeijingFeed.Capital.cs", "$feeds\pek\CapitalFlightApi.cs",
    "$feeds\pkx\BeijingFeed.Daxing.cs", "$feeds\pkx\DaxingFlightApi.cs", "$feeds\hnd\HanedaFeed.cs", "$feeds\itm\ItamiFeed.cs",
    "$shared\DisplayFonts.cs", "$shared\DisplayDrawing.cs", "$shared\AirlineArtwork.cs", "$shared\DisplaySettings.cs",
    "$shared\DestinationLanguages.cs", "$shared\NativeStatus.cs", "$shared\AirlineLogos.cs")
$boardSources = [ordered]@{
    XMN = @("$ui\xmn-departures\XmnBoard.cs", "$ui\xmn-departures\XmnBoard.Portrait.cs")
    FRA_T1 = @("$ui\fra-departures\FraBoard.cs", "$ui\fra-departures\FraBoard.Rendering.cs", "$ui\fra-departures\FraTileFont.cs")
    ITM = @("$ui\itm-departures\ItamiBoard.cs")
    HND = @("$ui\hnd-departures\HanedaBoard.cs")
}

$fonts = @()
foreach ($family in @('SourceHanCNMedium', 'RobotoBlack')) {
    $fonts += "/resource:$assets\fonts\$family.gz,Pkx.Font.$family.gz"
}
$hostResources = @($fonts)
$hostResources += @(Get-ChildItem -LiteralPath "$logos\legacy-can-wordmarks" -Filter '*.png' | ForEach-Object {
    "/resource:$($_.FullName),Pkx.Logo.$($_.Name)"
})
$hostResources += @(Get-ChildItem -LiteralPath "$logos\legacy-can-symbols" -Filter '*.png' | ForEach-Object {
    "/resource:$($_.FullName),Can.Symbol.$($_.Name)"
})
$coreResources = @("/resource:$data\can-destinations.tsv,Can.Destinations", "/resource:$data\airports.tsv,Pkx.Airports",
    "/resource:$data\native-destinations.tsv,Native.Destinations", "/resource:$data\native-status.tsv,Native.Statuses")
$boardResources = @{
    XMN = @("/resource:$xmn\airport.png,Xmn.Airport.png", "/resource:$xmn\aero-dili.png,Xmn.AeroDili.png",
        "/resource:$xmn\batik-air-malaysia.png,Xmn.Airline.OD.png")
    FRA_T1 = @("/resource:$assets\fonts\UniversLTStd-Cn.otf,Fra.Font.UniversLTStd-Cn.otf")
}
$boardResources.XMN += @(Get-ChildItem -LiteralPath "$xmn\airlines" -Filter '*.png' | ForEach-Object {
    "/resource:$($_.FullName),Xmn.Airline.$($_.Name)"
})
$boardResources.ITM = @(Get-ChildItem -LiteralPath "$logos\itami-assets\plates" -Filter '*.png' | ForEach-Object {
    "/resource:$($_.FullName),Itami.Plate.$($_.Name)"
})
$boardResources.HND = @(Get-ChildItem -LiteralPath "$logos\haneda-assets" -Filter '*.png' | ForEach-Object {
    "/resource:$($_.FullName),Haneda.Plate.$($_.Name)"
})

switch ($Module) {
    'All' {
        $sources = $hostSources + $coreSources + $boardSources.XMN + $boardSources.FRA_T1 + $boardSources.ITM + $boardSources.HND
        $resources = $hostResources + $coreResources + $boardResources.XMN + $boardResources.ITM + $boardResources.HND
    }
    'Host' {
        $sources = $hostSources
        $resources = $hostResources
    }
    'Fids.Core' {
        $sources = $coreSources
        $resources = $coreResources + @(& (Join-Path $src 'app\airline-resources.ps1') -Root $root)
    }
    default {
        $sources = $boardSources[$Module]
        $resources = $boardResources[$Module]
        if ($Module -eq 'XMN') { $resources += $fonts }
    }
}

$references = @("/reference:$Framework\System.Net.Http.dll", "/reference:$Framework\System.Web.Extensions.dll",
    "/reference:$Framework\WPF\PresentationCore.dll", "/reference:$Framework\WPF\WindowsBase.dll",
    "/reference:$Framework\WPF\PresentationFramework.dll", "/reference:$Framework\System.Xaml.dll")
[pscustomobject]@{ Sources = $sources; Resources = $resources; References = $references }
