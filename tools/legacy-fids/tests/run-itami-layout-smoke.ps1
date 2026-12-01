$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $root 'bin\FIDS-Desktop.exe'))
$flags = [Reflection.BindingFlags]'Instance, Public, NonPublic'
$boardType = $assembly.GetType('PkxDepartures.ItamiBoard', $true)
$sourceType = $assembly.GetType('PkxDepartures.ItamiSources', $true)
$static = [Reflection.BindingFlags]'Static, NonPublic'
$make = $sourceType.GetMethod('Make', $static)
$beijing = $assembly.GetType('PkxDepartures.BeijingFeed', $true)
$daxingFlight = $beijing.GetNestedType('DaxingFlight', [Reflection.BindingFlags]::NonPublic)
$mapDaxing = $beijing.GetMethod('MapDaxing', $static)
$fixtureDate = [DateTime]::new(2026, 11, 27)
$item = [Activator]::CreateInstance($daxingFlight, $true)
$fields = @{
    orig='PKX'; aord='D'; dest='CAN'; arrAirportName='广州'; fltNo='CZ3100'; iata='CZ'
    depSchTime='2026-11-27 23:45:00'; depEstTime='2026-11-28 00:20:00'; gateDisp='B21'
}
foreach ($field in $fields.GetEnumerator()) { $daxingFlight.GetProperty($field.Key).SetValue($item, $field.Value) }
foreach ($case in @(
    @{Status='计划'; Revised=''; HasEstimate=$true},
    @{Status='预计'; Revised=''; HasEstimate=$true},
    @{Status='结束登机'; Revised=''; HasEstimate=$true},
    @{Status='延误'; Revised='00:20'; HasEstimate=$true},
    @{Status='航班取消'; Revised='欠航'; HasEstimate=$false}
)) {
    $daxingFlight.GetProperty('status').SetValue($item, $case.Status)
    $flight = $mapDaxing.Invoke($null, @($item, $fixtureDate))
    $flightType = $flight.GetType()
    $revision = $flightType.GetField('Revised', $flags).GetValue($flight)
    $estimate = $flightType.GetField('Estimate', $flags).GetValue($flight)
    if ($revision -ne $case.Revised -or ($null -ne $estimate) -ne $case.HasEstimate -or
        ($case.HasEstimate -and $estimate.Date -ne $fixtureDate.AddDays(1))) {
        throw "Unexpected PKX revision or window estimate for $($case.Status)."
    }
}
$daxingFlight.GetProperty('status').SetValue($item, '延误')
$daxingFlight.GetProperty('depEstTime').SetValue($item, '')
$flight = $mapDaxing.Invoke($null, @($item, $fixtureDate))
if ($flightType.GetField('Revised', $flags).GetValue($flight) -ne '' -or
    $flightType.GetField('RemarksEnglish', $flags).GetValue($flight) -ne 'Delayed') {
    throw 'A delayed flight without an ETA should report the delay in Remarks.'
}
'PASS: PKX revised departure, cancelled display and cross-midnight estimates.'

$parseCapital = $beijing.GetMethod('ParseCapital', $static)
foreach ($case in @(
    @{Code='EST'; Status='预计'; Estimate='2026-11-28 00:20'; Revised='00:20'; Remarks=''},
    @{Code='EST'; Status='预计'; Estimate='2026-11-27 23:45'; Revised=''; Remarks=''},
    @{Code='EST'; Status='预计'; Estimate='2026-11-27 23:40'; Revised=''; Remarks=''},
    @{Code=''; Status='延误'; Estimate=''; Revised=''; Remarks='Delayed'},
    @{Code=''; Status='延误登机'; Estimate='2026-11-28 00:20'; Revised='00:20'; Remarks='Boarding Delayed'},
    @{Code=''; Status='正在登机'; Estimate='2026-11-28 00:20'; Revised='00:20'; Remarks='Boarding'},
    @{Code='CAN'; Status=''; Estimate='2026-11-28 00:20'; Revised='欠航'; Remarks=''},
    @{Code='DPT'; Status=''; Estimate='2026-11-28 00:20'; Removed=$true}
)) {
    $payload = @{error_no=0; data=@(@{
        flight_no='CA1915'; airline='CA'; dep_airport='PEK'; dep_terminal='T3'; arr_airport='CGO'
        plan_dep_time='2026-11-27 23:45'; estimate_dep_time=$case.Estimate
        flight_status=$case.Code; flight_status_desc=$case.Status
    })} | ConvertTo-Json -Depth 4 -Compress
    $rows = $parseCapital.Invoke($null, @($payload.ToString(), 'T3', $fixtureDate))
    if ($case.Removed) {
        if ($rows.Count -ne 0) { throw 'An already departed PEK flight remained on the board.' }
        continue
    }
    if ($rows.Count -ne 1 -or $flightType.GetField('Revised', $flags).GetValue($rows[0]) -ne $case.Revised -or
        $flightType.GetField('RemarksEnglish', $flags).GetValue($rows[0]) -ne $case.Remarks) {
        throw "Unexpected PEK departure change or remarks for $($case.Code) $($case.Status) $($case.Estimate)."
    }
    $estimate = $flightType.GetField('Estimate', $flags).GetValue($rows[0])
    if (($case.Revised -eq '00:20' -and $estimate.Date -ne $fixtureDate.AddDays(1)) -or
        ($case.Code -eq 'CAN' -and $null -ne $estimate)) {
        throw 'PEK incorrectly interpreted an estimate across midnight or after cancellation.'
    }
}
'PASS: PEK estimated, boarding, delayed, cancelled and departed flight handling.'

