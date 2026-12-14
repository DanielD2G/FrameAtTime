using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace FrameAtTime;

public partial class MainWindow : Window
{
    enum Mode { Idle, Output, Waiting }
    Mode mode;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    int fps = 120;
    string exe = "";
    int processId;
    long lastSample;
    internal readonly Overlay Hud = new();
    internal bool HasShortcut { get; private set; }
    const int OverlayId = 0x4641;
    nint hwnd;

    public MainWindow() : this(null) { }
    internal MainWindow(GameHistory? history,Func<nint>? foreground=null,string? settingsDirectory=null)
    {
        GetForegroundWindow=foreground??ForegroundWindow;
        settingsDirectory??=Path.GetDirectoryName(GameHistory.DefaultPath)!;
        disableFile=Path.Combine(settingsDirectory,"meter.off");
        globalFile=Path.Combine(settingsDirectory,"auto-global.on");
        meterEnabled=!File.Exists(disableFile);
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        InitializeComponent();
        library=history;
        ConnectHome();
        timer.Tick += Refresh;
        SourceInitialized += (_,_) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            limitKey=Overlay.RegisterHotKey(hwnd,LimitId,0x4003,0x4C);
            HasShortcut = Overlay.RegisterHotKey(hwnd, OverlayId, 0x4003, 0x46);
            if (!HasShortcut) Hud.Shortcut.Text = "HUD";
            HwndSource.FromHwnd(hwnd).AddHook(HandleKey);
        };
        Loaded += (_,_) => ShowHome();
        Closed += (_,_) => { watch.Stop(); padTimer.Stop(); if(limitKey) Overlay.UnregisterHotKey(hwnd,LimitId); timer.Stop(); Stop(); Hud.Close(); if (HasShortcut) Overlay.UnregisterHotKey(hwnd,OverlayId); };
    }

    nint HandleKey(nint window,int message,nint wParam,nint lParam,ref bool handled)
    {
        if(message==0x00A5 && wParam==2) // Non-client right click in the custom title bar.
        {
            handled=true;
            Menu(MeterOptions,new RoutedEventArgs());
        }
        if (message == 0x0312 && wParam == LimitId) { handled=true; LimitShortcut(); }
        if (message == 0x0312 && wParam == OverlayId) { handled = true; ToggleOverlay(); }
        return 0;
    }
    internal void ToggleOverlay()
    {
        CancelComparison();
        if(PadOpen) { DismissPad(); return; }
        if(Watching) { muted=lastWindow; StopMeter(); return; }
        if(Idle) { muted=0; WatchGame(manual:true); return; }
        if(quickWindow!=0)
        {
            if(GetForegroundWindow()!=quickWindow) return;
            quickHidden=Hud.IsVisible;
        }
        if (Hud.IsVisible) { Hud.Hide(); return; }
        Hud.Show();
        Hud.UpdateStats();
    }

    void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Maximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Normal ? WindowState.Maximized : WindowState.Normal;
    void Exit(object sender, RoutedEventArgs e) => ToTray();
    void TogglePin(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        MarkTool(Pin,Topmost);
        Pin.ToolTip=Topmost?"Dejar de fijar la ventana":"Mantener la ventana encima";
    }
    void SelectTarget(object sender, KeyboardFocusChangedEventArgs e) => Target.SelectAll();
    void TargetKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ApplyButton.IsEnabled)
        {
            e.Handled=true;
            if(Idle || HasLimitChanges) Apply(sender,e);
            else Keyboard.ClearFocus();
        }
    }
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape && (Target.IsKeyboardFocusWithin || HasLimitChanges))
        {
            e.Handled=true;
            Target.Text=(Idle?defaultCap:limitCeiling).ToString();
            if(mode==Mode.Output) { draftAuto=automatic; RefreshControls(); }
            Keyboard.ClearFocus();
        }
    }
    bool TryReadTarget(out int rate) =>
        int.TryParse(Target.Text,NumberStyles.None,CultureInfo.InvariantCulture,out rate) && rate is >=20 and <=1000;

    void Apply(object sender, RoutedEventArgs e)
    {
        if(mode==Mode.Waiting || mode==Mode.Output && !HasLimitChanges)
        {
            StopForLaunch(mode==Mode.Waiting?"Espera cancelada":"Sesión finalizada");
            return;
        }
        if (!TryReadTarget(out int n))
        {
            Notice.Text = "Elegí entre 20 y 1000 FPS.";
            Target.Focus();
            Target.SelectAll();
            return;
        }
        Keyboard.ClearFocus();
        if(Idle) { StartSelected(n); return; }
        if (mode == Mode.Output)
        {
            if (!outputDisplay!.Supports(n))
            {
                Notice.Text = $"Elegí entre 20 y {outputDisplay.Maximum} FPS.";
                return;
            }
            try { ChangeLimit(n,draftAuto); }
            catch (IOException ex) { Notice.Text=ex.Message; }
        }
    }

    void Error(Exception ex) => Prompt.Info(this,"Frame At Time",ex.Message);
    internal static MenuItem Item(ContextMenu m,string label,Action action,string? icon=null,string key="")
    {
        var item=new MenuItem { Header=label,InputGestureText=key };
        if(icon!=null) item.Icon=Application.Current.FindResource(icon);
        item.Click+=(_,_)=>action();
        m.Items.Add(item);
        return item;
    }
    static void Switch(ContextMenu menu,string name,bool active,Action click,string icon)
    {
        var item=Item(menu,name,click,icon);
        item.IsCheckable=true;
        item.IsChecked=active;
        item.StaysOpenOnClick=true;
    }
    internal static ContextMenu Popup(object button) => new() { PlacementTarget=(Button)button, Placement=PlacementMode.Bottom, VerticalOffset=5 };
    void Menu(object sender, RoutedEventArgs e)
    {
        var m = Popup(sender);
        if(Idle && Home.Selected is { } selected) GameOptions(m,selected);
        if(!Idle) Switch(m,"Mostrar HUD al abrir un juego",meterEnabled,()=>SetMeter(!meterEnabled),"Pulse");
        LatencyMenu(m,(Button)sender);
        Item(m,"Ritmo de presentación",()=>PacingMenu((Button)sender),"Screen");
        ComparisonMenu(m);
        if(m.Items.Count>0) m.Items.Add(new Separator());
        if (updates != null) Item(m, updates.Label, CheckUpdates,"Download");
        Item(m,"Cómo funciona",()=>Prompt.Info(this,"Cómo funciona",
            "Elegí un juego, ajustá los FPS y pulsá Aplicar. El mismo botón pasa a Detener. Si cambiás los FPS o el modo, pulsá Aplicar para confirmar.\n\n"+
            "Auto global aplica Auto al juego en primer plano. Funciona también desde la bandeja. Detener pausa ese juego hasta que lo vuelvas a abrir.\n\n"+
            (HasShortcut?"Ctrl + Alt + F muestra el HUD. ":"Ctrl + Alt + F está ocupado. ")+
            (limitKey?"Ctrl + Alt + L alterna el límite. ":"Ctrl + Alt + L está ocupado. ")+
            "Con mando, presioná L3 + R3 + X y usá la cruceta. A aplica y B cancela.\n\nEn juegos compatibles sin integración, Aplicar y Auto global cargan FrameAtTime.Pacer.dll. Usalos solo en juegos offline sin anticheat."),"HelpIcon");
        if(tray!=null) Item(m,updates?.Pending==true?"Salir y actualizar":"Salir de Frame At Time",Quit,"Power");
        m.IsOpen=true;
    }

    sealed record OutputSession(string Path,int Id,nint Window,Display Display,int Rate,bool Auto,
        EventWaitHandle Lease,PresentStream Stream) : IDisposable
    {
        public void Dispose()
        {
            Stream.Dispose();
            Lease.Dispose();
        }
    }

    OutputSession? outputSession;
    PresentStream? renderer => outputSession?.Stream;
    Display? outputDisplay => outputSession?.Display;
    bool confirmed;

    internal void StartOutput(string path,int id,int rate,bool auto=false,nint preferred=0) =>
        BeginOutput(OpenOutput(path,id,rate,auto,preferred));

    static OutputSession OpenOutput(string path,int id,int rate,bool auto,nint preferred)
    {
        if (!string.Equals(ExecutablePath.ForPid(id),path,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Select the game window again.");
        using var process = Process.GetProcessById(id);
        var window = preferred!=0?preferred:process.MainWindowHandle;
        GetWindowThreadProcessId(window,out int owner);
        if (window == 0 || owner!=id) throw new IOException("Select a visible game window.");
        var display = Displays.ForWindow(window);
        if (auto) rate=rate>0?Math.Min(rate,display.Maximum):display.Maximum;
        if (!display.Supports(rate)) throw new IOException($"Elegí entre 20 y {display.Maximum} FPS.");
        var session = new EventWaitHandle(false,EventResetMode.ManualReset,
            $@"Local\FrameAtTime_Output_{id}_{window}",out bool first);
        if (!first)
        {
            session.Dispose();
            throw new IOException("Another session is already pacing this window.");
        }
        try { return new(path,id,window,display,rate,auto,session,Connect(id,window)); }
        catch { session.Dispose(); throw; }
    }

    void BeginOutput(OutputSession session,bool global=false)
    {
        var (path,id,window,display,rate,auto,_,_)=session;
        Stop();
        outputSession=session;
        globalSession=global;
        if(global)
        {
            quickWindow=window;
            quickHidden=!meterEnabled;
        }
        mode=Mode.Output;
        timer.Start();
        lastSample=Environment.TickCount64;
        SetPacing(rate,auto);
        processId=id;
        exe=path;
        ShowMeter();
        BeginHistory(path,auto?"Auto":"Paced",display.Hertz);
        limitCeiling=rate;
        fps=ActiveLimit;
        Target.Text = rate.ToString();
        Plot.Target = fps;
        Plot.Reset("Esperando cuadros del juego…");
        Hud.Reset(Path.GetFileNameWithoutExtension(path)+" · Present",fps);
        PlaceHud(window);
        if(meterEnabled) Hud.Show(); else Hud.Hide();
        outputName = Path.GetFileName(path);
        Status.Text = outputName;
        automatic=auto;
        if(global) draftAuto=true;
        else RememberLimit(rate,auto);
        RefreshControls();
        Status.ToolTip = path;
        Stats.Text = "Esperando al renderizador…";
    }

    // Integrated renderers already publish a stream. Otherwise load Frame At Time's own DLL into
    // the chosen game and wait for its first paced Present to open the channel.
    internal static PresentStream Connect(int id,nint window)
    {
        try { return new PresentStream(id,window); }
        catch(FileNotFoundException) { }
        Injector.Attach(id,window);
        var until=Environment.TickCount64+3000;
        for(;;)
        {
            try { return new PresentStream(id,window); }
            catch(FileNotFoundException) when(Environment.TickCount64<until) { Thread.Sleep(50); }
            catch(FileNotFoundException)
            {
                throw new FileNotFoundException("El juego no presentó cuadros. Volvé al juego y pulsá Aplicar otra vez.");
            }
        }
    }

    bool DrainOutput()
    {
        bool changed = false;
        renderer!.Read((rate,interval)=>{
            if(rate==0 || (rate<0)!=automatic) return;
            int actual=Math.Abs(rate);
            if(!automatic && actual!=ActiveLimit || actual>ActiveLimit) return;
            if(!confirmed)
            {
                confirmed=Plot.Limiting=Hud.Plot.Limiting=true;
                RefreshControls();
            }
            if(actual!=fps)
            {
                fps=actual;
                Plot.MarkChange(fps);
                Hud.ChangeRate(fps);
            }
            var sample=new Sample(actual,interval);
            summary?.Add(sample,applied:automatic?actual:0);
            Hud.Add(sample);
            Plot.Add(interval);
            changed = true;
        });
        return changed;
    }

    void EndOutput(string message)
    {
        Stop();
        mode=Mode.Idle;
        timer.Stop();
        Status.Text = message;
        Status.ToolTip = message;
        Hud.Hide();
        ShowHome(registered.Contains(exe)?exe:null);
        Notice.Text=message;
    }

    void AddWindows(ContextMenu m,Action<string,int> select)
    {
        var available = new List<(string file,string title,int id)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.Id == Environment.ProcessId || p.MainWindowHandle == IntPtr.Zero) continue;
                    available.Add((p.ProcessName + ".exe",p.MainWindowTitle.Trim(),p.Id));
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        if(available.Count>0 && m.Items.Count>0) m.Items.Add(new Separator());
        foreach (var entry in available.OrderBy(v=>v.file))
            Item(m,string.IsNullOrEmpty(entry.title)?entry.file:entry.title, () =>
            {
                try { select(ExecutablePath.ForPid(entry.id), entry.id); }
                catch (System.ComponentModel.Win32Exception ex) { Error(ex); }
            },"Screen",entry.file).ToolTip=$"{entry.file} · PID {entry.id}";
    }

    void Stop()
    {
        CancelComparison();
        ResetGlobalCandidate();
        globalSession=false;
        DismissPad();
        Plot.Limiting=Hud.Plot.Limiting=false;
        StopMeter();
        quickWindow=0;
        quickHidden=false;
        automatic=false;
        confirmed=false;
        outputSession?.Dispose();
        outputSession=null;
        FinishHistory();
    }

    void Refresh(object? sender,EventArgs e)
    {
        if(Watching) { MeterTick(); return; }
        Checkpoint();
        if (mode == Mode.Waiting) { FindAutoWindow(); return; }
        if (mode!=Mode.Output || renderer==null) return;
        if(!renderer.Connected) { EndOutput("Sesión detenida · juego desconectado"); return; }
        renderer.Renew();
        UpdateCosts();
        UpdateComparison();
        if (!DrainOutput())
        {
            if (Environment.TickCount64-lastSample>4000)
            {
                EndOutput("Sesión detenida · el juego dejó de enviar cuadros");
                return;
            }
            if (Environment.TickCount64 - lastSample > 3000 && (Plot.Mean != null || Hud.Rate.Text!="— FPS"))
            {
                Plot.Reset("Esperando cuadros…");
                InputRate.Text="";
                Stats.Text = "Sin muestras recientes";
                Hud.Clear("Esperando cuadros");
            }
            return;
        }
        lastSample = Environment.TickCount64;
        if (Plot.Mean is double dt)
        {
            if(automatic) ShowAuto();
            Plot.InvalidateVisual();
            Hud.UpdateStats();
            Stats.Text=$"{1000/dt:0.#} FPS    ·    {dt:0.00} ms    ·    Juego";
            InputRate.Text="";
            Hud.DataSource.Text="Juego · Present";
            Hud.LimitLabel.Text=(automatic?"Auto":"Fijo")+$"   {fps} FPS";
            Hud.Detail.Text=limitKey?"L3 + R3 + X   Ajustar     ·     Ctrl + Alt + L   Detener":"L3 + R3 + X   Ajustes";
        }
    }
}
