param([Parameter(Mandatory=$true)][string]$Framework)
$source = $PSScriptRoot
$sources = @("$source\Program.cs", "$source\BoardView.cs", "$source\BoardView.Hd.cs", "$source\FlightData.cs", "$source\DestinationResolver.cs", "$source\BoardPages.cs", "$source\DisplayFonts.cs", "$source\BoardView.Saver.cs")
$sources += @("$source\XmnBoard.cs", "$source\XmnBoard.Portrait.cs", "$source\XmnFeed.cs", "$source\AirlineArtwork.cs", "$source\FraBoard.cs", "$source\FraFeed.cs")
$sources += @("$source\FraBoard.Rendering.cs", "$source\FraRules.cs", "$source\FraTileFont.cs")
$sources += @("$source\DisplaySettings.cs", "$source\ItamiBoard.cs", "$source\HanedaBoard.cs", "$source\ItamiSources.cs", "$source\BeijingFeed.cs", "$source\HanedaFeed.cs", "$source\ItamiFeed.cs")

$resources = @("/resource:$source\destinations.tsv,Can.Destinations","/resource:$source\airports.tsv,Pkx.Airports")
foreach ($family in @('SourceHanCNMedium', 'RobotoBlack')) {
    $resources += "/resource:$source\fonts\$family.gz,Pkx.Font.$family.gz"
}
$resources += @(Get-ChildItem -LiteralPath "$source\logos" -Filter '*.png' | ForEach-Object {
    "/resource:$($_.FullName),Pkx.Logo.$($_.Name)"
})
$resources += @(Get-ChildItem -LiteralPath "$source\symbols" -Filter '*.png' | ForEach-Object { "/resource:$($_.FullName),Can.Symbol.$($_.Name)" })
$languageSource = Join-Path (Split-Path -Parent $source) 'shared-departures'
$sources += @("$languageSource\DestinationLanguages.cs", "$languageSource\NativeStatus.cs", "$languageSource\ScriptText.cs", "$languageSource\AirlineLogos.cs")
$resources += "/resource:$languageSource\native-destinations.tsv,Native.Destinations"
$resources += "/resource:$languageSource\native-status.tsv,Native.Statuses"
$resources += "/resource:$source\xmn-assets\airport.png,Xmn.Airport.png"
$resources += "/resource:$source\xmn-assets\aero-dili.png,Xmn.AeroDili.png"
$resources += "/resource:$source\xmn-assets\batik-air-malaysia.png,Xmn.Airline.OD.png"
$resources += @(Get-ChildItem -LiteralPath "$source\xmn-assets\airlines" -Filter '*.png' | ForEach-Object {
    "/resource:$($_.FullName),Xmn.Airline.$($_.Name)"
})
$resources += @(Get-ChildItem -LiteralPath "$source\itami-assets\plates" -Filter '*.png' | ForEach-Object {
    "/resource:$($_.FullName),Itami.Plate.$($_.Name)"
})

$resources += @(Get-ChildItem -LiteralPath "$source\haneda-assets" -Filter '*.png' | ForEach-Object {
    "/resource:$($_.FullName),Haneda.Plate.$($_.Name)"
})

$references = @("/reference:$Framework\System.Net.Http.dll", "/reference:$Framework\System.Web.Extensions.dll",
    "/reference:$Framework\WPF\PresentationCore.dll", "/reference:$Framework\WPF\WindowsBase.dll",
    "/reference:$Framework\WPF\PresentationFramework.dll", "/reference:$Framework\System.Xaml.dll")
[pscustomobject]@{ Sources = $sources; Resources = $resources; References = $references }
