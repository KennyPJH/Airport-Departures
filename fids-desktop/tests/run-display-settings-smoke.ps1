param([switch]$ScreenSaver)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $root $(if ($ScreenSaver) {'bin\FIDS.scr'} else {'bin\FIDS-Desktop.exe'})))
$instance = [Reflection.BindingFlags]'Instance, Public, NonPublic'
$static = [Reflection.BindingFlags]'Static, Public, NonPublic'
$hidden = [Reflection.BindingFlags]::NonPublic
$type = $assembly.GetType('PkxDepartures.DepartureWindow', $true)
$settingsType = $assembly.GetType('PkxDepartures.DisplaySettings', $true)
$sourceType = $assembly.GetType('PkxDepartures.ItamiSources', $true)
$styleType = $assembly.GetType('PkxDepartures.DisplayStyle', $true)
$layoutType = $assembly.GetType('PkxDepartures.DisplayLayout', $true)
$styles = @('Xiamen', 'Guangzhou', 'Frankfurt', 'Itami')
$boards = @('xmn', 'board', 'fra', 'itami')
$native = @{Xiamen='XMN'; Guangzhou='CAN'; Frankfurt='FRA T1'; Itami='ITM'}
$sources = [Activator]::CreateInstance($sourceType, $true)
$find = $sourceType.GetMethod('Find', $instance)

function Wait-UiTask($task) {
    $timeout = [Diagnostics.Stopwatch]::StartNew()
    while (!$task.IsCompleted) {
        if ($timeout.Elapsed.TotalSeconds -gt 8) { throw 'Timed out waiting for display settings.' }
        [Windows.Forms.Application]::DoEvents()
        [Threading.Thread]::Sleep(10)
    }
    $null = $task.GetAwaiter().GetResult()
}

