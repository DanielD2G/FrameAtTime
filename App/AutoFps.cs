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
    void RememberLimit(int rate,bool adaptive)
    {
        if(windowWarp) return;
        presets[exe]=(rate,adaptive);
        if(Home.Selected?.Path.Equals(exe,StringComparison.OrdinalIgnoreCase)==true)
        {
            Home.Cap.Text=rate.ToString();
            Home.Adaptive=adaptive;
        }
    }
    long nextLookup;
    (int pid,nint window) candidate;

    string ProfileEffects() => DlssProfiles.Describe(profile);

    (int cap,bool auto) SelectedLimit(string path)
    {
        if(Home.Selected?.Path.Equals(path,StringComparison.OrdinalIgnoreCase)!=true) return presets.GetValueOrDefault(path,(0,true));
        return (int.TryParse(Home.Cap.Text,out int rate) && rate is >=20 and <=1000?rate:0,Home.Adaptive);
    }

    void AutoState(bool active,bool waiting=false)
    {
        automatic=active;
        AutoLabel.Text=waiting?"Cancelar":active?"Detener Auto":"Detener";
        AutoButton.ToolTip=waiting?"Cancelar la espera":"Finalizar la sesión y volver a la biblioteca";
    }

    void AutoClick(object sender,RoutedEventArgs e) => EndOutput("Sesión finalizada");

    void ChangeLimit(int rate,bool adaptive)
    {
        if(mode!=Mode.Output || child==null || child.HasExited || outputDisplay==null)
            throw new IOException("La sesión de salida terminó.");
        if(!outputDisplay.Supports(rate,windowWarp) || adaptive && windowWarp)
            throw new IOException($"Elegí entre 20 y {outputDisplay.Maximum} FPS.");
        child.StandardInput.WriteLine((adaptive?"A":"")+rate);
        limitCeiling=fps=rate;
        Target.Text=rate.ToString();
        AutoState(adaptive);
        Plot.MarkChange(rate);
        Hud.ChangeRate(rate);
        RememberLimit(rate,adaptive);
        if(adaptive) ShowAuto(null);
        else Status.Text=$"Fijo · {rate} FPS   {outputName}";
        RefreshControls();
    }

    void StartSelected()
    {
        if(!Home.Enable.IsEnabled || Home.Selected is not { } game) return;
        if(mode==Mode.Waiting) { EndOutput("Espera cancelada"); return; }
        if(!int.TryParse(Home.Cap.Text,out int rate) || rate is <20 or >1000)
        {
            Home.Notice.Text="Escribí un valor entre 20 y 1000 FPS.";
            Home.Cap.Focus();
            return;
        }
        bool auto=Home.Adaptive;
        if(mode==Mode.Output && game.Path.Equals(exe,StringComparison.OrdinalIgnoreCase))
        {
            try { ChangeLimit(rate,auto); } catch(Exception ex) { Error(ex); }
            return;
        }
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
            var menu=Popup(Home.Enable);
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
        AutoState(auto,true);
        ShowMeter();
        Hud.Hide();
        Target.IsEnabled=ApplyButton.IsEnabled=false;
        Target.Text=cap>0?cap.ToString():"Hz";
        Status.Text=$"Esperando a {Path.GetFileName(path)}";
        Status.ToolTip=exe;
        Stats.Text=auto?"Auto · se ajustará al rendimiento del juego":"Límite fijo";
        Stats.ToolTip="Se iniciará al detectar la ventana de este ejecutable.";
        Plot.Target=0;
        Plot.Reset("Abrí el juego en modo ventana o sin bordes.\nPodés minimizar Frame At Time.");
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
        if(match.pid!=0 && match==candidate)
        {
            try { StartOutput(exe,match.pid,limitCeiling,auto:waitingAuto); }
            catch(Exception ex) { EndOutput(ex.Message); }
        }
        candidate=match;
    }

    void ShowAuto(double? input)
    {
        string source=input is >0?$"{input:0.#} FPS":"Midiendo…";
        Status.Text=$"Auto   {source}   →   {fps} FPS   ·   {outputName}";
        Status.ToolTip=$"Máximo {limitCeiling} FPS. El límite baja con la carga y se recupera cuando hay margen.";
    }
}
