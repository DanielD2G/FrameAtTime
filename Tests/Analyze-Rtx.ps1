param([Parameter(Mandatory)][string]$Path)
$ErrorActionPreference='Stop'
$rows=@(Import-Csv -LiteralPath $Path)
if ($rows.Count -lt 2) { throw 'Not enough frames' }
foreach($row in $rows) {
    if ([int]$row.fps -lt 20 -or [int]$row.fps -gt 1000 -or
        !([double]$row.interval_ms -gt 0) -or !$row.sl_presented -or [int]$row.sl_presented -lt 0) {
        throw 'Invalid data or failed RTX session'
    }
}
foreach($rate in ($rows | Group-Object fps)) {
    $data=$rate.Group
    $dt=@($data | ForEach-Object { [double]$_.interval_ms })
    $target=[int]$rate.Name
    $sum=($dt | Measure-Object -Sum).Sum
    $reported=($data | Measure-Object sl_presented -Sum).Sum
    $errors=@($dt | ForEach-Object { [math]::Abs($_-1000.0/$target) } | Sort-Object)
    [pscustomobject]@{
        Run=[IO.Path]::GetFileNameWithoutExtension($Path)
        Target=$target
        RenderIntervals=$data.Count
        AverageFPS=[math]::Round(1000*$dt.Count/$sum,3)
        Reported=$reported
        Ratio=[math]::Round($reported/$dt.Count,4)
        Single=@($data | Where-Object sl_presented -eq '1').Count
        P99ErrorMs=[math]::Round($errors[[int][math]::Ceiling(.99*$dt.Count)-1],5)
        WorstMs=[math]::Round($errors[-1],5)
    }
}
