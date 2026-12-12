param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference = 'Stop'
foreach ($case in @(
    @{Name='no-sync'; Target=60; Start=15; End=55}
    @{Name='sync'; Target=60; Start=15; End=55}
    @{Name='change'; Target=60; Start=15; End=30}
    @{Name='change'; Target=30; Start=40; End=55}
    @{Name='aligned'; Target=60; Start=15; End=30}
    @{Name='aligned'; Target=30; Start=40; End=55}
    @{Name='transition'; Target=60; Start=15; End=30}
    @{Name='transition'; Target=30; Start=40; End=55}
    @{Name='qpc'; Target=60; Start=15; End=30}
    @{Name='qpc'; Target=30; Start=40; End=55}
)) {
    $base = Join-Path $Directory $case.Name
    $t = $case.Target
    $start = $case.Start
    $end = $case.End
    $dxgi = & "$PSScriptRoot\Analyze-Output.ps1" "$base-output.csv" $t 120 ($start-10) ($end-10) 10000000
    $panel = & "$PSScriptRoot\Analyze-Panel.ps1" "$base-panel.csv" (120/$t) 120 $start $end
    $pm = @(& "$PSScriptRoot\Analyze.ps1" "$base-pm.csv" $t $start $end |
        Where-Object Metric -eq msBetweenDisplayChange)
    if ($pm.Count -ne 1) {throw "Expected one output chain for $base"}
    [pscustomobject]@{
        Run=$case.Name
        FPS=$t
        From=$start
        Until=$end
        DXGIIntervals=$dxgi.Intervals
        DXGIGaps=$dxgi.Gaps
        DXGIWrong=$dxgi.UnevenRefreshCounts
        DXGISpreadMs=$dxgi.SpreadMs
        SourceReused=$dxgi.Reused
        SourceUneven=$dxgi.UnevenSourceSteps
        PanelIntervals=$panel.Intervals
        PanelGaps=$panel.SamplingGaps
        PanelWrong=$panel.UnevenRefreshCounts
        PanelSpreadMs=$panel.SpreadMs
        PanelP99Ms=$panel.P99ErrorMs
        PMIntervals=$pm[0].Samples
        PMDrops=$pm[0].Drops
        PMP99Ms=$pm[0].ErrorP99
        PMMaxMs=$pm[0].ErrorMax
        DXGIZeroVariation=$dxgi.ZeroVariation
    }
}
