using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;

namespace FrameAtTime;

// A per-window stream published by the opt-in game plugin. No capture or replacement window.
internal sealed class PresentStream : IDisposable
{
    const int Slots=512, Header=16, Stride=24;
    readonly MemoryMappedViewAccessor view;
    // Append-only extension to the original layout in Native/PresentLimiter.hpp.
    const int Extra=Header+Slots*Stride, TimingHeader=Extra+16, PostWait=TimingHeader+Slots*16;
    int cursor, completion;
    bool control;
    internal bool Connected => view.ReadInt32(0)==1;
    internal bool SupportsTiming { get; }
    internal bool SupportsLowLatency { get; }

    internal PresentStream(int pid,nint window)
    {
        using var map=MemoryMappedFile.OpenExisting($@"Local\FrameAtTime_Present1_{pid}_{window}");
        view=map.CreateViewAccessor(0,0);
        if(view.Capacity<Extra) { view.Dispose(); throw new IOException("Sesión incompatible."); }
        if(!Connected) {view.Dispose();throw new IOException("El juego se desconectó.");}
        SupportsTiming=view.Capacity>=PostWait && view.ReadInt32(Extra)==1;
        SupportsLowLatency=SupportsTiming && view.Capacity>=PostWait+Slots*4 && view.ReadInt32(Extra+12)==1;
        cursor=view.ReadInt32(12);
        if(SupportsTiming) completion=view.ReadInt32(Extra+8);
    }

    internal void Set(int fps,bool auto,int timing=0)
    {
        if(fps is <20 or >1000) throw new ArgumentOutOfRangeException(nameof(fps));
        control=true;
        Renew();
        if(SupportsTiming) {
            // Older DLLs interpret bit 23 as part of the display rate.
            view.Write(Extra+4,SupportsLowLatency?timing:timing & ~Pacing.LowLatencyFlag);
            completion=view.ReadInt32(Extra+8);
        }
        view.Write(4,auto?-fps:fps);
        cursor=view.ReadInt32(12);
    }

    internal void Renew() => view.Write(8,Environment.TickCount);

    internal void ReadTimings(Action<PresentCost> accept)
    {
        if(!SupportsTiming) return;
        int end=view.ReadInt32(Extra+8);
        if(unchecked((uint)(end-completion))>Slots) completion=unchecked(end-Slots);
        while(completion!=end)
        {
            int seq=unchecked(++completion), slot=seq&(Slots-1), at=TimingHeader+slot*16;
            if(view.ReadInt32(at)!=seq) continue;
            Thread.MemoryBarrier();
            var cost=new PresentCost(view.ReadInt32(at+4),view.ReadInt32(at+8),view.ReadInt32(at+12),
                SupportsLowLatency?view.ReadInt32(PostWait+slot*4):0);
            Thread.MemoryBarrier();
            if(view.ReadInt32(at)==seq && cost.Valid) accept(cost);
        }
    }
    internal void Read(Action<int,double> accept)
    {
        int end=view.ReadInt32(12);
        if(unchecked((uint)(end-cursor))>Slots) cursor=end-Slots;
        while(cursor!=end)
        {
            var seq=unchecked(++cursor);
            var at=Header+(seq&(Slots-1))*Stride;
            if(view.ReadInt32(at)!=seq) continue;
            Thread.MemoryBarrier();
            var rate=view.ReadInt32(at+4);
            var ticks=view.ReadInt64(at+8);
            Thread.MemoryBarrier();
            if(view.ReadInt32(at)!=seq || ticks<=0 || ticks>Stopwatch.Frequency ||
                rate is < -1000 or >1000) continue;
            accept(rate,1000.0*ticks/Stopwatch.Frequency);
        }
    }
    public void Dispose()
    {
        if(control) {
            view.Write(4,0);
            if(SupportsTiming) view.Write(Extra+4,0);
        }
        view.Dispose();
    }
}
