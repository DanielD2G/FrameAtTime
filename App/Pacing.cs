using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace FrameAtTime;

// One master switch. Keep the advanced selection across off/on cycles.
internal sealed class Pacing
{
    internal const int Adaptive=1, Predict=2, Assembly=4, LowLatencyFlag=1<<23;
    internal const int All=Adaptive|Predict|Assembly|LowLatencyFlag;
    internal bool Enabled { get; set; }
    internal int Selected { get; private set; }=All;
    internal int Settings => Enabled ? Selected : 0;

    internal void Toggle(int feature)
    {
        Selected^=feature;
        if(Selected==0) {
            Enabled=false;
            Selected=All;
        }
    }
}

internal readonly record struct PresentCost(int ApiUs,int AdvanceUs,int GuardUs,int PostWaitUs)
{
    internal bool Valid => ApiUs is >=0 and <=1000000 && AdvanceUs is >=0 and <=200 &&
        GuardUs is >=0 and <=1501 && PostWaitUs is >=0 and <=1000000;
}

public partial class MainWindow
{
    readonly Pacing pacing=new();
    readonly Queue<PresentCost> recentCosts=new();
    long nextCostReport;

    void SetPacing(int rate,bool auto)
    {
        renderer!.Set(rate,auto,pacing.Settings);
        recentCosts.Clear();
        nextCostReport=0;
        Stats.ToolTip="Intervalos entre llamadas a Present del juego";
    }

    void UpdatePacing()
    {
        if(mode!=Mode.Output || renderer is not { Connected:true }) return;
        // Don't submit pending FPS edits when toggling latency during a game.
        SetPacing(limitCeiling,automatic);
        ShowLimitHint();
    }

    void UpdateCosts()
    {
        if(!pacing.Enabled || !renderer!.SupportsTiming) return;
        renderer.ReadTimings(sample=>{
            if(recentCosts.Count==240) recentCosts.Dequeue();
            recentCosts.Enqueue(sample);
        });
        if(Environment.TickCount64<nextCostReport || recentCosts.Count==0) return;
        nextCostReport=Environment.TickCount64+1000;
        var sorted=recentCosts.Select(c=>c.ApiUs).Order().ToArray();
        double p99=sorted[(int)Math.Ceiling(.99*sorted.Length)-1]/1000d;
        var latest=recentCosts.Last();
        string wait="";
        if((pacing.Settings & Pacing.LowLatencyFlag)!=0 && renderer.SupportsLowLatency) {
            var waits=recentCosts.Select(c=>c.PostWaitUs).Order().ToArray();
            double median=(waits[(waits.Length-1)/2]+waits[waits.Length/2])/2000d;
            wait=$"Espera tras Present (mediana) · {median:0.000} ms\n";
        }
        Stats.ToolTip=$"Objetivo {fps} FPS · {sorted.Length} llamadas\n"+
            $"Duración de Present p99 · {p99:0.000} ms\n"+
            wait+
            $"Margen de espera · {latest.GuardUs/1000d:0.000} ms\n"+
            $"Cuadros adelantados · {recentCosts.Count(c=>c.AdvanceUs>0)}\n"+
            "La duración de Present excluye la espera del limitador.";
    }

    void LatencyMenu(ContextMenu menu,Button anchor)
    {
        var toggle=Item(menu,"Baja latencia",()=>{
            pacing.Enabled=!pacing.Enabled;
            UpdatePacing();
        },"Game");
        toggle.IsCheckable=true;
        toggle.IsChecked=pacing.Enabled;
        toggle.ToolTip="Activa juntas las optimizaciones de latencia. Podés personalizarlas en Avanzado.";
        if(pacing.Enabled) Item(menu,"Avanzado…",()=>AdvancedLatency(anchor));
    }

    void AdvancedLatency(Button anchor)
    {
        var menu=Popup(anchor);
        Item(menu,"Volver a ajustes",()=>Menu(anchor,new RoutedEventArgs()));
        menu.Items.Add(new Separator());
        void Option(string name,int feature,string hint)
        {
            var item=Item(menu,name,()=>{
                pacing.Toggle(feature);
                UpdatePacing();
                if(!pacing.Enabled) menu.IsOpen=false;
            });
            item.IsCheckable=true;
            item.IsChecked=(pacing.Selected & feature)!=0;
            item.StaysOpenOnClick=true;
            item.ToolTip=hint;
        }
        Option("Espera antes del próximo cuadro",Pacing.LowLatencyFlag,
            "Mueve parte de la espera para que el juego pueda leer controles más recientes.");
        Option("Espera adaptativa",Pacing.Adaptive,
            "Ajusta el margen de espera según las demoras de Windows.");
        Option("Compensación experimental",Pacing.Predict,
            "Adelanta hasta 0,2 ms cuando se repite una demora de Present.");
        Option("Espera final en ensamblador",Pacing.Assembly,
            "Usa ensamblador x64 para el tramo final de la espera.");
        menu.IsOpen=true;
    }
}
