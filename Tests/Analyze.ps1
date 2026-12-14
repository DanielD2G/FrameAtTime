param(
    [Parameter(Mandatory)][string]$Csv,
    [Parameter(Mandatory)][ValidateRange(20,1000)][int]$Target,
    [double]$From=0,
    [double]$Until=[double]::PositiveInfinity
)
$ErrorActionPreference='Stop'
$data = @(Import-Csv $Csv | Where-Object {[double]$_.TimeInSeconds -ge $From -and [double]$_.TimeInSeconds -lt $Until})
if (!$data.Count) {throw 'No samples found. Check the time range and the TimeInSeconds column.'}
foreach ($stream in ($data | Group-Object ProcessID,SwapChainAddress)) {
    $rows = $stream.Group
    foreach ($metric in 'msBetweenPresents','msBetweenDisplayChange') {
        $values = @($rows | Where-Object {($metric -eq 'msBetweenPresents' -or $_.Dropped -eq '0') -and [double]$_.$metric -gt 0} |
            ForEach-Object { [double]$_.$metric })
        if (!$values.Count) {continue}
        $delta = @($values | ForEach-Object {[Math]::Abs($_ - 1000.0/$Target)} | Sort-Object)
        [pscustomobject]@{
            App=$rows[0].Application
            Stream=$stream.Name
            Metric=$metric
            Target=$Target
            Samples=$values.Count
            Drops=@($rows | Where-Object Dropped -eq '1').Count
            FPS=[Math]::Round(1000 / ($values | Measure-Object -Average).Average,4)
            ErrorP99=[Math]::Round($delta[[Math]::Ceiling(.99*$delta.Count)-1],5)
            ErrorMax=[Math]::Round($delta[-1],5)
            Over1ms=@($delta | Where-Object {$_ -gt 1}).Count
        }
    }
}
