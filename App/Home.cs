using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace FrameAtTime;

public partial class MainWindow
{
    readonly GameHistory? library;
    RunSummary? summary;
    long checkpoint;
    internal bool Idle => mode==Mode.Idle;
    void ConnectHome()
    {
        Home.GameChanged+=SelectControls;
        Home.GetStarted.Click+=PickGame;
        Hud.IsVisibleChanged+=(_,_)=>RefreshHud();
        Target.TextChanged+=(_,_)=>{
            if(Idle) customCap=true;
            RefreshApply();
            if(mode==Mode.Output) ShowLimitHint();
        };
    }

    void PickGame(object sender,RoutedEventArgs e)
    {
        if(!Idle) return;
        var menu=Popup(sender);
        menu.MinWidth=275;
        Item(menu,"Buscar archivo .exe…",()=>{
            if(FilePicker.Pick(this) is { } path) Register(path,0);
        },"Folder");
        void Register(string file,int id)
        {
            Remember(file);
            ShowHome(file);
        }
        if(Home.Games.Count!=0)
        {
            Item(menu,"Añadir ventana abierta…",()=>{
                var windows=Popup(sender);
                AddWindows(windows,Register);
                if(windows.Items.Count==0) Item(windows,"Sin ventanas disponibles",()=>{}).IsEnabled=false;
                windows.IsOpen=true;
            },"Screen");
            menu.Items.Add(new Separator());
            foreach(var game in Home.Games)
            {
                bool selected=game==Home.Selected;
                var item=Item(menu,game.Name,()=>Home.SelectGame(game),selected?"CheckIcon":"Game",
                    Running(game.Path).Count>0?"Abierto":"");
                item.ToolTip=game.Path;
                if(selected) item.Foreground=(System.Windows.Media.Brush)FindResource("ActiveSignal");
            }
        }
        else AddWindows(menu,Register);
        menu.IsOpen=true;
    }

    void GameOptions(ContextMenu menu,SavedGame game)
    {
        Item(menu,"Quitar juego…",()=>{
            if(!Prompt.Confirm(this,"Quitar juego",$"¿Quitar {game.Name} y su historial?","Quitar")) return;
            try { library?.Save(game.Path,forget:true); presets.Remove(game.Path); autoCaps.Remove(game.Path); ShowHome(); }
            catch(Exception ex){ Error(ex); }
        },"Trash");
    }

    static List<int> Running(string path)
    {
        var list=new List<int>();
        foreach(var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
        {
            using(process)
            {
                try
                {
                    if(process.Id!=Environment.ProcessId && process.MainWindowHandle!=0 &&
                        ExecutablePath.ForPid(process.Id).Equals(path,StringComparison.OrdinalIgnoreCase))
                        list.Add(process.Id);
                }
                catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            }
        }
        return list;
    }

    void Remember(string path,GameRun? run=null)
    {
        try { library?.Save(path,run); if(library!=null) registered.Add(path); }
        catch(Exception ex) { Notice.Text="History unavailable · "+ex.Message; }
    }
    void BeginHistory(string path,string source,double hz)
    {
        FinishHistory();
        if(library==null) return;
        Remember(path);
        summary=new RunSummary(path,source,hz,live:true);
        checkpoint=Environment.TickCount64+30000;
    }
    void Checkpoint(bool force=false)
    {
        if(summary==null || !force && Environment.TickCount64<checkpoint) return;
        checkpoint=Environment.TickCount64+30000;
        if(summary.Snapshot() is { } run) Remember(summary.Path,run);
    }
    void FinishHistory()
    {
        Checkpoint(true);
        summary=null;
    }
    void HomeClick(object sender,RoutedEventArgs e)
    {
        if(!Idle && Home.Visibility==Visibility.Visible) ShowMeter();
        else ShowHome();
    }

    internal void ShowHome(string? focus=null)
    {
        if(Idle && !Watching) timer.Stop();
        Meter.Visibility=Visibility.Collapsed;
        Home.Visibility=Visibility.Visible;
        Checkpoint(true);
        try
        {
            var games=library?.Read() ?? new();
            retryAt=0;
            registered.Clear();
            foreach(var game in games) registered.Add(game.Path);
            if(!Idle) focus=exe;
            else if(focus==null && Home.Selected==null)
                focus=games.FirstOrDefault(g=>Running(g.Path).Count>0)?.Path;
            Home.LoadGames(games,library?.Bytes??0,focus);
        }
        catch(Exception ex) { Home.LoadGames(new(),0); Notice.Text="Historial no disponible · "+ex.Message; }
        if(updates?.Pending==true) Notice.Text="Actualización lista en la bandeja.";
    }

    void ShowMeter()
    {
        timer.Start();
        Home.Visibility=Visibility.Collapsed;
        Meter.Visibility=Visibility.Visible;
        RefreshControls();
    }
}
