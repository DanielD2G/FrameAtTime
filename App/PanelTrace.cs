using Microsoft.Win32.SafeHandles;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace FrameAtTime;

internal readonly record struct PanelFlip(uint Token, ulong Timestamp, uint RefreshCount)
{
    // Reject gaps instead of inventing evenly spaced samples across missed flips.
    internal double? Since(PanelFlip previous) =>
        previous.Timestamp != 0 && Timestamp > previous.Timestamp && unchecked(Token - previous.Token) == 1
        ? (Timestamp - previous.Timestamp) * 1000.0 / Stopwatch.Frequency : null;
}

internal sealed class PanelTrace : IDisposable
{
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern SafeWaitHandle CreateWaitableTimerExW(nint attrs,nint name,uint flags,uint access);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool SetWaitableTimer(SafeWaitHandle handle,ref long due,int period,nint callback,nint arg,bool resume);

    readonly ConcurrentQueue<Sample> intervals = new();
    readonly Task worker;
    volatile bool stopped;
    int gaps, offCadence;
    int expected;
    internal int ExpectedRefreshes => Volatile.Read(ref expected);
    internal void ChangeDivisor(int divisor)
    {
        Volatile.Write(ref expected,divisor);
        Interlocked.Exchange(ref offCadence,0);
    }
    internal int OffCadence => Volatile.Read(ref offCadence);
    internal int Gaps => Volatile.Read(ref gaps);
    internal string FileName { get; }
    internal string? Error => worker.Exception?.GetBaseException().Message;
    internal bool TryRead(out Sample sample) => intervals.TryDequeue(out sample);

    public PanelTrace(Display display,int expectedRefreshes = 0,bool save=true)
    {
        expected = expectedRefreshes;
        var read = Nvidia.FlipReader(display.Device);
        _ = read();
        string dir = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),"FrameAtTime","Captures")).FullName;
        FileName = Path.Combine(dir,$"panel-{Guid.NewGuid():N}.csv");
        worker = Task.Factory.StartNew(() => Track(read,save), TaskCreationOptions.LongRunning);
    }

    void Track(Func<PanelFlip> read,bool save)
    {
        using var timer = new AutoResetEvent(false);
        using var handle = CreateWaitableTimerExW(0,0,2,0x100002);
        long due = -10000;
        if (handle.IsInvalid || !SetWaitableTimer(handle,ref due,2,0,0,false))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        timer.SafeWaitHandle = handle;
        using var csv = save?new StreamWriter(new FileStream(FileName,FileMode.CreateNew,FileAccess.Write,FileShare.Read)):null;
        csv?.WriteLine("time_s,token,flip_timestamp,refresh_count,interval_ms,expected_refreshes");
        var clock = Stopwatch.StartNew();
        var previous = read();
        bool first = true;
        bool gap = false;
        while (!stopped)
        {
            if (!timer.WaitOne(100)) throw new TimeoutException("Panel sampling timer stopped.");
            var current = read();
            if (current.Timestamp == 0 || current == previous) continue;
            if (current.Token == previous.Token && current.Timestamp == previous.Timestamp) continue;
            double? interval = first ? null : current.Since(previous);
            int divisor = ExpectedRefreshes;
            if (!first && !interval.HasValue)
            {
                gap = true;
                Interlocked.Increment(ref gaps);
            }
            if (interval.HasValue)
            {
                bool off = divisor > 0 && current.RefreshCount != divisor;
                if (off) Interlocked.Increment(ref offCadence);
                intervals.Enqueue(new Sample(0,interval.Value,Fault:off || gap));
                gap = false;
            }
            csv?.WriteLine(FormattableString.Invariant($"{clock.Elapsed.TotalSeconds:F7},{current.Token},{current.Timestamp},{current.RefreshCount},{interval:F7},{divisor}"));
            first = false;
            previous = current;
        }
    }
    public void Dispose()
    {
        stopped = true;
        try { worker.Wait(1000); } catch (AggregateException) { _ = worker.Exception; }
    }
}
