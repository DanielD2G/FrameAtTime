param([Parameter(Mandatory)][string]$Csv,[double]$Hz=120)
$ErrorActionPreference = 'Stop'
$rows=@(Import-Csv -LiteralPath $Csv)
if ($rows.Count -lt 3 -or !$rows[0].expected_step) { throw 'Need output with transition data' }
if ($rows[0].reused -eq '1') { Write-Warning 'The first logged image was reused before the first pair of timestamps.' }
$steps = @(for ($i=1; $i -lt $rows.Count; $i++) {
    $a=$rows[$i-1]
    $b=$rows[$i]
    $expected=if ($i -ge 2) { [int]$rows[$i-2].refreshes } else { [int]$a.refreshes }
    if ([int]$b.expected_step -ne $expected) { throw "Incorrect expected interval at $i" }
    if ($b.qpc_hz -and ($a.qpc_hz -ne $b.qpc_hz -or [long]$b.qpc_hz -le 0)) { throw "Clock mismatch at $i" }
    $source=([long]$b.source_ticks-[long]$a.source_ticks)*$Hz/1e7
    $actual=([long]$b.present_refresh-[long]$a.present_refresh) -band 4294967295L
    $gap=(([long]$b.present_id-[long]$a.present_id) -band 4294967295L) -ne 1 -or
        [long]$a.sync_qpc -le 0 -or [long]$b.sync_qpc -le [long]$a.sync_qpc -or
        $a.present_refresh -ne $a.sync_refresh -or $b.present_refresh -ne $b.sync_refresh
    [pscustomobject]@{
        Target=$b.fps
        Step=$expected
        Ticks=if (!$gap) { [long]$b.sync_qpc-[long]$a.sync_qpc }
        Transition=($expected -ne [int]$b.refreshes)
        Gap=$gap
        Reused=([int]$b.reused -eq 1)
        Wrong=(!$gap -and $actual -ne $expected)
        Uneven=([math]::Round($source) -ne $expected)
    }
})
foreach ($group in ($steps | Group-Object Target,Transition,Step)) {
    $ticks=@($group.Group | Where-Object { !$_.Gap } | ForEach-Object { $_.Ticks })
    $range=$ticks | Measure-Object -Minimum -Maximum
    [pscustomobject]@{
        Target=$group.Group[0].Target
        Transition=$group.Group[0].Transition
        ExpectedRefreshes=$group.Group[0].Step
        Steps=$group.Count
        Gaps=@($group.Group | Where-Object Gap).Count
        Wrong=@($group.Group | Where-Object Wrong).Count
        Reused=@($group.Group | Where-Object Reused).Count
        UnevenSource=@($group.Group | Where-Object Uneven).Count
        DistinctDurations=($ticks | Sort-Object -Unique | Measure-Object).Count
        SpreadUs=if ($ticks.Count -ge 2 -and $rows[0].qpc_hz) {
            ($range.Maximum-$range.Minimum)*1e6/[long]$rows[0].qpc_hz
        }
    }
}
