param(
    [Parameter(Mandatory)][string]$Prefix,
    [ValidateRange(20,1000)][double]$Hz=120
)
# Match adjacent DXGI and NVAPI refresh timestamps for the entire trace.
# Report the last anomaly and the suffix after it, never a selected subrange.
$ErrorActionPreference='Stop'
$out=@(Import-Csv -LiteralPath "$Prefix-output.csv")
$panel=@(Import-Csv -LiteralPath "$Prefix-panel.csv")
if ($out.Count -lt 3 -or $panel.Count -lt 2 -or [long]$out[0].qpc_hz -ne 10000000L) {
    throw 'Need absolute QPC and display traces on a verified 10 MHz clock.'
}
$j=0
$lastPanel=-1
$lastBad=0
$worst=0
$failures=0
$reuses=0
$wrong=0
$source=0
$gaps=0
$distinct=@{}
for ($i=0; $i -lt $out.Count; $i++) {
    $frame=$out[$i]
    $time=[long]$frame.sync_qpc
    $valid=$time -gt 0 -and $frame.sync_refresh -eq $frame.present_refresh
    if ($valid) {
        while ($j+1 -lt $panel.Count -and
            [math]::Abs([long]$panel[$j+1].flip_timestamp-$time) -lt [math]::Abs([long]$panel[$j].flip_timestamp-$time)) { $j++ }
        $distance=[math]::Abs([long]$panel[$j].flip_timestamp-$time)
        $valid=$distance -le 2500
    }
    if ($frame.reused -eq '1') { $reuses++ }
    if ($i -gt 0) {
        $prev=$out[$i-1]
        $step=if ($i -gt 1) { [int]$out[$i-2].refreshes } else { [int]$prev.refreshes }
        if ($step -ne [int]$frame.expected_step) { throw "Inconsistent rate history at row $i" }
        $badSource=[math]::Round(([long]$frame.source_ticks-[long]$prev.source_ticks)*$Hz/1e7) -ne $step
        if ($badSource) { $source++ }
        $paired=$valid -and $lastPanel -ge 0 -and $j -eq $lastPanel+1 -and
            (([long]$panel[$j].token-[long]$panel[$lastPanel].token) -band 4294967295L) -eq 1 -and
            $panel[$j].interval_ms -and $time -gt [long]$prev.sync_qpc -and
            (([long]$frame.present_id-[long]$prev.present_id) -band 4294967295L) -eq 1
        $badCount=$paired -and ((([long]$frame.present_refresh-[long]$prev.present_refresh) -band 4294967295L) -ne $step -or
            [int]$panel[$j].refresh_count -ne $step)
        if (!$paired) { $gaps++ }
        if ($badCount) { $wrong++ }
        if (!$paired -or $badCount -or $badSource -or $frame.reused -eq '1') {
            $lastBad=$i
            $failures++
            $worst=0
            $distinct=@{}
        } else {
            $worst=[math]::Max([long]$worst,[long]$distance)
            if (!$distinct.ContainsKey($step)) { $distinct[$step]=@{} }
            $distinct[$step][($time-[long]$prev.sync_qpc)]=$true
        }
    }
    $lastPanel=if ($valid) {$j} else {-1}
}
[pscustomobject]@{
    Steps=$out.Count-1
    IncompletePairs=$gaps
    WrongRefreshCounts=$wrong
    UnevenSourceSteps=$source
    Reused=$reuses
    FailingSteps=$failures
    LastFailureSec=if ($failures) { [double]$out[$lastBad].time_s }
    ConsecutiveVerifiedSteps=$out.Count-1-$lastBad
    MaxSuffixDifferenceUs=$worst/10
    SuffixDistinctDXGIDurations=($distinct.Keys | Sort-Object | ForEach-Object { "$_ refreshes = $($distinct[$_].Count)" }) -join ', '
}
