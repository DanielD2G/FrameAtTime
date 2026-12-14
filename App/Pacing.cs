using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace FrameAtTime;

internal enum RefreshMode { Exact, Fixed, Variable }

internal readonly record struct Pacing(RefreshMode Mode=RefreshMode.Exact,bool Adaptive=false,
                                      bool Predict=false,bool Assembly=false)
{
    internal int Limit(int requested,Display display) => Mode==RefreshMode.Variable
        ? Math.Min(requested,Math.Max(20,display.Maximum-3)) : requested;
    internal int Settings(Display display) =>
        (Adaptive?1:0) | (Predict?2:0) | (Assembly?4:0) |
        (Mode==RefreshMode.Fixed && display.Hertz is >=20 and <=1000
            ? (int)Math.Round(display.Hertz*1000)<<3 : 0);
    internal double EffectiveHz(int target,Display display)
    {
        if(Mode!=RefreshMode.Fixed || target<20) return target;
        int milli=Settings(display)>>3, divisor=(milli+target*500)/(target*1000);
        if(divisor==0) return target;
        int adjusted=(milli+divisor/2)/divisor;
        return Math.Abs(adjusted-target*1000)<=2*target ? adjusted/1000d : target;
    }
}

internal readonly record struct PresentCost(int ApiUs,int AdvanceUs,int GuardUs)
{
    internal bool Valid => ApiUs is >=0 and <=1000000 && AdvanceUs is >=0 and <=200 &&
        GuardUs is >=0 and <=1501;
}

public partial class MainWindow
{
    Pacing pacing;
    readonly Queue<PresentCost> recentCosts=new();
    long nextCostReport;
    int ActiveLimit => outputDisplay==null ? limitCeiling : pacing.Limit(limitCeiling,outputDisplay);

    void SetPacing(int requested,bool auto)
    {
        CancelComparison();
        var display=outputDisplay!;
        int applied=pacing.Limit(requested,display);
        renderer!.Set(applied,auto,pacing.Settings(display));
        recentCosts.Clear();
        nextCostReport=0;
    }

    void UpdateCosts()
    {
        if(!renderer!.SupportsTiming) return;
        renderer.ReadTimings(sample=>{
            if(recentCosts.Count==240) recentCosts.Dequeue();
            recentCosts.Enqueue(sample);
        });
        if(Environment.TickCount64<nextCostReport || recentCosts.Count==0) return;
        nextCostReport=Environment.TickCount64+1000;
        var sorted=recentCosts.Select(c=>c.ApiUs).Order().ToArray();
        double p99=sorted[(int)Math.Ceiling(.99*sorted.Length)-1]/1000d;
        var latest=recentCosts.Last();
        Stats.ToolTip=$"Objetivo {pacing.EffectiveHz(fps,outputDisplay!):0.###} FPS · {sorted.Length} llamadas\n"+
            $"Duración de Present p99 · {p99:0.000} ms\n"+
            $"Margen de espera · {latest.GuardUs/1000d:0.000} ms\n"+
            $"Cuadros adelantados · {recentCosts.Count(c=>c.AdvanceUs>0)}\n"+
            "La duración de Present excluye la espera del limitador.";
    }

    internal void ApplyPacing(Pacing next)
    {
        if(next==pacing) return;
        pacing=next;
        if(mode==Mode.Output && renderer is { Connected:true }) ChangeLimit(limitCeiling,automatic);
    }

    void PacingMenu(Button anchor)
    {
        var menu=Popup(anchor);
        Item(menu,"Volver a ajustes",()=>Menu(anchor,new RoutedEventArgs()),"Sliders");
        menu.Items.Add(new Separator());
        void Choice(string title,RefreshMode selection,string hint)
        {
            var option=Item(menu,title,()=>ApplyPacing(pacing with { Mode=selection }),
                pacing.Mode==selection?"CheckIcon":null);
            option.ToolTip=hint;
        }
        Choice("FPS exactos",RefreshMode.Exact,"Mantiene los FPS elegidos.");
        Choice("Refresco fijo",RefreshMode.Fixed,"Sigue divisores de la frecuencia real con hasta 0,2 % de diferencia. Requiere una pantalla de refresco fijo.");
        Choice("VRR · margen de 3 FPS",RefreshMode.Variable,"Reserva 3 FPS bajo la frecuencia máxima. Activá VRR en la pantalla y el controlador por separado.");
        menu.Items.Add(new Separator());
        void Toggle(string name,bool active,Action click,string hint)
        {
            var item=Item(menu,name,click);
            item.IsCheckable=true;
            item.IsChecked=active;
            item.ToolTip=hint;
        }
        Toggle("Espera adaptativa",pacing.Adaptive,()=>ApplyPacing(pacing with { Adaptive=!pacing.Adaptive }),
            "Ajusta el tiempo de espera activa según las demoras de Windows.");
        Toggle("Compensación experimental",pacing.Predict,()=>ApplyPacing(pacing with { Predict=!pacing.Predict }),
            "Adelanta hasta 0,2 ms cuando se repite una demora de Present. Se suspende si la predicción falla.");
        Toggle("Espera final en ensamblador",pacing.Assembly,()=>ApplyPacing(pacing with { Assembly=!pacing.Assembly }),
            "Variante experimental x64 para comparar con C++.");
        menu.Items.Add(new Separator());
        Item(menu,"Restablecer valores iniciales",()=>ApplyPacing(default));
        menu.IsOpen=true;
    }
}
