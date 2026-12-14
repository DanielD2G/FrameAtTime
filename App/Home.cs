using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace FrameAtTime;

public partial class MainWindow
{
    readonly GameHistory? library;
    RunSummary? summary;
    bool saveCsv;
    long checkpoint;
    internal bool Idle => mode==Mode.Idle && child==null && trace==null;
    bool HistoryAvailable => mode is Mode.Output or Mode.Tracking or Mode.Waiting;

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
            if(FilePicker.Pick(this,".exe") is [var path]) Register(path,0);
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
        Item(menu,"Medir FPS sin limitar",MeasureGame,"Pulse","PresentMon");
        Item(menu,"Límite de FPS en NVIDIA…",()=>SelectProfile(game.Path,Running(game.Path).FirstOrDefault()),"Sliders");
        Item(menu,"Importar historial CSV…",ImportHistory,"FileIcon");
        Item(menu,"Quitar juego…",()=>{
            if(!Prompt.Confirm(this,"Quitar juego",$"¿Quitar {game.Name} y su historial? Se conservan los perfiles y archivos CSV.","Quitar")) return;
            try { library?.Save(game.Path,forget:true); presets.Remove(game.Path); ShowHome(); }
            catch(Exception ex){ Error(ex); }
        },"Trash");
        menu.Items.Add(new Separator());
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

    void MeasureGame()
    {
        if(Home.Selected is not { } game) return;
        var ids=Running(game.Path);
        if(ids.Count==0) { Notice.Text="Abrí el juego antes de medir."; return; }
        void Track(int id)
        {
            Stop();
            mode=Mode.Tracking;
            processId=id;
            exe=game.Path;
            Plot.Target=0;
            Status.Text= "Midiendo "+Path.GetFileName(exe);
            Status.ToolTip=exe;
            MonitorGame(false);
            if(trace==null) EndOutput("Medición cancelada o no disponible");
        }
        if(ids.Count==1) { Track(ids[0]); return; }
        var m=Popup(MeterOptions);
        foreach(int id in ids) Item(m,$"{game.Name} · {id}",()=>Track(id));
        m.IsOpen=true;
    }

    static double GameRefresh(int pid)
    {
        try {
            using var p=Process.GetProcessById(pid);
            return p.MainWindowHandle==0 ? 0 : Displays.ForWindow(p.MainWindowHandle).Hertz;
        }
        catch(Exception) { return 0; }
    }

    async void ImportHistory()
    {
        if(Home.Selected is not { } game || library==null) return;
        var files=FilePicker.Pick(this,".csv",true);
        if(files.Length==0) return;
        try
        {
            double hz=Displays.ForWindow(hwnd).Hertz;
            Notice.Text="Leyendo tiempos de cuadro…";
            var runs=await Task.Run(()=>files.Select(file=>RunSummary.Import(game.Path,file,hz)).ToArray());
            foreach(var run in runs) library.Save(game.Path,run);
            ShowHome(game.Path);
            Notice.Text=$"{runs.Length} sesiones importadas a {hz:0.##} Hz.";
        }
        catch(Exception ex) { Notice.Text=ex.Message; }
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
        if(HistoryAvailable && Home.Visibility==Visibility.Visible) ShowMeter();
        else ShowHome();
    }

    internal void ShowHome(string? focus=null)
    {
        if(!Idle && !HistoryAvailable)
        {
            Stop();
            Hud.Hide();
            mode=Mode.Idle;
        }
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
            if(HistoryAvailable) focus=exe;
            else if(focus==null && Home.Selected==null)
                focus=games.FirstOrDefault(g=>Running(g.Path).Count>0)?.Path;
            Home.LoadGames(games,library?.Bytes??0,focus);
        }
        catch(Exception ex) { Home.LoadGames(new(),0); Notice.Text="Historial no disponible · "+ex.Message; }
        if(updates?.Pending==true) Notice.Text="Actualización lista en la bandeja.";
    }

    void OpenMeter()
    {
        if(mode==Mode.Idle || mode==Mode.Clock && child==null) Start(Mode.Clock);
        else ShowMeter();
    }
    void ShowMeter()
    {
        timer.Start();
        Home.Visibility=Visibility.Collapsed;
        Meter.Visibility=Visibility.Visible;
        RefreshControls();
    }
}
