using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace FrameAtTime;

public partial class MainWindow
{
    readonly GameHistory? library;
    RunSummary? summary;
    bool saveCsv;
    long checkpoint;
    const string TrayHint="Al cerrar, la app sigue en la bandeja.";
    internal bool Idle => mode==Mode.Idle && child==null && trace==null;

    void ConnectHome()
    {
        Home.Add.Click+=(_,_)=>AddGame();
        Home.GetStarted.Click+=(_,_)=>{ if(Home.Selected==null) AddGame(); else ImportHistory(); };
        Home.Options.Click+=Menu;
        Home.OpenMeter.Click+=(s,e)=>{
            if(!Idle) OpenMeter();
            else if(Home.Selected is { } game) SelectProfile(game.Path,Running(game.Path).FirstOrDefault());
            else Games(s,e);
        };
        Home.MeasureButton.Click+=(s,e)=>{ if(mode==Mode.Output) MeasureClick(s,e); else MeasureGame(); };
        Home.GameChanged+=SelectControls;
        Home.Enable.Click+=(_,_)=>StartSelected();
        Home.Cap.KeyDown+=(_,e)=>{ if(e.Key==System.Windows.Input.Key.Enter) { e.Handled=true; StartSelected(); } };
        Home.Kind.Click+=(_,_)=>Choose(Home.Kind,["Automático","Fijo"],Home.Adaptive?0:1,i=>{
            Home.Adaptive=i==0; RefreshControls();
        });
        Home.StopLimit.Click+=(_,_)=>EndOutput("Límite desactivado");
        Hud.IsVisibleChanged+=(_,_)=>{
            if(quickWindow==0 && mode!=Mode.Profile) HudButton.Content=Hud.IsVisible?"Ocultar HUD":"Mostrar HUD";
        };
        Home.More.Click+=(_,_)=>{
            if(Home.Selected is not { } game) return;
            var menu=Popup(Home.More);
            Item(menu,"Perfil de NVIDIA…",()=>SelectProfile(game.Path,Running(game.Path).FirstOrDefault()),"Sliders");
            Item(menu,"Importar CSV de PresentMon…",ImportHistory,"FileIcon");
            if(summary==null || !summary.Path.Equals(game.Path,StringComparison.OrdinalIgnoreCase))
                Item(menu,"Quitar de la biblioteca…",()=>{
                    if(!Prompt.Confirm(this,"Quitar juego",$"¿Quitar {game.Name} y su historial? Se conservan los perfiles y archivos CSV.","Quitar")) return;
                    try { library?.Save(game.Path,forget:true); ShowHome(); } catch(Exception ex){ Error(ex); }
                },"Trash").Foreground=(System.Windows.Media.Brush)FindResource("Danger");
            menu.IsOpen=true;
        };
    }

    void AddGame()
    {
        void Register(string path,int id) { Remember(path); ShowHome(path); }
        var menu=Popup(Home.Add);
        Item(menu,"Elegir ejecutable…",()=>{
            if(FilePicker.Pick(this,".exe") is [var file]) Register(file,0);
        },"Folder");
        AddWindows(menu,Register);
        menu.IsOpen=true;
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
        if(ids.Count==0) { Home.Notice.Text="Primero abrí el juego y después elegí Medir FPS."; return; }
        void Track(int id)
        {
            Stop();
            mode=Mode.Tracking;
            processId=id;
            exe=game.Path;
            Plot.Target=0;
            Target.Text="—";
            Target.IsEnabled=ApplyButton.IsEnabled=false;
            Status.Text= "Midiendo "+Path.GetFileName(exe);
            Status.ToolTip=exe;
            MonitorGame(false);
            if(trace==null) EndOutput("Medición cancelada o no disponible");
        }
        if(ids.Count==1) { Track(ids[0]); return; }
        var m=Popup(Home.MeasureButton);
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
            Home.Notice.Text="Leyendo tiempos de cuadro…";
            var runs=await Task.Run(()=>files.Select(file=>RunSummary.Import(game.Path,file,hz)).ToArray());
            foreach(var run in runs) library.Save(game.Path,run);
            ShowHome(game.Path);
            Home.Notice.Text=$"Imported {runs.Length} summaries. Estimates use this display at {hz:0.##} Hz.";
        }
        catch(Exception ex) { Home.Notice.Text=ex.Message; }
    }

    void Remember(string path,GameRun? run=null)
    {
        try { library?.Save(path,run); if(library!=null) registered.Add(path); }
        catch(Exception ex) { Home.Notice.Text="History unavailable · "+ex.Message; }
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
    void HomeClick(object sender,RoutedEventArgs e) => ShowHome();
    internal void ShowHome(string? focus=null)
    {
        if(mode==Mode.Clock) { Stop(); Hud.Hide(); mode=Mode.Idle; }
        if(mode==Mode.Idle && !Watching) timer.Stop();
        Meter.Visibility=ReturnHome.Visibility=Visibility.Collapsed;
        Home.Visibility=Visibility.Visible;
        ResizeView(true);
        AutoButton.Visibility=Visibility.Collapsed;
        Home.OpenMeter.Tag=FindResource(mode==Mode.Idle?"Game":"Pulse");
        Home.OpenMeter.Content=mode==Mode.Idle?"Perfil NVIDIA":"Volver a la sesión";
        Home.KeyHint.Text=(limitKey?"Ctrl + Alt + L   Límite":"Atajo de límite ocupado")+"     "+(HasShortcut?"Ctrl + Alt + F   HUD":"Atajo de HUD ocupado")+"     L3 + R3 + X   Menú";
        Home.Notice.Text=updates?.Pending==true ? "Actualización lista. Elegí Salir y actualizar en la bandeja." :
            mode==Mode.Idle ? TrayHint : "Sesión activa   ·   "+Status.Text;
        Checkpoint(true);
        try
        {
            var games=library?.Read() ?? new();
            retryAt=0;
            registered.Clear();
            foreach(var game in games) registered.Add(game.Path);
            Home.LoadGames(games,library?.Bytes??0,focus??summary?.Path);
        }
        catch(Exception ex) { Home.LoadGames(new(),0); Home.Notice.Text="History unavailable · "+ex.Message; }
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
        Meter.Visibility=ReturnHome.Visibility=Visibility.Visible;
        ResizeView(false);
        RefreshControls();
    }
    double homeWidth=980,homeHeight=700, meterWidth=526,meterHeight=366;
    void ResizeView(bool home)
    {
        if((MinWidth>700)==home) return;
        if(WindowState==WindowState.Normal)
        {
            if(home) (meterWidth,meterHeight)=(Width,Height);
            else (homeWidth,homeHeight)=(Width,Height);
        }
        double x=Left+Width/2,y=Top+Height/2;
        double nextWidth=home?homeWidth:meterWidth, nextHeight=home?homeHeight:meterHeight;
        if(WindowState==WindowState.Normal && double.IsFinite(x) && double.IsFinite(y))
        {
            Left=Math.Clamp(x-nextWidth/2,SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenLeft+Math.Max(0,SystemParameters.VirtualScreenWidth-nextWidth));
            Top=Math.Clamp(y-nextHeight/2,SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenTop+Math.Max(0,SystemParameters.VirtualScreenHeight-nextHeight));
        }
        MinWidth=home?904:526; MinHeight=home?640:366;
        Width=nextWidth;
        Height=nextHeight;
    }
}
