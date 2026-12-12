param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference = 'Stop'
$cases = @(
    @{ File='repeat-60'; Target=60 }
    @{ File='sync2'; Target=60 }
    @{ File='sync1game'; Target=120; Panel='sync1-panel-verified' }
    @{ File='sync2game'; Target=60; Panel='sync2-panel-verified' }
    @{ File='sync4game'; Target=30; Panel='sync4-panel-verified' }
    @{ File='sync4retry'; Target=30; Panel='sync4-retry-panel' }
    @{ File='sync4queue'; Target=30; Panel='sync4queue-panel'; EarlyStart=$true }
)
foreach ($case in $cases) {
    $path = Join-Path $Directory ($case.File + '.csv')
    $rows = @(Import-Csv -LiteralPath $path | Where-Object {
        [double]$_.TimeInSeconds -ge 15 -and [double]$_.TimeInSeconds -lt 70
    })
    if (($rows | Group-Object ProcessID,SwapChainAddress | Measure-Object).Count -ne 1) {
        throw "Expected one stream in $path"
    }
    $shown = @($rows | Where-Object { $_.Dropped -eq '0' -and [double]$_.msBetweenDisplayChange -gt 0 })
    $times = @($shown | ForEach-Object { [double]$_.msBetweenDisplayChange })
    $wait = @($shown | ForEach-Object { [double]$_.msUntilDisplayed } | Sort-Object)
    $errorMs = @($times | ForEach-Object { [Math]::Abs($_ - 1000.0/$case.Target) } | Sort-Object)
    $stats = $times | Measure-Object -Average -Minimum -Maximum
    $panel = $null
    if ($case.Panel) {
        $from = if ($case.EarlyStart) {15} else {5}
        $panel = & "$PSScriptRoot\Analyze-Panel.ps1" (Join-Path $Directory ($case.Panel + '.csv')) (120/$case.Target) 120 $from ($from+55)
    }
    [pscustomobject]@{
        File=$case.File
        Target=$case.Target
        DisplayedFPS=[Math]::Round(1000.0/$stats.Average,5)
        Intervals=$times.Count
        Drops=@($rows | Where-Object Dropped -eq '1').Count
        Over1ms=@($errorMs | Where-Object { $_ -gt 1 }).Count
        ErrorP99ms=[Math]::Round($errorMs[[Math]::Ceiling(.99*$times.Count)-1],6)
        ErrorMaxMs=[Math]::Round($errorMs[-1],6)
        SpreadMs=[Math]::Round($stats.Maximum-$stats.Minimum,7)
        PresentToDisplayMedianMs=($wait[[int][Math]::Floor(($wait.Count-1)/2)]+$wait[[int][Math]::Floor($wait.Count/2)])/2
        Panel=$panel.Capture
        PanelIntervals=$panel.Intervals
        UnevenRefreshCounts=$panel.UnevenRefreshCounts
        SamplingGaps=$panel.SamplingGaps
        PanelMinMs=$panel.MinMs
        PanelMaxMs=$panel.MaxMs
        PanelP99ErrorMs=$panel.P99ErrorMs
        PanelMaxErrorMs=$panel.MaxErrorMs
        PanelSpreadMs=$panel.SpreadMs
    }
}
