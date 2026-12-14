using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace FrameAtTime;

// Align the two visibility changes to PresentMon's QPC timestamps rather
// than pipe delivery time. Keep both ends of the run in the first group.
internal sealed class HudComparison(int pid,bool initiallyShown,double target)
{
    readonly PresentCsv parser=new(pid);
    readonly record struct Point(long At,double? Shown,double? Api,double? Wait,double? Input,bool Dropped);
    readonly List<Point> points=new();
    long first,second;
    static readonly long hz=Stopwatch.Frequency;

    internal void Read(string line)
    {
        if(parser.ReadFrame(line) is not { } frame || parser.Timestamp<=0) return;
        if(points.Count==60000) throw new IOException("Demasiados cuadros para la comparación.");
        points.Add(new(parser.Timestamp,frame.Displayed,parser.PresentMs,parser.UntilDisplay,
            parser.InputToDisplay,frame.Dropped==true));
    }

    internal bool? Change(long now)
    {
        if(points.Count==0) return null;
        var elapsed=now-points[0].At;
        if(first==0 && elapsed>=hz*15/2) { first=now; return !initiallyShown; }
        if(second==0 && elapsed>=hz*45/2) { second=now; return initiallyShown; }
        return null;
    }

    internal string Summary()
    {
        if(first==0 || second<=first || points.Count<2 || points[^1].At-points[0].At<28*hz)
            throw new IOException("Captura incompleta. Mantené el juego visible y el límite fijo durante la prueba.");
        string Section(bool shown)
        {
            var intervals=new List<double>();
            var api=new List<double>();
            var wait=new List<double>();
            var input=new List<double>();
            int pairs=0,even=0,dropped=0;
            double? previous=null;
            long last=0;
            foreach(var p in points)
            {
                bool visible=p.At<first || p.At>=second ? initiallyShown : !initiallyShown;
                if(visible!=shown || Math.Abs(p.At-first)<hz/2 || Math.Abs(p.At-second)<hz/2) {
                    previous=null;
                    continue;
                }
                if(p.Api.HasValue) api.Add(p.Api.Value);
                if(p.Dropped) ++dropped;
                if(p.Shown is not double value) { previous=null; continue; }
                intervals.Add(value);
                if(previous.HasValue && p.At>last && p.At-last<hz/2) {
                    ++pairs;
                    if(Math.Abs(value-previous.Value)<2) ++even;
                }
                previous=value;
                last=p.At;
                if(p.Wait.HasValue) wait.Add(p.Wait.Value);
                if(p.Input.HasValue) input.Add(p.Input.Value);
            }
            if(pairs<20 || intervals.Sum()<10000) throw new IOException("Faltan intervalos de pantalla en uno de los tramos.");
            static string Percentile(List<double> times,double q) => times.Count==0 ? "sin datos" :
                $"{times.Order().ElementAt((int)Math.Ceiling(times.Count*q)-1):0.000} ms";
            return (shown?"HUD visible":"HUD oculto")+$" · {intervals.Count} cuadros · {1000/intervals.Average():0.00} FPS\n"+
                $"Pares con variación < 2 ms · {100d*even/pairs:0.00} % · {dropped} descartes\n"+
                $"Error p99 en pantalla · {Percentile(intervals.Select(x=>Math.Abs(x-1000/target)).ToList(),.99)}\n"+
                $"Present p99 · {Percentile(api,.99)}\nHasta pantalla p50 · {Percentile(wait,.5)}\n"+
                $"Entrada a pantalla p50 · {Percentile(input,.5)} ({input.Count} muestras)";
        }
        return $"Objetivo {target:0.###} FPS · PresentMon\n\n"+Section(true)+"\n\n"+Section(false)+
            "\n\nLa latencia es una estimación por software. No incluye el tiempo físico del periférico ni del panel.";
    }
}

public partial class MainWindow
{
    LiveTrace? comparisonTrace;
    HudComparison? audit;
    internal string? LastComparison { get; private set; }
    bool comparing,restoreHud;
    int comparisonId;
    long comparisonDeadline;

    void ComparisonMenu(ContextMenu menu)
    {
        if(comparing) Item(menu,"Cancelar comparación del HUD",CancelComparison);
        else if(mode==Mode.Output && confirmed && !automatic)
            Item(menu,"Comparar HUD y latencia · 30 s",StartComparison,"Pulse").ToolTip=
                "PresentMon puede pedir permisos. Mantené la misma escena mientras el HUD cambia de visibilidad.";
        if(LastComparison!=null)
            Item(menu,"Última comparación del HUD",()=>Prompt.Info(this,"HUD y latencia",LastComparison));
    }

    async void StartComparison()
    {
        if(comparing || mode!=Mode.Output || automatic || !confirmed || PadOpen) return;
        int id=++comparisonId, pid=processId;
        comparing=true;
        restoreHud=Hud.IsVisible;
        Notice.Text="Preparando PresentMon. Mantené la misma escena.";
        try {
            // Keep renewing the game session while Windows displays its prompt.
            var trace=await Task.Run(()=>new LiveTrace(pid,true));
            if(id!=comparisonId) { trace.Dispose(); return; }
            comparisonTrace=trace;
            comparisonDeadline=Environment.TickCount64+50000;
            audit=new(pid,restoreHud,renderer!.SupportsTiming?pacing.EffectiveHz(fps,outputDisplay!):fps);
            Notice.Text="Midiendo 30 s · el HUD cambiará dos veces";
        } catch(Exception ex) {
            if(id==comparisonId) { CancelComparison(); Notice.Text=ex.Message; }
        }
    }

    void CancelComparison()
    {
        if(!comparing) return;
        ++comparisonId;
        comparing=false;
        audit=null;
        comparisonTrace?.Dispose();
        comparisonTrace=null;
        if(restoreHud && !exiting) Hud.Show(); else Hud.Hide();
        RefreshHud();
        Notice.Text="Comparación cancelada";
    }

    void UpdateComparison()
    {
        if(audit==null || comparisonTrace==null) return;
        try {
            bool finished=comparisonTrace.Done;
            comparisonTrace.Read(audit.Read);
            if(audit.Change(Stopwatch.GetTimestamp()) is bool show) {
                if(show) Hud.Show(); else Hud.Hide();
                RefreshHud();
            }
            if(Environment.TickCount64>=comparisonDeadline) throw new IOException("PresentMon no completó la medición.");
            if(!finished) return;
            LastComparison=outputName+" · "+audit.Summary();
            CancelComparison();
            Notice.Text="Comparación lista · abrí Última comparación del HUD en el menú";
        } catch(IOException ex) { CancelComparison(); Notice.Text=ex.Message; }
    }
}
