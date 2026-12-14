param(
    [Parameter(Mandatory)][string]$Prefix,
    [switch]$Relative
)
$ErrorActionPreference='Stop'
$pm=@(Import-Csv -LiteralPath "$Prefix-pm.csv")
$out=@(Import-Csv -LiteralPath "$Prefix-output.csv")
$panel=@(Import-Csv -LiteralPath "$Prefix-panel.csv")
if ($pm.Count -lt 2 -or $out.Count -lt 2 -or $panel.Count -lt 2) { throw 'Incomplete traces' }
if (@($pm | Group-Object ProcessID,SwapChainAddress).Count -ne 1) { throw 'Multiple processes or swap chains in the event trace' }
$qpc=if ($out[0].qpc_hz) { [long]$out[0].qpc_hz } else { 10000000L }
if ($qpc -ne 10000000L) { throw 'Verify the units of NVAPI timestamps on this system before comparing.' }
if ($Relative) {
    # Only use for the older traces where the two streams start on the same Present.
    $offset = [double]$pm[0].TimeInSeconds - [double]$out[0].time_s
    $calls=@($out | ForEach-Object { [long]([double]$_.time_s*$qpc) })
    $events=@($pm | ForEach-Object { [long](([double]$_.TimeInSeconds-$offset)*$qpc) })
} else {
    if (!$out[0].present_qpc -or !$pm[0].QPCTime) { throw 'Expected present_qpc in the output and QPCTime in the event trace' }
    $calls=@($out | ForEach-Object { [long]$_.present_qpc })
    $events=@($pm | ForEach-Object { [long]$_.QPCTime })
}
$sync=@($panel | ForEach-Object { [long]$_.flip_timestamp })
$seen=@{}
for ($i=0; $i -lt $out.Count; $i++) {
    $row=$out[$i]
    if ($row.present_id -and [long]$row.sync_qpc -gt 0 -and $row.present_refresh -eq $row.sync_refresh) {
        $seen[$row.present_id]=$i
    }
}
# One-to-one alignment of the actual calls. Fail closed on mismatched clocks.
$last=-1
$pos=0
$peak=0
$missing=0
$records=@(for ($i=0; $i -lt $pm.Count; $i++) {
    $t=$events[$i]
    while ($pos+1 -lt $calls.Count -and [math]::Abs($calls[$pos+1]-$t) -lt [math]::Abs($calls[$pos]-$t)) { $pos++ }
    $delta=[math]::Abs($t-$calls[$pos])
    $peak=[math]::Max([long]$peak,[long]$delta)
    if ($delta -gt $qpc/4000 -or $pos -le $last -or $pm[$i].SyncInterval -ne $out[$pos].refreshes) {
        throw "Ambiguous alignment at presentation event $i (offset $delta ticks)."
    }
    if ($last -ge 0 -and $pos -gt $last+1) {
        $count=$pos-$last
        $missing+=$count-1
        $pairs=0
        $wrong=0
        $reused=0
        $maxDistance=0
        $prior=-1
        $priorPanel=-1
        $maxInterval=0.0
        $maxFlip=0.0
        for ($j=$last; $j -le $pos; $j++) {
            $row=$out[$j]
            if ($row.reused -eq '1') { $reused++ }
            if ($row.submit_id) {
                if (!$seen.ContainsKey($row.submit_id)) { $prior=-1; continue }
                $index=$seen[$row.submit_id]
            } else { $index=$j }
            $frame=$out[$index]
            $q=[long]$frame.sync_qpc
            if ($q -le 0 -or $frame.sync_refresh -ne $frame.present_refresh) { $prior=-1; continue }
            # Find the physically nearest NVAPI timestamp. Do not fill in any
            # missing samples or replace a raw duration with the target period.
            $lo=0; $hi=$sync.Count-1
            while ($lo -lt $hi) {
                $m=($lo+$hi) -shr 1
                if ($sync[$m] -lt $q) { $lo=$m+1 } else { $hi=$m }
            }
            if ($lo -gt 0 -and [math]::Abs($q-$sync[$lo-1]) -lt [math]::Abs($q-$sync[$lo])) { $lo-- }
            $distance=[math]::Abs($q-$sync[$lo])
            $maxDistance=[math]::Max([long]$maxDistance,[long]$distance)
            if ($distance -gt $qpc/4000) { $prior=-1; continue }
            if ($prior -ge 0) {
                $before=$out[$prior]
                $actual=([long]$frame.present_refresh-[long]$before.present_refresh) -band 4294967295L
                if ($lo -eq $priorPanel+1 -and $panel[$lo].interval_ms -and
                    (([long]$panel[$lo].token-[long]$panel[$priorPanel].token) -band 4294967295L) -eq 1 -and
                    (([long]$frame.present_id-[long]$before.present_id) -band 4294967295L) -eq 1) {
                    $pairs++
                    $step=if ($frame.expected_step) { [int]$frame.expected_step } else { [int]$frame.refreshes }
                    if ($actual -ne $step -or $actual -ne [int]$panel[$lo].refresh_count) { $wrong++ }
                    $maxInterval=[math]::Max($maxInterval,($q-[long]$before.sync_qpc)*1000.0/$qpc)
                    $maxFlip=[math]::Max($maxFlip,[double]$panel[$lo].interval_ms)
                }
            }
            $prior=$index
            $priorPanel=$lo
        }
        [pscustomobject]@{
            EndSeconds=[math]::Round([double]$out[$pos].time_s,7)
            Target=$out[$pos].fps
            EventDisplayMs=[double]$pm[$i].msBetweenDisplayChange
            AbsentRows=$count-1
            Intervals=$count
            ConfirmedPairs=$pairs
            UnevenRefreshes=$wrong
            Reused=$reused
            WorstDXGIMs=$maxInterval
            WorstNVAPIMs=$maxFlip
            MaxClockDifferenceUs=$maxDistance*1e6/$qpc
        }
    }
    $last=$pos
})
if ($last -ne $out.Count-1 -or $pm.Count+$missing -ne $out.Count) { throw 'Partial coverage of output trace' }
Write-Verbose ("Matched {0} calls, {1} absent from the event trace, largest matching error {2:N1} us" -f $pm.Count,$missing,($peak*1e6/$qpc))
$records