$scheduleBoard = [Activator]::CreateInstance($boardType, $true)
try {
    $applyChanges = $boardType.GetMethod('ApplyCapitalScheduleChanges', $flags)
    foreach ($case in @(
        @{Plan='21:05'; Estimate=''; Status='计划'; Revised=''; Effective='21:05'},
        @{Plan='22:30'; Estimate=''; Status='延误'; Revised='22:30'; Effective='22:30'},
        @{Plan='22:30'; Estimate=''; Status='正在登机'; Revised='22:30'; Effective='22:30'},
        @{Plan='22:30'; Estimate='2026-11-27 22:45'; Status='正在登机'; Revised='22:45'; Effective='22:45'},
        @{Plan='22:30'; Estimate=''; Status='取消'; Revised='欠航'; Effective='22:30'},
        @{Plan='21:05'; Estimate=''; Status='计划'; Revised=''; Effective='21:05'}
    )) {
        $payload = @{error_no=0; data=@(@{
            flight_no='CA1915'; airline='CA'; dep_airport='PEK'; dep_terminal='T3'; arr_airport='CGO'
            plan_dep_time="2026-11-27 $($case.Plan)"; estimate_dep_time=$case.Estimate
            flight_status_desc=$case.Status
        })} | ConvertTo-Json -Depth 4 -Compress
        $rows = $parseCapital.Invoke($null, @($payload.ToString(), 'T3', $fixtureDate))
        $applyChanges.Invoke($scheduleBoard, @($rows, $fixtureDate))
        $row = $rows[0]
        if ($flightType.GetField('Time', $flags).GetValue($row).ToString('HH:mm') -ne '21:05' -or
            $flightType.GetField('Revised', $flags).GetValue($row) -ne $case.Revised -or
            $flightType.GetProperty('WindowTime', $flags).GetValue($row).ToString('HH:mm') -ne $case.Effective) {
            throw "PEK schedule revision failed for $($case.Plan) $($case.Status)."
        }
    }
} finally { $scheduleBoard.Dispose() }
'PASS: PEK later schedule announcements keep the original scheduled time and update Will Depart.'

$haneda = $assembly.GetType('PkxDepartures.HanedaFeed', $true)
$mapHaneda = $haneda.GetMethod('MapFlight', $static)
$flightRow = $haneda.GetNestedType('FlightRow', [Reflection.BindingFlags]::NonPublic)
$serializer = [System.Web.Script.Serialization.JavaScriptSerializer]::new()
foreach ($status in @('Final boarding call', 'Final Boarding Call', 'Final Call', 'Last Call')) {
    $payload = @{
        status = @{text=$status; category='boarding'}
        airlines = @(@{flightNumber='NH127'})
        area_name='Osaka(ITAMI)'; on_time='16:25'; date=@{}
    } | ConvertTo-Json -Depth 4 -Compress
    $item = $serializer.Deserialize($payload, $flightRow)
    $flight = $mapHaneda.Invoke($null, @($item, $fixtureDate, $null))
    if ($flightType.GetField('Remarks', $flags).GetValue($flight) -ne '最終案内' -or
        $flightType.GetField('RemarksEnglish', $flags).GetValue($flight) -cne $status -or
        -not $flightType.GetField('Boarding', $flags).GetValue($flight)) {
        throw "Unexpected Haneda final boarding status for '$status'."
    }
}
'PASS: HND final boarding statuses preserve English and show Japanese with the boarding lamp.'

