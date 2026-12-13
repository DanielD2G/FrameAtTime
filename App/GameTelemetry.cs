using System.IO;

namespace FrameAtTime;

// Measures the game's Present calls independently of the overlay's swap chain.
internal sealed class GameTelemetry
{
    double elapsed;
    int frames;
    long received;
    double? rate;
    public double? Current => Environment.TickCount64-received<1800?rate:null;
    public int? Add(double interval)
    {
        if(received!=0 && Environment.TickCount64-received>=1800) { rate=null; elapsed=frames=0; received=0; }
        if(!double.IsFinite(interval) || interval<=0 || interval>500)
        {
            rate=null;
            elapsed=frames=0;
            return null;
        }
        elapsed+=interval;
        if(++frames<2 || elapsed<500) return null;
        rate=1000*frames/elapsed;
        elapsed=frames=0;
        received=Environment.TickCount64;
        return (int)Math.Clamp(Math.Round(rate.Value*10),1,10000);
    }
}

public partial class MainWindow
{
    GameTelemetry gameFps=new();
    internal void ObservePresent(double interval)
    {
        if(gameFps.Add(interval) is int tenths && child is { HasExited:false })
            child.StandardInput.WriteLine($"I{tenths}");
    }

    void LinkGameTelemetry(bool request)
    {
        if(mode!=Mode.Output || trace!=null || (!request && !LiveTrace.CanTrace)) return;
        try
        {
            if(!File.Exists(Capture.Intel)) throw new IOException("Falta PresentMon en la carpeta de la aplicación.");
            var reader=new PresentCsv(processId);
            trace=new LiveTrace(processId,false,false);
            parser=reader;
            recording=false;
        }
        catch(System.ComponentModel.Win32Exception ex) when(ex.NativeErrorCode==1223)
        {
            Status.Text="Sin permiso de medición · usando captura";
        }
        catch(Exception ex) { if(request) Error(ex); }
    }

    void ReadGameTelemetry()
    {
        if(trace==null) return;
        try
        {
            trace.Read(line=>{ if(parser!.Read(line) is double ms) ObservePresent(ms); });
            if(!trace.Done) return;
        }
        catch(IOException) { }
        trace.Dispose();
        trace=null;
        parser=null;
        gameFps=new();
        RefreshControls();
    }
}
