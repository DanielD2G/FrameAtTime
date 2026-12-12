param(
    [Parameter(Mandatory)][string]$Csv,
    [Parameter(Mandatory)][ValidateRange(1,4)][int]$Divisor,
    [Parameter(Mandatory)][ValidateRange(20,1000)][double]$RefreshHz,
    [double]$From = 0,
    [double]$Until = [double]::PositiveInfinity
)
$ErrorActionPreference = 'Stop'
$raw = @(Import-Csv -LiteralPath $Csv | Where-Object {
    [double]$_.time_s -ge $From -and [double]$_.time_s -lt $Until
})
$rows = @($raw | Where-Object { $_.interval_ms -and [double]$_.interval_ms -gt 0 })
if ($rows.Count -lt 2) { throw 'Not enough consecutive display flips' }
$goal = 1000.0 * $Divisor / $RefreshHz
$durations = @($rows | ForEach-Object { [double]$_.interval_ms })
$stats = $durations | Measure-Object -Average -Minimum -Maximum
$delta = @($durations | ForEach-Object { [Math]::Abs($_ - $goal) } | Sort-Object)
$incorrect = @($rows | Where-Object { [int]$_.refresh_count -ne $Divisor }).Count
[pscustomobject]@{
    Capture = Split-Path -Leaf $Csv
    FPS = [math]::Round(1000/$stats.Average,5)
    Intervals = $rows.Count
    SamplingGaps = $raw.Count - $rows.Count
    UnevenRefreshCounts = $incorrect
    MinMs = $stats.Minimum
    MaxMs = $stats.Maximum
    SpreadMs = [Math]::Round($stats.Maximum - $stats.Minimum,7)
    P99ErrorMs = [Math]::Round($delta[[Math]::Ceiling(.99*$rows.Count)-1],7)
    MaxErrorMs = [Math]::Round($delta[-1],7)
}