$fixtures = @(
    @{Local='广州'; English='Guangzhou'},
    @{Local='上海虹桥'; English='Shanghai Hongqiao'},
    @{Local='北京（大兴）'; English='Beijing Daxing'},
    @{Local='曼谷素万那普'; English='Bangkok Suvarnabhumi'},
    @{Local='莫斯科谢列梅捷沃国际机场'; English='Moscow Sheremetyevo International Airport'},
    @{Local='伊斯坦布尔萨比哈·格克琴国际机场'; English='Istanbul Sabiha Gokcen International Airport'},
    @{Local='圣地亚哥德孔波斯特拉'; English='Santiago de Compostela'},
    @{Local='呼和浩特 / 乌兰巴托新成吉思汗机场'; English='Hohhot / Ulaanbaatar Chinggis Khaan International Airport'}
)
$out = Join-Path $root 'test-results\itami'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$board = [Activator]::CreateInstance($boardType, $true)
$sources = [Activator]::CreateInstance($sourceType, $true)
try {
    $source = $sourceType.GetField('Live', $flags).GetValue($sources)[0]
    $boardType.GetMethod('SelectSource', $flags).Invoke($board, @($source))
    $flights = $boardType.GetField('flights', $flags).GetValue($board)
    $time = [DateTimeOffset]::new(2026, 11, 27, 15, 0, 0, [TimeSpan]::FromHours(8))
    for ($i = 0; $i -lt $fixtures.Count; $i++) {
        $f = $fixtures[$i]
        $flights.Add($make.Invoke($null, @("MF$($i+1800)", 'MF', $time.AddMinutes(5*$i),
            $f.Local, $f.English, $null, '结束登机', 'Gate Closed', ($i+10).ToString(), $false)))
    }
    $boardType.GetMethod('ShowPage', $flags).Invoke($board, @($false))
    foreach ($size in @(@{Width=1480; Height=738; Suffix=''}, @{Width=960; Height=480; Suffix='-960'},
        @{Width=3840; Height=2160; Suffix='-4K'})) {
        $image = [Drawing.Bitmap]::new($size.Width, $size.Height)
        $graphics = [Drawing.Graphics]::FromImage($image)
        try {
            $graphics.Clear($board.BackColor)
            $boardType.GetMethod('Render', $flags).Invoke($board,
                @($graphics, [Drawing.Rectangle]::new(0, 0, $size.Width, $size.Height)))
            $image.Save((Join-Path $out ("ITAMI-Long-Destinations" + $size.Suffix + ".png")), [Drawing.Imaging.ImageFormat]::Png)
        } finally { $graphics.Dispose(); $image.Dispose() }
    }
    $layoutType = $assembly.GetType('PkxDepartures.ItamiLayout')
    $selectLayout = $boardType.GetMethod('SelectLayout', $flags)
    $turn = $boardType.GetMethod('Turn', $flags)
    for ($i = 8; $i -lt 80; $i++) {
        $f = $fixtures[$i % $fixtures.Count]
        $flights.Add($make.Invoke($null, @("MF$($i+1800)", 'MF', $time.AddMinutes(5*$i),
            $f.Local, $f.English, $null, '', '', ($i+10).ToString(), $false)))
    }
    foreach ($layout in @(@{Name='SideBySide'; Width=1920; Height=720; Flights=28},
        @{Name='Stacked'; Width=1080; Height=1920; Flights=34})) {
        $selectLayout.Invoke($board, @([Enum]::Parse($layoutType,$layout.Name)))
        $image = [Drawing.Bitmap]::new($layout.Width, $layout.Height)
        $graphics = [Drawing.Graphics]::FromImage($image)
        try {
            $graphics.Clear($board.BackColor)
            $arguments = @($graphics, [Drawing.Rectangle]::new(0, 0, $layout.Width, $layout.Height))
            $render = $boardType.GetMethod('Render', $flags)
            $render.Invoke($board, $arguments)
            $shown = $boardType.GetField('shown', $flags).GetValue($board)
            if ($shown.Length -ne $layout.Flights -or $shown[-1] -ne $flights[$layout.Flights - 1]) {
                throw 'Unexpected adaptive page size or row order.'
            }
            $image.Save((Join-Path $out ("ITAMI-" + $layout.Name + ".png")), [Drawing.Imaging.ImageFormat]::Png)
            $turn.Invoke($board, @(1))
            $next = $boardType.GetField('shown', $flags).GetValue($board)
            if ($next[0] -ne $flights[$layout.Flights]) { throw 'Second page skipped or repeated flights.' }
            $timer = [Diagnostics.Stopwatch]::StartNew()
            for ($i = 0; $i -lt 24; $i++) { $render.Invoke($board, $arguments) }
            Write-Output ('{0}: {1:N1} ms/frame' -f $layout.Name, ($timer.Elapsed.TotalMilliseconds / 24))
            $turn.Invoke($board, @(-1))
        } finally { $graphics.Dispose(); $image.Dispose() }
    }
    'PASS: bilingual long names, double-panel pagination and both orientations.'
} finally { $board.Dispose(); $sources.Dispose() }
