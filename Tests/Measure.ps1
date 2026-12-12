param([ValidateRange(5,600)][int]$Seconds = 15, [switch]$Driver)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'out'
$probe = Join-Path $out 'FrameAtTime.Probe.exe'
$test = Join-Path $out 'tests\Tests.exe'
if (!(Test-Path $probe) -or !(Test-Path $test)) { throw 'Run build.cmd first.' }

function Set-ProbeProfile([int]$Fps) {
    & $test $Fps | Out-Host
    if ($LASTEXITCODE) { throw 'Could not change the isolated test profile.' }
}

function Measure-Samples($File, $Target, $From, $Until) {
    $data = @(Import-Csv $File | Where-Object { [double]$_.time_s -ge $From -and [double]$_.time_s -lt $Until })
    if ($data.Count -lt 10) {throw "Incomplete capture $File"}
    $values = @($data | ForEach-Object { [double]$_.interval_ms })
    $delta = @($values | ForEach-Object { [Math]::Abs($_-1000.0/$Target) } | Sort-Object)
    $avg = ($values | Measure-Object -Average).Average
    [pscustomobject]@{
        File = Split-Path $File -Leaf
        Start = $From
        End = $Until
        Target = $Target
        Frames = $data.Count
        FPS = [Math]::Round(1000.0/$avg,4)
        P99ErrorMs = [Math]::Round($delta[[Math]::Ceiling(.99*$delta.Count)-1],5)
        MaxErrorMs = [Math]::Round($delta[-1],5)
        Over0_1ms = @($delta | Where-Object {$_ -gt .1}).Count
    }
}

foreach ($rate in 30,60,120) {
    $file = Join-Path $out "direct-$rate.csv"
    & $probe --d3d $rate $Seconds > $file
    if ($LASTEXITCODE) { throw 'D3D11 test failed.' }
    Measure-Samples $file $rate 0 1
    Measure-Samples $file $rate 1 $Seconds
}
if ($Driver) {
    $file = Join-Path $out 'driver-live.csv'
    try {
        Set-ProbeProfile 120
        $proc = Start-Process $probe -ArgumentList '--d3d', '0', ($Seconds*2) -RedirectStandardOutput $file -WindowStyle Hidden -PassThru
        Start-Sleep -Seconds $Seconds
        Set-ProbeProfile 60
        $proc.WaitForExit()
        if ($proc.ExitCode) {throw 'Live driver test failed.'}
        Measure-Samples $file 120 1 ($Seconds-1)
        Measure-Samples $file 60 ($Seconds+1) ($Seconds*2)
        $file = Join-Path $out 'driver-restart.csv'
        & $probe --d3d 0 $Seconds > $file
        if ($LASTEXITCODE) {throw 'Driver test failed.'}
        Measure-Samples $file 60 1 $Seconds
    } finally {
        Set-ProbeProfile 0
    }
}
