param([int[]]$ProcessIds, [int]$Samples=7)
$ErrorActionPreference='Stop'
if (!('MemoryCounters' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
[StructLayout(LayoutKind.Sequential)]
public struct MemoryCounters {
    public uint Size, Faults;
    public ulong PeakWorkingSet, WorkingSet, PeakPagedPool, PagedPool, PeakNonpagedPool,
        NonpagedPool, PageFile, PeakPageFile, Commit, PrivateWorkingSet, SharedCommit;
    [DllImport("psapi.dll",SetLastError=true)]
    static extern bool GetProcessMemoryInfo(IntPtr process, ref MemoryCounters counters, uint size);
    public static MemoryCounters Read(IntPtr process) {
        var counters = new MemoryCounters();
        counters.Size = (uint)Marshal.SizeOf(counters);
        if (!GetProcessMemoryInfo(process, ref counters, counters.Size) || counters.PrivateWorkingSet==0)
            throw new InvalidOperationException("PROCESS_MEMORY_COUNTERS_EX2 unavailable. Use recent Windows 11 x64.");
        return counters;
    }
}
'@
}
if(!$ProcessIds) { $ProcessIds = @(Get-Process -Name 'FrameAtTime*','PresentMon-2.3.0-x64' -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id) }
if(!$ProcessIds) {throw 'No running processes selected.'}
$rows=for($i=0;$i -lt $Samples;$i++) {
    $privateTotal=$wsTotal=$committed=0
    foreach ($id in $ProcessIds) {
        $p=Get-Process -Id $id
        $m=[MemoryCounters]::Read($p.Handle)
        $privateTotal+=$m.PrivateWorkingSet
        $wsTotal+=$m.WorkingSet
        $committed+=$m.Commit
        [pscustomobject]@{Process="$($p.ProcessName) ($id)";Private=$m.PrivateWorkingSet;WS=$m.WorkingSet;Commit=$m.Commit}
        $p.Dispose()
    }
    [pscustomobject]@{Process='Total';Private=$privateTotal;WS=$wsTotal;Commit=$committed}
    Start-Sleep -Milliseconds 250
}
foreach($g in $rows | Group-Object Process) {
    $privateStats = $g.Group.Private | Measure-Object -Average -Maximum
    [pscustomobject]@{
        Process=$g.Name
        PrivateMB=[math]::Round($privateStats.Average/1e6,2)
        MaxPrivateMB=[math]::Round($privateStats.Maximum/1e6,2)
        WorkingSetMB=[math]::Round(($g.Group.WS | Measure-Object -Average).Average/1e6,2)
        CommitMB=[math]::Round(($g.Group.Commit | Measure-Object -Average).Average/1e6,2)
    }
}