function Check-Layout($window, $style, $layout, $isVisible) {
    $index = [Array]::IndexOf($styles, $style)
    $board = $type.GetField($boards[$index], $instance).GetValue($window)
    if ($isVisible -and !$board.Visible) { throw "The $style display is hidden." }
    $boardType = $board.GetType()
    switch ($style) {
        'Xiamen' {
            if ($boardType.GetField('layout',$instance).GetValue($board).ToString() -ne $layout) {throw 'Xiamen layout'}
            $result = $boardType.GetField('snapshot',$instance).GetValue($board)
            if (!$result -or $result.Flights.Count -lt 1) { throw 'No cross-source Xiamen rows.' }
        }
        'Guangzhou' {
            if ($boardType.GetProperty('Stacked',$instance).GetValue($board) -ne ($layout -eq 'Stacked')) {throw 'Guangzhou layout'}
            $rows = $type.GetField('departures',$instance).GetValue($window)
            if ($rows.Count -lt 1) { throw 'No cross-source Guangzhou rows.' }
        }
        'Frankfurt' {
            if ($boardType.GetField('stacked',$instance).GetValue($board) -ne ($layout -eq 'Stacked')) {throw 'Frankfurt layout'}
            if ($boardType.GetField('flights',$instance).GetValue($board).Count -lt 1) { throw 'No cross-source Frankfurt rows.' }
        }
        'Itami' {
            $expected = if($layout -eq 'Stacked'){'Stacked'}else{'SideBySide'}
            if ($boardType.GetProperty('LayoutMode',$instance).GetValue($board).ToString() -ne $expected) {throw 'Itami layout'}
            if ($boardType.GetField('flights',$instance).GetValue($board).Count -lt 1) { throw 'No Itami rows.' }
        }
    }
    $size = [Drawing.Size]::new(900,750)
    $board.Size = $size
    $bitmap = [Drawing.Bitmap]::new($size.Width,$size.Height)
    try { $board.DrawToBitmap($bitmap,[Drawing.Rectangle]::new([Drawing.Point]::Empty,$size)) }
    finally { $bitmap.Dispose() }
}
try {
    $ids = @($sourceType.GetProperty('Options',$instance).GetValue($sources) | ForEach-Object {$_.GetType().GetField('Id',$instance).GetValue($_)})
    if (($ids | Select-Object -Unique).Count -ne $ids.Count -or @('HND-domestic','HND-international','HND-all','FRA T1','FRA' | Where-Object {$_ -notin $ids}).Count -ne 0) {
        throw 'Source choices require unique stable IDs.'
    }
    if (!$ScreenSaver) {
        $ctor = $type.GetConstructor([type[]]@([bool],[bool],[bool],[bool],[bool],[bool]))
        $window = $ctor.Invoke([object[]]@($false,$true,$false,$false,$true,$false))
        try {
            $settings = $type.GetField('settings',$instance).GetValue($window)
            $menu = $type.GetField('menu',$instance).GetValue($window)
            $menuLabels = @($menu.Items | Select-Object -First 4 | ForEach-Object Text)
            if (($menuLabels -join '|') -ne 'UI 版式|数据源|时间窗|屏幕布局') { throw 'Missing independent menus.' }
            $sample = $settingsType.GetField('Source',$instance).GetValue($settings)
            $changeStyle = $type.GetMethod('ChangeStyle',$instance)
            $selectSource = $type.GetMethod('SelectSourceAsync',$instance)
            $selectHours = $type.GetMethod('SelectWindowAsync',$instance)
            $selectLayout = $type.GetMethod('SelectLayout',$instance)
            Wait-UiTask ($selectHours.Invoke($window,@(1)))
            $selectLayout.Invoke($window,@([Enum]::Parse($layoutType,'Stacked')))
            foreach ($style in $styles) {
                if (!$changeStyle.Invoke($window,@([Enum]::Parse($styleType,$style)))) { throw 'Style did not change.' }
                $selected = $settingsType.GetField('Source',$instance).GetValue($settings)
                if ($selected.GetType().GetField('Id',$instance).GetValue($selected) -ne $native[$style] -or
                    $settingsType.GetField('Hours',$instance).GetValue($settings) -ne 1 -or
                    $settingsType.GetField('Layout',$instance).GetValue($settings).ToString() -ne 'Stacked') {
                    throw "Unexpected default source, window or layout for $style."
                }
                Wait-UiTask ($selectSource.Invoke($window,@($sample)))
                Check-Layout $window $style 'Stacked' $false
            }
            Wait-UiTask ($selectSource.Invoke($window,@($find.Invoke($sources,@('FRA-demo')))))
            if ($settingsType.GetField('Style',$instance).GetValue($settings).ToString() -ne 'Itami' -or
                $settingsType.GetField('Layout',$instance).GetValue($settings).ToString() -ne 'Stacked' -or
                $settingsType.GetField('Hours',$instance).GetValue($settings) -ne 1) { throw 'Source changed other settings.' }
            Check-Layout $window 'Itami' 'Stacked' $false
        } finally { $window.Dispose() }
        'PASS: desktop style switching selects the native source; window and layout are retained; source override works.'
    } else {
        $saver = $assembly.GetType('PkxDepartures.FraScreenSaver',$true)
        $windowType = $saver.GetNestedType('SaverWindow',$hidden)
        $ctor = $windowType.GetConstructors($instance)[0]
        $serialize = $saver.GetMethod('StoreDisplaySettings',$static)
        $createTab = $saver.GetMethod('CreateDisplayTab',$static)
        $profileConstructor = $settingsType.GetConstructors($instance)[0]
        foreach ($style in $styles) {
            $profile = $profileConstructor.Invoke([object[]]@([Enum]::Parse($styleType,$style),
                $find.Invoke($sources,@('HND-international')), 3, [Enum]::Parse($layoutType,'Across')))
            if ($serialize.Invoke($null,@($profile)) -ne "$style|HND-international|3|Across") {throw 'Incorrect serialized settings.'}
            $choices = $sourceType.GetProperty('Options',$instance).GetValue($sources)
            $tab = $createTab.Invoke($null,@('Display test',$profile,$choices))
            try {
                $labels = @($tab.Controls[0].Controls | Where-Object {$_ -is [Windows.Forms.ComboBox]} | ForEach-Object AccessibleName)
                if (($labels -join '|') -ne 'UI 版式|数据源|时间窗|屏幕布局') {throw 'Missing screen saver fields.'}
                $combos = @($tab.Controls[0].Controls | Where-Object {$_ -is [Windows.Forms.ComboBox]})
                if ($serialize.Invoke($null,@($profile)) -ne "$style|HND-international|3|Across") {throw 'Opening settings reset a saved source.'}
                $combos[0].SelectedIndex = ([Array]::IndexOf($styles,$style) + 1) % $styles.Count
                $otherStyle = $styles[$combos[0].SelectedIndex]
                $expectedSource = $native[$otherStyle]
                if ($serialize.Invoke($null,@($profile)) -ne "$otherStyle|$expectedSource|3|Across") {throw 'Screen saver style did not select its native source.'}
                $combos[0].SelectedIndex = [Array]::IndexOf($styles,$style)
                $combos[1].SelectedIndex = [Array]::IndexOf($ids,'HND-international')
                if ($serialize.Invoke($null,@($profile)) -ne "$style|HND-international|3|Across") {throw 'Screen saver source override failed.'}
            } finally {$tab.Dispose()}
            $form = $ctor.Invoke([object[]]@([IntPtr]::Zero, $true, $profile, $sources))
            try {
                $form.Location = [Drawing.Point]::new(-18000,-18000)
                $form.ClientSize = [Drawing.Size]::new(1000,650)
                $form.Show()
                [Windows.Forms.Application]::DoEvents()
                $window = $form.Controls[0]
                Wait-UiTask ($type.GetMethod('RefreshVisibleAsync',$instance).Invoke($window,@($true)))
                Check-Layout $window $style 'Across' $true
            } finally {$form.Dispose()}
        }
        'PASS: saver settings offer all four choices and the saver opens all four renderers in the selected layout.'
    }
} finally { $sources.Dispose() }
