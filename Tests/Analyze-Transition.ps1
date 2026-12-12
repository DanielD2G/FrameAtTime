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
    $source=([long]$b.source_ticks-[long]$a.source_ticks)*$Hz/1e7
    $actual=([long]$b.present_refresh-[long]$a.present_refresh) -band 4294967295L
    $gap=(([long]$b.present_id-[long]$a.present_id) -band 4294967295L) -ne 1 -or
        [long]$a.sync_qpc -le 0 -or [long]$b.sync_qpc -le [long]$a.sync_qpc -or
        $a.present_refresh -ne $a.sync_refresh -or $b.present_refresh -ne $b.sync_refresh
    [pscustomobject]@{
        Target=$b.fps
        Transition=($expected -ne [int]$b.refreshes)
        Gap=$gap
        Reused=([int]$b.reused -eq 1)
        Wrong=(!$gap -and $actual -ne $expected)
        Uneven=([math]::Round($source) -ne $expected)
    }
})
foreach ($group in ($steps | Group-Object Target,Transition)) {
    [pscustomobject]@{
        Target=$group.Group[0].Target
        Transition=$group.Group[0].Transition
        Steps=$group.Count
        Gaps=@($group.Group | Where-Object Gap).Count
        Wrong=@($group.Group | Where-Object Wrong).Count
        Reused=@($group.Group | Where-Object Reused).Count
        UnevenSource=@($group.Group | Where-Object Uneven).Count
    }
}
