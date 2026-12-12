param(
    [Parameter(Mandatory)][string]$Csv,
    [Parameter(Mandatory)][ValidateRange(20,1000)][int]$Fps,
    [Parameter(Mandatory)][ValidateRange(20,1000)][double]$Hz,
    [double]$From = 0,
    [double]$Until = [double]::PositiveInfinity,
    [long]$QpcHz = [Diagnostics.Stopwatch]::Frequency
)
$ErrorActionPreference='Stop'
$rows=@(Import-Csv -LiteralPath $Csv | Where-Object {
    [double]$_.time_s -ge $From -and [double]$_.time_s -lt $Until
})
if ($rows.Count -lt 2 -or $QpcHz -le 0) {throw 'Expected two or more samples and a valid QPC frequency'}
$divisor=[int]$rows[0].refreshes
if ($divisor -lt 1 -or $divisor -gt 4 -or [math]::Round($Hz/$divisor,[MidpointRounding]::AwayFromZero) -ne $Fps) {
    throw 'Unexpected target or display frequency'
}
$gaps=0
$wrong=0
$reused=0
$irregular=0
$last=$null
$intervals=@(foreach ($row in $rows) {
    if ([int]$row.fps -ne $Fps -or [int]$row.refreshes -ne $divisor) { throw 'Select a single frame rate per interval' }
    if ($row.reused -eq '1') { $reused++ }
    if ($last) {
        # SystemRelativeTime is in 100 ns units. A unique capture timestamp
        # does not by itself guarantee different pixels in the two images.
        $source=[long]$row.source_ticks-[long]$last.source_ticks
        if ([math]::Round($source*$Hz/1e7) -ne $divisor) { $irregular++ }
        $ticks=[long]$row.sync_qpc-[long]$last.sync_qpc
        $ids=([long]$row.present_id-[long]$last.present_id) -band 4294967295L
        if ($ids -ne 1 -or $ticks -le 0 -or [long]$last.sync_qpc -le 0 -or
            $row.present_refresh -ne $row.sync_refresh -or $last.present_refresh -ne $last.sync_refresh) {
            $gaps++
        } else {
            if ((([long]$row.present_refresh-[long]$last.present_refresh) -band 4294967295L) -ne $divisor) { $wrong++ }
            $ticks*1000.0/$QpcHz
        }
    }
    $last=$row
})
$stats=$intervals | Measure-Object -Minimum -Maximum
[pscustomobject]@{
    Target=$Fps
    Samples=$rows.Count
    Intervals=$intervals.Count
    Gaps=$gaps
    UnevenRefreshCounts=$wrong
    Reused=$reused
    UnevenSourceSteps=$irregular
    MinMs=$stats.Minimum
    MaxMs=$stats.Maximum
    SpreadMs=if ($intervals.Count) {[math]::Round($stats.Maximum-$stats.Minimum,7)}
    ZeroVariation=($intervals.Count -ge 2 -and !$gaps -and !$wrong -and !$reused -and !$irregular -and $stats.Minimum -eq $stats.Maximum)
}
