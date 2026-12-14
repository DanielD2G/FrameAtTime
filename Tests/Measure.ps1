param([ValidateRange(5,600)][int]$Seconds = 15)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'out'
$probe = Join-Path $out 'FrameAtTime.Probe.exe'
if (!(Test-Path $probe)) { throw 'Run build.cmd first.' }

function Measure-Samples($File, $Target, $From, $Until) {
    $data = @(Import-Csv $File | Where-Object { [double]$_.time_s -ge $From -and [double]$_.time_s -lt $Until })
    if ($data.Count -lt 10) {throw "Incomplete capture $File"}
    $values = @($data | ForEach-Object { [double]$_.interval_ms })
    $delta = @($values | ForEach-Object { [Math]::Abs($_-1000.0/$Target) } | Sort-Object)
    $avg = ($values | Measure-Object -Average).Average
    [pscustomobject]@{
        File = $File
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

# Keep other probe runs from skewing the timing results.
$guard = [Threading.Mutex]::new($false,'Local\FrameAtTime.ProbeBenchmark')
$acquired = $false
try {
    try { $acquired = $guard.WaitOne(0) }
    catch [Threading.AbandonedMutexException] { $acquired = $true }
    if (!$acquired) { throw 'Another probe benchmark is running.' }
    if (Get-Process 'FrameAtTime.Probe' -ErrorAction SilentlyContinue) { throw 'Probe in use.' }
    $out = (New-Item -ItemType Directory -Path (Join-Path $out ("sessions\" + [guid]::NewGuid().ToString('N')))).FullName
    foreach ($rate in 30,60,120) {
        $file = Join-Path $out "direct-$rate.csv"
        & $probe --d3d $rate $Seconds > $file
        if ($LASTEXITCODE) { throw 'D3D11 test failed.' }
        Measure-Samples $file $rate 0 1
        Measure-Samples $file $rate 1 $Seconds
    }
} finally {
    if ($acquired) { $guard.ReleaseMutex() }
    $guard.Dispose()
}
