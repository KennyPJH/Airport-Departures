$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $root 'bin\FIDS-Desktop.exe'))
$flags = [Reflection.BindingFlags]'Instance, Public, NonPublic'
$windowType = $assembly.GetType('PkxDepartures.DepartureWindow', $true)
$feedType = $assembly.GetType('PkxDepartures.XmnFeed', $true)
$parse = $feedType.GetMethod('Parse', [Reflection.BindingFlags]'Static, NonPublic')
$html = @'
<select name="ddlDomesticCity"><option value="SHE">S- 沈阳</option><option value="WNZ">W- 温州</option></select>
<select name="gw"><option value="TPE">T- 台北(桃园)</option></select>
<div class="lkzn_conent_righta3"><ul><li><a><img src="MF.gif">&nbsp;MF8039<br>NS8039</a>
<a>厦门航空</a><a>T3</a><a>温州</a><a>沈阳</a><a>6:05</a><a></a>
<a>9:00</a><a></a><a>允许登机</a><a>05</a></li>
<li><a>MF801</a><a>厦门航空</a><a>T3</a><a></a><a>悉尼</a><a>23:45</a><a>0:03</a>
<a>9:00</a><a></a><a>起飞</a><a>05</a></li>
<li><a>MF881</a><a>厦门航空</a><a>T3</a><a></a><a>台北(桃园)</a><a>0:10</a><a></a>
<a>2:00</a><a></a><a>候机</a><a>8L</a></li>
<li><a>8G882</a><a>8G</a><a>T3</a><a></a><a></a><a>0:15</a><a></a>
<a>6:00</a><a></a><a>正在值机</a><a>12</a></li></ul></div>
<h3>数据刷新时间:2026/11/23 23:55:00</h3>
'@
$data = $parse.Invoke($null, @($html))
$row = $data.Flights[0]
if ($data.Flights.Count -ne 4 -or $row.Number -ne 'MF8039' -or $row.Via -ne '温州' -or
    $row.Gate -cne '05' -or $row.Planned.TotalMinutes -ne 365 -or $row.Boarding.TotalMinutes -ne 325 -or
    $row.SharedNumbers.Count -ne 1 -or $row.SharedNumbers[0] -ne 'NS8039' -or
    $row.Status -ne '正在登机' -or
    $row.International -ne $false) {
    throw 'XMN source field mapping failed.'
}
$row = $data.Flights[2]
if ($row.Destination -ne '台北桃园' -or $row.International -ne $true -or $row.Boarding.TotalMinutes -ne 1405) {
    throw 'XMN cross-midnight regional boarding estimate failed.'
}
$row = $data.Flights[3]
if ($row.Number -ne '8G882' -or $row.Destination -ne '帝力' -or !$row.International -or $row.Boarding.TotalMinutes -ne 1410) {
    throw 'Aero Dili route and boarding estimate failed.'
}
$feedType.GetMethod('AssignDepartureDates', [Reflection.BindingFlags]'Static, NonPublic').Invoke($null, @($data))
if ($data.Flights[1].ActualDepartureAt -ne [DateTime]::new(2026, 11, 24, 0, 3, 0) -or
    $data.Flights[2].PlannedAt -ne [DateTime]::new(2026, 11, 24, 0, 10, 0)) {
    throw 'Expected and actual departure date rollover failed.'
}
try {
    $parse.Invoke($null, @('<html>unexpected response</html>')) | Out-Null
    throw 'Invalid source response was accepted.'
} catch {
    if ($_.Exception.GetBaseException() -isnot [System.IO.InvalidDataException]) { throw }
}

