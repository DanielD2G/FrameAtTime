using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Collections.Generic;

namespace FrameAtTime;

public partial class MainWindow
{
    string outputName="";
    bool automatic,waitingAuto;
    int limitCeiling;
    readonly Dictionary<string,(int cap,bool auto)> presets=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,int> autoCaps=new(StringComparer.OrdinalIgnoreCase);
    void RememberLimit(int rate,bool adaptive)
    {
        draftAuto=adaptive;
        presets[exe]=(rate,adaptive);
        if(adaptive) autoCaps[exe]=rate;
    }
    long nextLookup, connectionDeadline;
    (int pid,nint window) candidate;

    (int cap,bool auto) SelectedLimit(string path)
    {
        if(!Idle || Home.Selected?.Path.Equals(path,StringComparison.OrdinalIgnoreCase)!=true) return presets.GetValueOrDefault(path,(0,true));
        if(draftAuto && !customCap) return (0,true);
        return (int.TryParse(Target.Text,out int rate) && rate is >=20 and <=1000?rate:0,draftAuto);
    }

    void AutoState(bool active,bool waiting=false)
    {
        automatic=active;
        if(waiting) draftAuto=active;
        AutoLabel.Text=waiting?"Cancelar":"Detener";
        AutoButton.ToolTip=waiting?"Cancelar la espera":"Finalizar la sesión";
    }

    void AutoClick(object sender,RoutedEventArgs e) => EndOutput("Sesión finalizada");

    void ChangeLimit(int rate,bool adaptive)
    {
        if(mode!=Mode.Output || renderer==null || !renderer.Connected || outputDisplay==null)
            throw new IOException("La sesión de salida terminó.");
        if(!outputDisplay.Supports(rate))
            throw new IOException($"Elegí entre 20 y {outputDisplay.Maximum} FPS.");
        if(adaptive!=automatic || !adaptive && (limitCeiling!=rate || fps!=pacing.Limit(rate,outputDisplay)))
            BeginHistory(exe,adaptive?"Auto":"Paced",outputDisplay.Hertz);
        confirmed=Plot.Limiting=Hud.Plot.Limiting=false;
        SetPacing(rate,adaptive);
        lastSample=Environment.TickCount64;
        limitCeiling=rate;
        fps=ActiveLimit;
        Target.Text=rate.ToString();
        AutoState(adaptive);
        Plot.MarkChange(fps);
        Hud.ChangeRate(fps);
        RememberLimit(rate,adaptive);
        Status.Text=outputName;
        RefreshControls();
    }

    void StartSelected(int rate)
    {
        if(!Idle || Home.Selected is not { } game) return;
        bool auto=draftAuto;
        var games=Running(game.Path);
        void StartOne(int id)
        {
            try
            {
                if(id==0) ArmAuto(game.Path,rate,auto);
                else StartOutput(game.Path,id,rate,auto:auto);
            }
            catch(Exception ex) { Error(ex); }
        }
        if(games.Count<=1) StartOne(games.FirstOrDefault());
        else
        {
            var menu=Popup(ApplyButton);
            foreach(int id in games) Item(menu,game.Name,()=>StartOne(id),"Game",id.ToString());
            menu.IsOpen=true;
        }
    }

    internal void ArmAuto(string path,int cap=0,bool auto=true)
    {
        Stop();
        mode=Mode.Waiting;
        waitingAuto=auto;
        limitCeiling=cap;
        Remember(path);
        exe=Path.GetFullPath(path);
        candidate=default;
        nextLookup=0;
        connectionDeadline=0;
        AutoState(auto,true);
        ShowMeter();
        Hud.Hide();
        Target.IsEnabled=ApplyButton.IsEnabled=false;
        Target.Text=cap>0?cap.ToString():"Hz";
        Status.Text=Path.GetFileName(path);
        Status.ToolTip=exe;
        Stats.Text=auto?"El límite se ajustará al rendimiento del juego.":"El límite se mantendrá fijo.";
        Stats.ToolTip="Se iniciará al detectar la ventana de este ejecutable.";
        Plot.Target=0;
        Plot.Reset("Abrí el juego seleccionado.\nPodés minimizar Frame At Time.");
    }

    void FindAutoWindow()
    {
        if(Environment.TickCount64<nextLookup) return;
        nextLookup=Environment.TickCount64+1000;
        (int pid,nint window) match=default;
        foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
        {
            using(p)
            {
                try
                {
                    if(p.Id==Environment.ProcessId || p.MainWindowHandle==0 ||
                       !string.Equals(ExecutablePath.ForPid(p.Id),exe,StringComparison.OrdinalIgnoreCase)) continue;
                    if(match.pid!=0) { match=(-1,0); break; }
                    match=(p.Id,p.MainWindowHandle);
                }
                catch(Exception ex) when(ex is Win32Exception or InvalidOperationException) { }
            }
        }
        if(match.pid<0) { EndOutput("Hay varias ventanas. Volvé a iniciar y elegí una."); return; }
        if(match!=candidate) connectionDeadline=Environment.TickCount64+30000;
        if(match.pid!=0 && match==candidate)
        {
            try { StartOutput(exe,match.pid,limitCeiling,auto:waitingAuto); }
            catch(FileNotFoundException) when(Environment.TickCount64<connectionDeadline) { Notice.Text="Esperando la conexión del juego…"; }
            catch(Exception ex) { EndOutput(ex.Message); }
        }
        candidate=match;
    }

    void ShowAuto()
    {
        StateLabel.Text=$"Auto · {fps} FPS";
        StateLabel.ToolTip=$"Máximo {ActiveLimit} FPS. El límite baja con la carga y se recupera cuando hay margen.";
    }
}
