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
    const string TrayHint="Closing keeps Frame At Time in the tray.";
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
        Home.MeasureButton.Click+=(_,_)=>MeasureGame();
        Home.Enable.Click+=(_,_)=>{ if(Home.Selected is { } game) ConfirmAuto(game.Path,0); };
        Home.More.Click+=(_,_)=>{
            if(Home.Selected is not { } game) return;
            var menu=Popup(Home.More);
            Item(menu,"NVIDIA profile…",()=>SelectProfile(game.Path,Running(game.Path).FirstOrDefault()),"Sliders");
            Item(menu,"Import PresentMon CSV…",ImportHistory,"FileIcon");
            if(summary==null || !summary.Path.Equals(game.Path,StringComparison.OrdinalIgnoreCase))
                Item(menu,"Remove from library…",()=>{
                    if(!Prompt.Confirm(this,"Remove game",$"Remove {game.Name} and its session summaries? Saved profiles and CSV files will stay in place.","Remove")) return;
                    try { library?.Save(game.Path,forget:true); ShowHome(); } catch(Exception ex){ Error(ex); }
                },"Trash").Foreground=(System.Windows.Media.Brush)FindResource("Danger");
            menu.IsOpen=true;
        };
    }

    void AddGame()
    {
        void Register(string path,int id) { Remember(path); ShowHome(path); }
        var menu=Popup(Home.Add);
        Item(menu,"Choose game executable…",()=>{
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
        if(ids.Count==0) { Home.Notice.Text="Open the game first, then click Measure."; return; }
        void Track(int id)
        {
            Stop();
            mode=Mode.Tracking;
            processId=id;
            exe=game.Path;
            Plot.Target=0;
            Target.Text="—";
            Target.IsEnabled=ApplyButton.IsEnabled=false;
            Status.Text="Measuring "+Path.GetFileName(exe);
            Status.ToolTip=exe;
            MonitorGame(false);
            if(trace==null) EndOutput("Measurement unavailable or cancelled");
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
            Home.Notice.Text="Reading frame intervals…";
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
        summary=new RunSummary(path,source,hz);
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
        Home.OpenMeter.Tag=FindResource(mode==Mode.Idle?"Game":"Pulse");
        Home.OpenMeter.Content=mode==Mode.Idle?"Game profile":"Return to session";
        Home.KeyHint.Text=(limitKey?"Ctrl + Alt + L   Limit":"Limit shortcut busy")+"     "+(HasShortcut?"Ctrl + Alt + F   HUD":"HUD shortcut busy");
        Home.Notice.Text=updates?.Pending==true ? "Update ready. Choose Exit and update in the tray menu." :
            mode==Mode.Idle ? TrayHint : "Session active   ·   "+Status.Text;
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
    }
    double homeWidth=940,homeHeight=644, meterWidth=426,meterHeight=301;
    void ResizeView(bool home)
    {
        if((MinWidth>500)==home) return;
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
        MinWidth=home?808:426; MinHeight=home?552:301;
        Width=nextWidth;
        Height=nextHeight;
    }
}