$boardType = $assembly.GetType('PkxDepartures.XmnBoard', $true)
$filterType = $assembly.GetType('PkxDepartures.XmnFilter', $true)
$englishStatus = $boardType.GetMethod('EnglishStatus', [Reflection.BindingFlags]'Static, NonPublic')
if ($englishStatus.Invoke($null, @('正在登机')) -ne 'Boarding') { throw 'English boarding status failed.' }
$isVisible = $boardType.GetMethod('IsVisible', [Reflection.BindingFlags]'Static, NonPublic')
$now = [DateTime]::new(2026, 11, 23, 23, 58, 0)
$rowType = $row.GetType()
$plannedAt = $rowType.GetField('PlannedAt')
$actualAt = $rowType.GetField('ActualDepartureAt')
$all = [Enum]::Parse($filterType, 'All')
$plannedAt.SetValue($row, $now.Date.AddDays(1).AddHours(4))
if (!$isVisible.Invoke($null, @($row, $now, $all))) { throw '04:00 departure should be shown.' }
$status = $rowType.GetField('Status')
foreach ($pendingStatus in @('', '计划', '未开始值机')) {
    $status.SetValue($row, $pendingStatus)
    if ($isVisible.Invoke($null, @($row, $now, $all))) { throw "Pre-check-in departure was shown: $pendingStatus" }
}
foreach ($activeStatus in @('正在值机', '候机', '正在登机', '延误', '取消')) {
    $status.SetValue($row, $activeStatus)
    if (!$isVisible.Invoke($null, @($row, $now, $all))) { throw "Active departure was hidden: $activeStatus" }
}
$status.SetValue($row, '正在值机')
$plannedAt.SetValue($row, $now.Date.AddDays(1).AddHours(4).AddMinutes(1))
if ($isVisible.Invoke($null, @($row, $now, $all))) { throw 'Departure after 04:00 was shown.' }
$plannedAt.SetValue($row, $now.AddMinutes(-15))
$actualAt.SetValue($row, $now.AddMinutes(-15))
if (!$isVisible.Invoke($null, @($row, $now, $all))) { throw 'Departure exactly 15 minutes ago should be shown.' }
$actualAt.SetValue($row, $now.AddMinutes(-15).AddSeconds(-1))
if ($isVisible.Invoke($null, @($row, $now, $all))) { throw 'Departure older than 15 minutes was shown.' }

