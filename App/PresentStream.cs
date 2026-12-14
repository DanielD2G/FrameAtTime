using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;

namespace FrameAtTime;

// A per-window stream published by the opt-in game plugin. No capture or replacement window.
internal sealed class PresentStream : IDisposable
{
    const int Slots=512, Header=16, Stride=24;
    readonly MemoryMappedViewAccessor view;
    int cursor;
    bool control;
    internal bool Connected => view.ReadInt32(0)==1;

    internal PresentStream(int pid,nint window)
    {
        using var map=MemoryMappedFile.OpenExisting($@"Local\FrameAtTime_Present1_{pid}_{window}");
        view=map.CreateViewAccessor(0,Header+Stride*Slots);
        if(!Connected) {view.Dispose();throw new IOException("El juego se desconectó.");}
        cursor=view.ReadInt32(12);
    }

    internal void Set(int fps,bool auto)
    {
        if(fps is <20 or >1000) throw new ArgumentOutOfRangeException(nameof(fps));
        control=true;
        Renew();
        view.Write(4,auto?-fps:fps);
        cursor=view.ReadInt32(12);
    }

    internal void Renew() => view.Write(8,Environment.TickCount);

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
        if(control) view.Write(4,0);
        view.Dispose();
    }
}