[Windows.Forms.Application]::EnableVisualStyles()
$window = [Activator]::CreateInstance($windowType, @($false, $true, $true))
try {
    $window.Show()
    [Windows.Forms.Application]::DoEvents()
    $xmn = $windowType.GetField('xmn', $flags).GetValue($window)
    $can = $windowType.GetField('board', $flags).GetValue($window)
    foreach ($field in @('flightTimeFont', 'dateTimeFont', 'portraitDateFont',
                        'operatorFont', 'portraitOperatorWithSharesFont', 'codeshareFont', 'portraitEnglishFont')) {
        $font = $boardType.GetField($field, $flags).GetValue($xmn)
        if ($font.FontFamily.Name -ne 'Roboto Black') { throw "XMN font fallback for $field." }
    }
    $loadLogo = $boardType.GetMethod('AirlineImage', $flags)
    $requiredLogos = 'CA ZH SC NX TV KY MU FM KN JD Y8 UQ 9H HU 8L FU CN PN GX GS GT 3U EU HO AQ CZ OQ MF NS RY CI BR AE IT B7 JX CX UO HX LT G5 DR GJ 9D 9C BK GY A6 DZ QW NH LH HB'
    foreach ($code in $requiredLogos.Split(' ')) {
        if (!$loadLogo.Invoke($xmn, [object[]]@([string]$code))) { throw "Missing airline artwork: $code" }
    }
    $nh = $loadLogo.Invoke($xmn, @('NH'))
    $nhImage = $nh.GetType().GetField('Image', $flags).GetValue($nh)
    if ($nhImage.Width -ne 512 -or $nhImage.Height -ne 131) { throw 'ANA wordmark proportions changed.' }
    $logos = $assembly.GetType('AirportBoards.AirlineLogos', $true)
    $badge = $logos.GetMethod('Badge', [Reflection.BindingFlags]'Static, NonPublic')
    $shandong = $badge.Invoke($null, @('SC'))
    if (!$shandong -or $shandong.Width -ne 128 -or $shandong.Height -ne 128 -or
        $shandong.GetPixel(0, 0).A -ne 0 -or $shandong.GetPixel(64, 64).A -ne 255) {
        throw 'The shared Shandong badge is missing or lacks its circular alpha mask.'
    }
    $demo = $xmn.GetType().GetProperty('Demo', $flags)
    $key = $windowType.GetMethod('ProcessCmdKey', $flags)
    $fra = $windowType.GetField('fra', $flags).GetValue($window)
    if (!$fra.Visible -or $xmn.Visible -or $can.Visible) { throw 'FRA switch failed.' }
    $fraPanels = $fra.GetType().GetProperty('Panels', $flags)
    $panelMenu = $windowType.GetField('layoutItem', $flags).GetValue($window).DropDownItems
    if ($fraPanels.GetValue($fra, $null) -ne 2) { throw 'FRA should start with two panels.' }
    $panelMenu[1].PerformClick()
    if ($fraPanels.GetValue($fra, $null) -ne 1 -or !$panelMenu[1].Checked) { throw 'FRA panel menu failed.' }
    $key.Invoke($window, @([Windows.Forms.Message]::new(), ([Windows.Forms.Keys]::Control -bor [Windows.Forms.Keys]::D4))) | Out-Null
    if ($fraPanels.GetValue($fra, $null) -ne 4 -or !$panelMenu[6].Checked) { throw 'FRA panel shortcut failed.' }
    $fraWindowOptions = $windowType.GetField('windowItem', $flags).GetValue($window).DropDownItems
    $fraHours = $fra.GetType().GetProperty('WindowHours', $flags)
    if ($fraHours.GetValue($fra, $null) -ne 2) { throw 'FRA should default to two hours.' }
    $fraWindowOptions[3].PerformClick()
    if ($fraHours.GetValue($fra, $null) -ne 4 -or !$fraWindowOptions[3].Checked) {
        throw 'FRA time window menu failed.'
    }
    $key.Invoke($window, @([Windows.Forms.Message]::new(), [Windows.Forms.Keys]::F9)) | Out-Null
    $key.Invoke($window, @([Windows.Forms.Message]::new(), [Windows.Forms.Keys]::F9)) | Out-Null
    $sourceMenu = $windowType.GetField('sourceItem', $flags).GetValue($window)
    $xmnDemo = $sourceMenu.DropDownItems | Where-Object Text -eq '厦门 · XMN（演示）'
    $xmnDemo.PerformClick()
    [Windows.Forms.Application]::DoEvents()
    if (!$xmn.Visible -or $can.Visible -or !$demo.GetValue($xmn, $null)) { throw 'XMN startup failed.' }
    $nextPage = $xmn.GetType().GetField('nextPage', $flags)
    $english = $xmn.GetType().GetProperty('English', $flags)
    $tick = $xmn.GetType().GetMethod('TickAsync', $flags)
    $nextPage.SetValue($xmn, [DateTime]::MinValue)
    $tick.Invoke($xmn, @()).GetAwaiter().GetResult() | Out-Null
    if (!$english.GetValue($xmn, $null)) { throw 'XMN one-page English rotation failed.' }
    $nextPage.SetValue($xmn, [DateTime]::MinValue)
    $tick.Invoke($xmn, @()).GetAwaiter().GetResult() | Out-Null
    if ($english.GetValue($xmn, $null)) { throw 'XMN one-page Chinese rotation failed.' }
    $options = $windowType.GetField('xmnFilterOptions', $flags).GetValue($window)
    $visible = $boardType.GetField('visibleFlights', $flags)
    foreach ($case in @(
        @{Index=1; Terminal='T3'; Overseas=$false},
        @{Index=2; Terminal='T3'; Overseas=$true},
        @{Index=3; Terminal='T4'}
    )) {
        $options[$case.Index].PerformClick()
        $shown = $visible.GetValue($xmn)
        if (!$options[$case.Index].Checked -or !$shown -or
            ($shown | Where-Object { $_.Terminal -ne $case.Terminal -or
                ($case.ContainsKey('Overseas') -and $_.International -ne $case.Overseas) })) {
            throw "Terminal filter $($case.Index) failed."
        }
    }
    $options[0].PerformClick()
    $portrait = $panelMenu[4]
    $landscape = $panelMenu[1]
    $pageSize = $boardType.GetProperty('PageSize', $flags)
    $page = $boardType.GetField('page', $flags)
    $originalWidth = $window.Width
    $portrait.PerformClick()
    if (!$portrait.Checked -or $landscape.Checked -or $pageSize.GetValue($xmn, $null) -ne 8 -or $window.Width -ge $originalWidth) {
        throw 'Portrait layout or window resizing failed.'
    }
    $key.Invoke($window, @([Windows.Forms.Message]::new(), [Windows.Forms.Keys]::Right)) | Out-Null
    if ($page.GetValue($xmn) -ne 1) { throw 'Portrait pagination failed.' }
    $portraitWidth = $window.Width
    $key.Invoke($window, @([Windows.Forms.Message]::new(), [Windows.Forms.Keys]::F11)) | Out-Null
    if ($window.FormBorderStyle -ne 'None' -or !$portrait.Checked) { throw 'Portrait fullscreen failed.' }
    $key.Invoke($window, @([Windows.Forms.Message]::new(), [Windows.Forms.Keys]::Escape)) | Out-Null
    if ($window.FormBorderStyle -ne 'Sizable' -or $window.Width -ne $portraitWidth -or !$portrait.Checked) {
        throw 'Portrait fullscreen restoration failed.'
    }
    $landscape.PerformClick()
    if (!$landscape.Checked -or $portrait.Checked -or $pageSize.GetValue($xmn, $null) -ne 11 -or
        $page.GetValue($xmn) -ne 0 -or $window.Width -ne $originalWidth) { throw 'Landscape restoration failed.' }
    $key.Invoke($window, @([Windows.Forms.Message]::new(), [Windows.Forms.Keys]::F9)) | Out-Null
    if ($xmn.Visible -or !$can.Visible) { throw 'CAN switch failed.' }
    $key.Invoke($window, @([Windows.Forms.Message]::new(), [Windows.Forms.Keys]::F9)) | Out-Null
    if (!$fra.Visible -or $xmn.Visible -or $can.Visible) { throw 'FRA switch failed.' }
    $key.Invoke($window, @([Windows.Forms.Message]::new(), [Windows.Forms.Keys]::F9)) | Out-Null
    $key.Invoke($window, @([Windows.Forms.Message]::new(), [Windows.Forms.Keys]::F9)) | Out-Null
    if (!$xmn.Visible -or $can.Visible -or $demo.GetValue($xmn, $null)) { throw 'F9 did not switch back to the live XMN source.' }
    $key.Invoke($window, @([Windows.Forms.Message]::new(), [Windows.Forms.Keys]::F11)) | Out-Null
    [Windows.Forms.Application]::DoEvents()
    if ($window.FormBorderStyle -ne 'None' -or !$xmn.Visible) { throw 'XMN fullscreen failed.' }
    $key.Invoke($window, @([Windows.Forms.Message]::new(), [Windows.Forms.Keys]::Escape)) | Out-Null
    if ($window.FormBorderStyle -ne 'Sizable') { throw 'XMN fullscreen exit failed.' }
} finally {
    $window.Close()
    $window.Dispose()
}
Write-Output 'PASS: XMN airline coverage and badge proportions, boarding status, codeshare mapping, departure limits, terminal menu, bilingual rotation, portrait layout/paging, airport switching and fullscreen.'
