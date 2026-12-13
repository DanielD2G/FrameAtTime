using System.Collections.Concurrent;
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
    internal enum Mode { Idle, Clock, Direct3D, Warp, Profile, Replay, Output, Rtx, Waiting, Tracking }
    RtxOptions rtx=new();
    internal RtxStats? RtxMeasurements {get; private set;}
    Mode mode;
    Process? child;
    ConcurrentQueue<Sample> buffer = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    int fps = 120;
    int? pendingRate;
    string exe = "", profile = "";
    uint apps;
    int processId;
    bool managed;
    long lastSample;
    bool recording;
    internal readonly Overlay Hud = new();
    LiveTrace? trace;
    PanelTrace? panel;
    int fixedDivisor;
    Replay? replay;
    PresentCsv? parser;
    internal bool HasShortcut { get; private set; }
    const int OverlayId = 0x4641;
    nint hwnd;
    readonly string probe = Path.Combine(AppContext.BaseDirectory, "FrameAtTime.Probe.exe");

    public MainWindow() : this(null) { }
    internal MainWindow(GameHistory? history,Func<nint>? foreground=null)
    {
        GetForegroundWindow=foreground??ForegroundWindow;
        RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
        InitializeComponent();
        library=history;
        saveCsv=history==null;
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
        StateChanged += (_,_) =>
        {
            if (mode == Mode.Clock)
            {
                if (WindowState == WindowState.Minimized && !Hud.IsVisible) Stop();
                else if (child == null && IsVisible && Meter.IsVisible) Start(Mode.Clock);
            }
        };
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
        if(PadOpen) { DismissPad(); return; }
        if(Watching) { muted=lastWindow; StopMeter(); return; }
        if(PreviewAvailable && (Idle || muted==GetForegroundWindow() || GetForegroundWindow()!=hwnd && !Hud.IsVisible)) { muted=0; WatchGame(manual:true); return; }
        if(quickWindow!=0)
        {
            if(GetForegroundWindow()!=quickWindow) return;
            quickHidden=Hud.IsVisible;
        }
        if (Hud.IsVisible)
        {
            Hud.Hide();
            if (mode == Mode.Clock && WindowState == WindowState.Minimized) Stop();
            return;
        }
        if (mode == Mode.Profile && panel == null && fixedDivisor != 0 && trace == null && Hud.Frames == 0)
        {
            StartPanel();
            return;
        }
        if (mode == Mode.Profile && panel == null && processId != 0 && trace == null && Hud.Frames == 0)
        {
            MonitorGame(false);
            return;
        }
        if (mode == Mode.Clock && child == null) Start(Mode.Clock);
        Hud.Show();
        if (panel != null) Hud.UpdatePanel(panel);
        else if (mode != Mode.Profile || trace != null) Hud.UpdateStats();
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
        if (e.Key == Key.Enter && ApplyButton.IsEnabled) { e.Handled=true; Apply(sender,e); }
        if (e.Key == Key.Escape)
        {
            Target.Text=(Idle?defaultCap:mode==Mode.Output?limitCeiling:fps).ToString();
            if(mode==Mode.Output) PickMode(automatic);
            Keyboard.ClearFocus();
        }
    }
    void Apply(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(Target.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int n)
            || ((n < 20 || n > 1000) && !(mode == Mode.Profile && n == 0 && managed)))
        {
            Notice.Text = "Elegí entre 20 y 1000 FPS" + (mode == Mode.Profile && managed ? " o 0 para restaurar." : ".");
            Target.Focus();
            Target.SelectAll();
            return;
        }
        Keyboard.ClearFocus();
        if(Idle) { StartSelected(n); return; }
        if(mode==Mode.Tracking)
        {
            try { StartOutput(exe,processId,n,auto:draftAuto); }
            catch(Exception ex) { Error(ex); }
            return;
        }
        if (mode == Mode.Output)
        {
            if (!outputDisplay!.Supports(n,windowWarp))
            {
                Notice.Text = windowWarp?$"FPS válidos · {outputDisplay.FixedRates()}":$"Elegí entre 20 y {outputDisplay.Maximum} FPS.";
                return;
            }
            try { ChangeLimit(n,!windowWarp && draftAuto); }
            catch (IOException ex) { Notice.Text=ex.Message; }
            return;
        }
        if (mode == Mode.Profile)
        {
            if (apps > 1 && !Prompt.Confirm(this,"Perfil NVIDIA compartido",$"“{profile}” includes {apps} executables. Change the FPS setting for the entire profile?"))
                return;
            try
            {
                Profiles.Change(exe, n, profile, apps);
                SelectProfile(exe, processId, n == 0 ? "Restaurado" : $"Se guardaron {n} FPS");
            }
            catch (Exception ex) { Error(ex); }
            return;
        }
        fps = n;
        Plot.MarkChange(n);
        Hud.ChangeRate(n);
        if (child == null || child.HasExited) { Start(mode); return; }
        try
        {
            child.StandardInput.WriteLine(fps);
            if (mode!=Mode.Rtx) Label();
        }
        catch (IOException) { Start(mode); }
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
    internal static void Choose(Button button,string[] options,int selected,Action<int> pick)
    {
        var menu=Popup(button);
        menu.MinWidth=button.ActualWidth;
        foreach(int i in Enumerable.Range(0,options.Length))
        {
            var item=Item(menu,options[i],()=>pick(i));
            if(i==selected) { item.Foreground=(Brush)button.FindResource("ActiveSignal"); item.InputGestureText="✓"; }
        }
        menu.IsOpen=true;
    }
    void Menu(object sender, RoutedEventArgs e)
    {
        var m = Popup(sender);
        if(Idle && Home.Selected is { } selected) GameOptions(m,selected);
        if(mode==Mode.Output && trace==null) Item(m,"Medir FPS del juego",()=>LinkGameTelemetry(true),"Pulse","PresentMon");
        if(!Idle) Switch(m,"Mostrar HUD al abrir un juego",meterEnabled,()=>SetMeter(!meterEnabled),"Pulse");
        Switch(m,"Guardar CSV en sesiones nuevas",saveCsv,()=>saveCsv=!saveCsv,"FileIcon");
        Item(m, "Abrir carpeta de capturas", () =>
        {
            var dir = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FrameAtTime","Captures"));
            Process.Start(new ProcessStartInfo(dir.FullName) { UseShellExecute=true });
        },"Folder");
        m.Items.Add(new Separator());
        Item(m, "G-SYNC / VRR…", () =>
        {
            var settings = new SyncWindow { Owner = this };
            if (settings.ShowDialog() == true && settings.Selection is int rate)
            {
                Target.Text = rate.ToString();
                if(Idle) { pendingRate=rate; Notice.Text=$"Pulsá Aplicar para usar {rate} FPS."; }
            }
        },"Screen");
        if (mode == Mode.Profile)
        {
            Item(m,"Sincronizar con frecuencia fija…",SyncProfile);
            if(apps>0) Item(m,"Opciones DLSS del controlador…",()=>
            {
                try
                {
                    var dialog=new RtxWindow(profile) {Owner=this};
                    if(dialog.ShowDialog()!=true) return;
                    if(apps>1 && !Prompt.Confirm(this,"Perfil NVIDIA compartido",$"Apply to all {apps} programs in “{profile}”?")) return;
                    DlssProfiles.Change(exe,profile,apps,dialog.Options.Quality,dialog.Options.Factor);
                    SelectProfile(exe,processId,DlssProfiles.Managed(profile)?"DLSS requested":"DLSS restored");
                }
                catch(Exception ex) { Error(ex); }
            });
            if (panel == null) Item(m,"Medir toda la pantalla · NVIDIA",StartPanel);
            else Item(m,"Detener medición de pantalla", () => SelectProfile(exe,processId));
        }
        if(mode==Mode.Profile || Idle && Home.Selected==null) Item(m,"Abrir perfil NVIDIA…",Browse,"Game");
        int.TryParse(Target.Text, out int reference);
        if (reference is <20 or >1000) reference = 0;
        if (mode == Mode.Profile && managed)
            Item(m, "Restaurar límite NVIDIA anterior", () => { Target.Text = "0"; Apply(sender,e); });
        if (mode == Mode.Profile && processId > 0)
        {
            Item(m,"Limitar ventana en vivo…",ConfirmOutput);
            Item(m,"Window Warp · Ratón…",()=>
            {
                try
                {
                    using var game=Process.GetProcessById(processId);
                    var display=Displays.ForWindow(game.MainWindowHandle);
                    int hz=(int)Math.Round(display.Hertz,MidpointRounding.AwayFromZero);
                    var settings=new WarpWindow($"{Path.GetFileName(exe)}   ·   {hz} Hz output   ·   D3D11") {Owner=this};
                    if(settings.ShowDialog()==true) StartOutput(exe,processId,hz,settings.Options);
                }
                catch(Exception ex) { Error(ex); }
            });
            if (trace == null)
            {
                Item(m, saveCsv?"Medir y guardar CSV…":"Medir y guardar resumen…", () => MonitorGame(false));
                Item(m, "Prueba de 30 segundos…", () => MonitorGame(true));
            }
            else Item(m, "Detener seguimiento", () => SelectProfile(exe,processId));
        }
        m.Items.Add(new Separator());
        Item(m,"Pruebas y herramientas",()=>ToolsMenu((Button)sender,reference),"Sliders","›");
        if (updates != null) Item(m, updates.Label, CheckUpdates,"Download");
        Item(m,"Cómo funciona",()=>Prompt.Info(this,"Cómo funciona",
            "Añadí el ejecutable del juego. El HUD indica si mide los FPS del juego, de la captura de Windows o de los envíos de la app.\n\n"+
            (HasShortcut?"Ctrl + Alt + F muestra el HUD. ":"Ctrl + Alt + F está ocupado. ")+
            (limitKey?"Ctrl + Alt + L alterna el límite. ":"Ctrl + Alt + L está ocupado. ")+
            "Con mando, presioná L3 + R3 + X y usá la cruceta. A aplica y B cancela.\n\nAuto ajusta una copia de la ventana en SDR y puede sumar latencia. El perfil NVIDIA es independiente y requiere reiniciar el juego. Usá la captura donde esté permitida."),"HelpIcon");
        if(tray!=null) Item(m,updates?.Pending==true?"Salir y actualizar":"Salir de Frame At Time",Quit,"Power");
        m.IsOpen=true;
    }

    void ToolsMenu(Button anchor,int reference)
    {
        var m=Popup(anchor);
        Item(m,"Volver a ajustes",()=>Menu(anchor,new RoutedEventArgs()),"Sliders");
        m.Items.Add(new Separator());
        Item(m,reference==0?"Reproducir CSV de PresentMon…":$"Reproducir CSV a {reference} FPS…",()=>{
            if(FilePicker.Pick(this,".csv") is [var file])
                try { ReplayFile(file,reference); } catch(Exception ex) { Error(ex); }
        },"FileIcon");
        Item(m,"Prueba del reloj local",()=>Start(Mode.Clock),"ClockIcon");
        Item(m,"Prueba de Direct3D 11",()=>Start(Mode.Direct3D),"Play");
        Item(m,"Estudio RTX · DLSS y Reflex…",()=>{
            var settings=new RtxWindow(reference>0?reference:fps,new RtxOptions()) {Owner=this};
            if(settings.ShowDialog()==true) StartRtx(settings.Options,reference>0?reference:fps);
        },"Screen");
        Item(m,"Probar Late Warp",()=>Start(Mode.Warp),"Pulse");
        m.IsOpen=true;
    }

    OutputStats? outputStats;
    bool windowWarp;
    ConcurrentQueue<string>? outputLines;
    StreamWriter? outputFile;
    Display? outputDisplay;
    EventWaitHandle? outputSession;

    void ConfirmOutput()
    {
        try
        {
            if (!int.TryParse(Target.Text,out int rate)) throw new IOException("Elegí los FPS de salida.");
            if (!Prompt.Confirm(this,"Limitar ventana",$"¿Capturar {Path.GetFileName(exe)} (PID {processId}) y mostrar una copia con el límite elegido?\n\nUsá una ventana SDR. Esto puede aumentar la latencia y el uso de GPU. El juego sigue renderizando a su ritmo. Usá Detener para cerrar la copia.")) return;
            StartOutput(exe,processId,rate);
        }
        catch (Exception ex) { Error(ex); }
    }

    internal void StartOutput(string path,int id,int rate,WarpOptions? warp=null,bool auto=false,nint preferred=0)
    {
        if (!string.Equals(ExecutablePath.ForPid(id),path,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Select the game window again.");
        using var process = Process.GetProcessById(id);
        var window = preferred!=0?preferred:process.MainWindowHandle;
        GetWindowThreadProcessId(window,out int owner);
        if (window == 0 || owner!=id) throw new IOException("Select a visible game window.");
        var display = Displays.ForWindow(window);
        if (auto) rate=rate>0?Math.Min(rate,display.Maximum):display.Maximum;
        if (!display.Supports(rate,warp!=null)) throw new IOException(warp!=null?$"Supported FPS: {display.FixedRates()}":$"Elegí entre 20 y {display.Maximum} FPS.");
        string folder = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),"FrameAtTime","Captures")).FullName;
        string file = Path.Combine(folder,$"output-{Guid.NewGuid():N}.csv");
        var session = new EventWaitHandle(false,EventResetMode.ManualReset,
            $@"Local\FrameAtTime_Output_{id}_{window}",out bool first);
        if (!first)
        {
            session.Dispose();
            throw new IOException("Another session is already pacing this window.");
        }
        // Preserve the user's existing PresentMon session when switching from Measure.
        bool keepTrace=trace!=null && processId==id && !recording;
        var savedTrace=keepTrace?trace:null;
        var savedParser=keepTrace?parser:null;
        if(keepTrace) { trace=null; parser=null; }
        Stop();
        trace=savedTrace;
        parser=savedParser;
        outputSession = session;
        try
        {
            if(saveCsv) outputFile = new StreamWriter(new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.Read));
            var lines = outputLines = new ConcurrentQueue<string>();
            outputStats = new OutputStats();
            outputDisplay = display;
            windowWarp=warp!=null;
            Launch(Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Output.exe"),$"{window} {id} {rate}{(auto?" auto":warp?.Args)}",lines.Enqueue,true);
        }
        catch { EndOutput("Capture unavailable"); throw; }
        mode = Mode.Output;
        processId=id;
        exe=path;
        ShowMeter();
        BeginHistory(path,auto?"Auto":windowWarp?"Warp":"Paced",display.Hertz);
        ApplyButton.IsEnabled = Target.IsEnabled = true;
        limitCeiling=fps=rate;
        Target.Text = fps.ToString();
        Plot.Target = fps;
        Plot.Reset("Esperando tiempos de pantalla…");
        Hud.Reset(Path.GetFileNameWithoutExtension(path),fps,true);
        Hud.Effects.Text=EffectsFor(path);
        PlaceHud(window);
        if(meterEnabled) Hud.Show(); else Hud.Hide();
        LinkGameTelemetry(false);
        outputName = Path.GetFileName(path);
        Status.Text = outputName;
        AutoState(auto);
        RememberLimit(rate,auto);
        RefreshControls();
        Status.ToolTip = path;
        Stats.Text = "Iniciando captura de ventana…";
        Stats.ToolTip = saveCsv?file:"Compact history only";
    }

    internal void StartRtx(RtxOptions settings,int rate)
    {
        Stop();
        mode=Mode.Rtx;
        ShowMeter();
        rtx=settings;
        RefreshControls();
        fps=rate;
        ApplyButton.IsEnabled=Target.IsEnabled=true;
        Target.Text=fps.ToString();
        Plot.Target=fps;
        Plot.Reset("Initializing NVIDIA Streamline…");
        Hud.Reset("RTX · Rendered frames",fps,false);
        Hud.Show();
        Hud.Effects.Text=$"{rtx.Label}   ·   Reflex {rtx.ReflexLabel}   ·   FG {(rtx.Factor>1?rtx.Factor+"×":"Off")}";
        Status.Text=$"{rtx.Label}  ·  Reflex {rtx.ReflexLabel}" +
            (rtx.Factor>1?$"  ·  FG {rtx.Factor}× requested":"");
        Status.ToolTip="Frame At Time D3D12 scene. Frame Generation requires focus.";
        Stats.Text="Preparing scene…";
        try
        {
            if(!RtxOptions.Installed) throw new IOException("Install the RTX package first.");
            string folder=Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),"FrameAtTime","Captures")).FullName;
            string file=Path.Combine(folder,$"rtx-{Guid.NewGuid():N}.csv");
            if(saveCsv) outputFile=new StreamWriter(new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.Read));
            Stats.ToolTip=saveCsv?file:"Detailed CSV disabled";
            var lines=outputLines=new ConcurrentQueue<string>();
            RtxMeasurements=new RtxStats();
            Launch(RtxOptions.PrepareProgram(),rtx.Args(fps),lines.Enqueue,true);
        }
        catch(Exception ex) { EndOutput("RTX stopped"); Error(ex); }
    }
    void DrainOutput()
    {
        if (outputLines == null) return;
        while (outputLines.TryDequeue(out var line))
        {
            if (RtxMeasurements!=null && !(line.StartsWith("fps,") || line.StartsWith("error,") ||
                (line.Length>0 && char.IsAsciiDigit(line[0])))) continue;
            outputFile?.WriteLine(line);
            var sample=RtxMeasurements!=null?RtxMeasurements.Read(line):outputStats!.Read(line);
            if (sample.HasValue)
            {
                if (summary!=null && outputStats!=null)
                {
                    bool applied=outputStats.AutoInput.HasValue;
                    if(applied!=(summary.Mode=="Auto")) BeginHistory(summary.Path,applied?"Auto":"Paced",outputDisplay!.Hertz);
                    summary?.Add(sample.Value,outputStats.Captured,applied?sample.Value.Fps:0);
                }
                if (automatic && outputStats?.AutoInput != null && sample.Value.Fps != fps)
                {
                    fps = sample.Value.Fps;
                    // The editable field holds the ceiling, not the momentary adaptive target.
                    Plot.MarkChange(fps);
                    Hud.ChangeRate(fps);
                }
                buffer.Enqueue(sample.Value);
            }
        }
        outputFile?.Flush();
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

    void SyncProfile()
    {
        if (!int.TryParse(Target.Text,out int requested) || requested is <20 or >1000)
        {
            Error(new ArgumentException("Enter the target FPS first."));
            return;
        }
        try
        {
            var display = ChooseDisplay();
            if (display == null) return;
            int divisor = display.Divisor(requested);
            if (divisor == 0)
            {
                Error(new ArgumentException($"At {display.Hertz:0.##} Hz enter one of these rates: {display.FixedRates()}."));
                return;
            }
            if (!Prompt.Confirm(this,"Fixed refresh",$"Set {profile} ({apps} executables) to one frame every {divisor} refreshes on {display.Name} ({display.Hertz:0.##} Hz)?\n\nThis sets fixed refresh and V-Sync for this profile, disables its FPS timer and requests {display.Hertz/divisor:0.###} FPS. Use fullscreen with in-game V-Sync on. This may add several frames of latency. A game can ignore this request.\n\nApply returns to a timer cap. Restore returns all original settings.")) return;
            Profiles.Change(exe,requested,profile,apps,divisor);
            SelectProfile(exe,processId,"Saved fixed refresh");
        }
        catch (Exception ex) { Error(ex); }
    }
    Display? ChooseDisplay()
    {
        var screens = Displays.Read();
        if (screens.Count == 0) throw new IOException("No active displays.");
        if (screens.Count == 1) return screens[0];
        return Prompt.Select(this,screens);
    }
    internal void StartPanel()
    {
        try
        {
            var display = ChooseDisplay();
            if (display == null) return;
            Stop();
            panel = new PanelTrace(display,fixedDivisor,saveCsv);
            ShowMeter();
            ResetHud();
            Hud.Reset("NVIDIA · Whole display",Plot.Target,false);
            Hud.Show();
            Status.Text = $"Whole display: {display.Name}";
            Stats.ToolTip = saveCsv?panel.FileName:"Detailed CSV disabled";
            Stats.Text = "Waiting for NVIDIA display flips…";
            Plot.Reset();
            lastSample = Environment.TickCount64;
        }
        catch (Exception ex) { Error(ex); }
    }
    void Games(object sender, RoutedEventArgs e)
    {
        var m = Popup(sender);
        Item(m, "Abrir perfil de otro ejecutable…", Browse,"Folder");
        try
        {
            foreach (var file in Profiles.SavedGames())
                Item(m, "Guardado  ·  " + Path.GetFileName(file), () => SelectProfile(file,0));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Error(ex); }
        AddWindows(m,(file,id) => SelectProfile(file,id));
        m.IsOpen = true;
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
                    if (p.Id == Environment.ProcessId || p.MainWindowHandle == IntPtr.Zero ||
                        p.ProcessName.Equals("FrameAtTime.Probe",StringComparison.OrdinalIgnoreCase)) continue;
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
    void Browse()
    {
        if(FilePicker.Pick(this,".exe") is [var path]) SelectProfile(path,0);
    }
    internal void SelectProfile(string file, int id, string? result = null)
    {
        try
        {
            using var p = new Nvidia(file);
            bool keepPanel = panel != null && result != null && exe == file;
            if (!keepPanel) Stop();
            ApplyButton.IsEnabled = Target.IsEnabled = true;
            mode = Mode.Profile;
            ShowMeter();
            Remember(file);
            exe = file;
            processId = id;
            profile = p.Name;
            apps = p.Apps;
            managed = Profiles.Managed(p);
            var cadence = Profiles.FixedRate(p);
            fixedDivisor = cadence?.divisor ?? 0;
            if (cadence.HasValue) fps = cadence.Value.target;
            else if (p.Effective is >=20 and <=1000) fps = p.Effective;
            Target.Text = (pendingRate??fps).ToString();
            pendingRate=null;
            int target = cadence?.target ?? p.Effective;
            if (keepPanel)
            {
                panel!.ChangeDivisor(fixedDivisor);
                Plot.MarkChange(target,true);
                Hud.ChangeRate(target,true);
                Status.Text = result + " · Restart game to apply";
                return;
            }
            Plot.Target = target;
            Hud.Hide();
            ResetHud();
            Hud.Effects.Text=ProfileEffects();
            Status.Text = $"Perfil NVIDIA · {Path.GetFileName(file)}";
            RefreshControls();
            Status.ToolTip = p.Name+(DlssProfiles.Managed(p.Name)?" · DLSS overrides saved":"");
            Stats.ToolTip = "Reiniciá el juego después de guardar el perfil.";
            string limit = p.Override switch { null => "heredado", 0 => "desactivado", _ => $"{p.Override} FPS" };
            Stats.Text = cadence.HasValue ? $"Fixed · {cadence.Value.divisor} refreshes per frame  |  {fps} FPS target" :
                $"Límite guardado   ·   {limit}   ·   Controlador NVIDIA";
            Plot.Reset(cadence.HasValue ? "Restart in fullscreen with V-Sync enabled.\nApply switches back to a timer cap." :
                result == null ? "Guardá el perfil y reiniciá el juego.\nPara ajustar los FPS en vivo, volvé al inicio\ny pulsá Aplicar." :
                result + " · Reiniciá el juego para aplicarlo.");
        }
        catch (DllNotFoundException) { Error(new NotSupportedException("NVIDIA driver required for external limits.")); }
        catch (Exception ex) { Error(ex); }
    }

    void ResetHud()
    {
        string label = mode switch {
            Mode.Clock => "Reloj local · CPU",
            Mode.Direct3D => "Direct3D 11 · Present",
            Mode.Warp => "Late warp · Present",
            _ => Path.GetFileName(exe) + " · PresentMon"
        };
        Hud.Reset(label,Plot.Target,mode is Mode.Profile or Mode.Tracking);
        if (mode == Mode.Profile) Hud.Clear("Abrí el juego para medir");
    }
    void Label()
    {
        Status.Text = mode == Mode.Clock ? "Prueba del reloj local" : "Prueba Direct3D 11";
        if (mode == Mode.Warp) Status.Text = "Late warp test: Original left · corrected right";
        Status.ToolTip = mode == Mode.Clock ? "Local CPU timer only" : "Before each Direct3D Present";
        Stats.ToolTip = "Mean of the last 120 intervals";
        Stats.Text = "Esperando muestras…";
    }
    internal void Start(Mode next)
    {
        if(next==Mode.Rtx) { StartRtx(rtx,fps); return; }
        Stop();
        ApplyButton.IsEnabled = Target.IsEnabled = true;
        mode = next;
        ShowMeter();
        Target.Text = fps.ToString();
        Plot.Target = fps;
        Plot.Reset();
        Label();
        ResetHud();
        if(mode==Mode.Warp) Hud.Effects.Text="Late Warp · demo";
        if (mode != Mode.Clock) Hud.Show();
        var queue = buffer;
        var flag = mode switch { Mode.Clock => "--clock", Mode.Warp => "--warp", _ => "--d3d" };
        Launch(probe, $"{flag} {fps}", line =>
        {
            var fields = line.Split(',');
            if (fields.Length == 3 && int.TryParse(fields[0],out var rate) && double.TryParse(fields[2],
                NumberStyles.Float, CultureInfo.InvariantCulture, out var ms)) queue.Enqueue(new Sample(rate,ms));
        });
    }
    internal void ReplayFile(string path,int reference = 0)
    {
        var playback = new Replay(path);
        Stop();
        mode = Mode.Replay;
        ShowMeter();
        replay = playback;
        ApplyButton.IsEnabled = Target.IsEnabled = false;
        Target.Text = reference > 0 ? reference.ToString() : "—";
        Status.Text = $"Replay: {playback.Name}";
        Status.ToolTip = path;
        Stats.Text = "Reading capture…";
        Stats.ToolTip = path;
        Plot.Target = reference;
        Plot.Reset();
        Hud.Reset($"Replay · {playback.Name} · Displayed",reference,true);
        Hud.Show();
        lastSample = Environment.TickCount64;
    }
    internal void MonitorGame(bool benchmark)
    {
        try
        {
            if (!string.Equals(ExecutablePath.ForPid(processId),exe,StringComparison.OrdinalIgnoreCase)) throw new IOException("Select the game again.");
            if (!File.Exists(Capture.Intel)) throw new FileNotFoundException("Install the optional Intel PresentMon component. See README.");
            Stop();
            recording = benchmark;
            parser = new PresentCsv(processId);
            trace = new LiveTrace(processId,benchmark,saveCsv);
            BeginHistory(exe,benchmark?"Benchmark":"Measured",GameRefresh(processId));
            ShowMeter();
            ResetHud();
            using var measuredGame=Process.GetProcessById(processId);
            PlaceHud(measuredGame.MainWindowHandle);
            Hud.Effects.Text=EffectsFor(exe);
            RefreshControls();
            Hud.Clear(benchmark ? "Return to the game · 5 s" : "Esperando tiempos de pantalla");
            Hud.Show();
            Plot.Reset("Esperando a PresentMon…");
            Stats.Text = benchmark ? "Benchmark  ·  30 s after a 5 s delay" : saveCsv?"Tracking  ·  CSV recording":"Tracking  ·  Summary only";
            Stats.ToolTip = trace.Saving?trace.PathName:"Compact history only";
            lastSample = Environment.TickCount64;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Stats.Text = "Capture cancelled";
            Plot.Reset("Windows permission was not granted.");
            Hud.Clear("Capture cancelled");
        }
        catch (Exception ex) { Error(ex); }
    }

    void FinishTrace()
    {
        string path = trace!.PathName;
        bool savedCsv = trace.Saving;
        FinishHistory();
        trace.Dispose();
        trace = null;
        RefreshControls();
        if (!recording)
        {
            Stats.Text = Hud.Frames > 0 ? savedCsv?"Tracking stopped  ·  CSV saved":"Tracking stopped" : "No data  ·  Check ETW permissions";
            if (Hud.Frames == 0) Hud.Clear("No display data");
            if(mode==Mode.Tracking) EndOutput(Stats.Text);
            return;
        }
        try
        {
            var data = CaptureResult.Analyze(File.ReadLines(path),processId,Plot.Target);
            Status.Text = FormattableString.Invariant($"Presented: {data.PresentedFps:0.00}  |  Displayed: {data.DisplayedFps:0.00} FPS");
            var error = data.ErrorP99 is double p99 ? $"  |  p99 error: {p99:0.00} ms" : "";
            Stats.Text = $"Dropped: {data.Drops} / {data.Presents}{error}";
            Plot.Reset();
            foreach (var dt in data.Displayed.TakeLast(180)) Plot.Add(dt);
            if (data.Drops != 0) Plot.Fault();
            Hud.SourceLabel.Text = "Benchmark complete · Displayed";
            Hud.Rate.Text = $"{data.DisplayedFps:0.00} FPS";
            Hud.Timing.Text = $"{1000/data.DisplayedFps:0.00} ms";
            Hud.Detail.Text = Stats.Text;
        }
        catch (Exception ex) { Stats.Text = "Capture unavailable"; Plot.Reset(ex.Message); Hud.Clear("Capture unavailable"); }
    }
    void Launch(string file, string args, Action<string> read, bool propagate = false)
    {
        var p = new Process { StartInfo = new ProcessStartInfo(file,args) {
            WorkingDirectory = Path.GetDirectoryName(file) ?? AppContext.BaseDirectory,
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true } };
        p.OutputDataReceived += (_,e) => { if (e.Data is string line) read(line); };
        try
        {
            p.Start();
            child = p;
            lastSample = Environment.TickCount64;
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
        }
        catch (Exception ex)
        {
            p.Dispose();
            child = null;
            if (propagate) throw;
            Error(ex);
        }
    }
    void Stop()
    {
        DismissPad();
        StopMeter();
        quickWindow=0;
        quickHidden=false;
        AutoState(false);
        gameFps=new();
        panel?.Dispose();
        panel = null;
        replay?.Dispose();
        replay = null;
        trace?.Dispose();
        trace = null;
        parser = null;
        recording=false;
        var p = child;
        child = null;
        try
        {
            if (p != null)
            {
                if (!p.HasExited) p.StandardInput.Close();
                if (!p.WaitForExit(mode==Mode.Rtx?5000:800)) p.Kill();
                p.WaitForExit(); // Finish pending stdout callbacks.
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        finally
        {
            p?.Dispose();
            try
            {
                using var log = outputFile;
                if (outputLines != null) DrainOutput();
            }
            catch (IOException) { Stats.Text = "Incomplete output CSV"; }
            outputFile = null;
            FinishHistory();
            outputSession?.Dispose();
            outputSession = null;
            outputDisplay = null;
            outputStats = null;
            RtxMeasurements=null;
            outputLines = null;
            buffer=new();
        }
    }
    void Refresh(object? sender,EventArgs e)
    {
        if(Watching) { MeterTick(); return; }
        Checkpoint();
        if (mode == Mode.Waiting) { FindAutoWindow(); return; }
        if (child == null && trace == null && replay == null && panel == null) return;
        if(mode==Mode.Rtx)
        {
            try
            {
                if(child is {HasExited:true}) child.WaitForExit();
                DrainOutput();
                if(child is {HasExited:true} stopped)
                {
                    var msg=RtxMeasurements?.Failure ?? (stopped.ExitCode==0?"RTX scene closed":$"RTX stopped ({stopped.ExitCode})");
                    EndOutput(msg);
                    return;
                }
            }
            catch(IOException) { EndOutput("RTX capture write failed"); return; }
        }
        if (mode == Mode.Output)
        {
            ReadGameTelemetry();
            try { DrainOutput(); }
            catch (IOException) { EndOutput("Output stopped · CSV write failed"); return; }
            if (child is { HasExited:true } ended)
            {
                EndOutput(ended.ExitCode switch {
                    0 => "Salida detenida",
                    4 => "Output stopped · Unsupported FPS",
                    9 => "Cambió la ventana o la pantalla. Volvé a abrir la sesión.",
                    11 => "Sin cuadros nuevos · salida detenida",
                    _ => $"Captura de ventana no disponible ({ended.ExitCode})"
                });
                return;
            }
        }
        if (panel != null)
        {
            if (panel.Error is string message) { Stop(); Plot.Reset(message); Hud.Clear("Display tracking stopped"); return; }
            while (panel.TryRead(out var sample)) buffer.Enqueue(sample);
        }
        if (replay != null)
        {
            try
            {
                if (!replay.Pump(buffer.Enqueue))
                {
                    Status.Text = $"Replay complete: {replay.Name}";
                    Hud.SourceLabel.Text = $"Replay complete · {replay.Name}";
                    replay.Dispose();
                    replay = null;
                }
            }
            catch (IOException ex) { Stop(); Plot.Reset(ex.Message); return; }
        }
        bool finished = false;
        if (mode!=Mode.Output && trace != null)
        {
            finished = trace.Done;
            try
            {
                trace.Read(line =>
                {
                    if (parser!.ReadFrame(line) is { } frame)
                    {
                        var measured=new Sample(0,frame.Presented,frame.Displayed,frame.Dropped);
                        summary?.Add(measured);
                        buffer.Enqueue(measured);
                    }
                });
            }
            catch (IOException) { if (!finished) return; }
        }
        if (mode is not (Mode.Output or Mode.Rtx) && child is { HasExited:true })
        {
            Stop();
            Stats.Text = "Test stopped";
            Hud.Clear("Test stopped");
            Plot.Reset("Press Apply to restart.");
            return;
        }
        bool changed = false;
        while (buffer.TryDequeue(out var sample))
        {
            if (mode is not (Mode.Profile or Mode.Tracking or Mode.Replay) && sample.Fps != fps) continue;
            if (!double.IsFinite(sample.Ms) || sample.Ms <= 0) continue;
            Hud.Add(sample);
            if (mode is Mode.Replay or Mode.Output || trace != null)
                Plot.AddExternal(sample);
            else
            {
                if(sample.Fault || sample.Dropped==true) Plot.Fault();
                Plot.Add(sample.Ms);
            }
            changed = true;
        }
        if (finished) { FinishTrace(); return; }
        if (!changed)
        {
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
        if (outputStats is { } output)
        {
            if (automatic) ShowAuto();
            Plot.InvalidateVisual();
            Hud.UpdateStats();
            var spread = output.SpreadUs is double us ? (us < 1000
                ? FormattableString.Invariant($"Δ {us:F1} µs")
                : FormattableString.Invariant($"Δ {us/1000:F3} ms")) : "Δ —";
            bool onScreen=!Plot.Submissions && Plot.Mean!=null;
            string label=onScreen?"Pantalla":"Envíos";
            Stats.Text=Plot.Mean is double dt
                ? $"{label}  {1000/dt:0.#} FPS    ·    {dt:0.00} ms"
                : $"Envíos  {output.SubmittedFps:0.#} FPS";
            Stats.ToolTip=onScreen?$"Tiempo entre cuadros en pantalla   ·   {spread}":"Envíos de la app. Sin tiempos de pantalla.";
            var gameRate=gameFps.Current;
            Hud.OutputReading(gameRate,output.CaptureRate,automatic,fps,windowWarp);
            var input=gameRate??output.CaptureRate;
            string sourceName=gameRate.HasValue?"Juego":"Captura";
            InputRate.Text=input is >0?$"{sourceName}  {input:0.#} FPS":"";
            InputRate.ToolTip=gameRate.HasValue?"Presentaciones del juego medidas con PresentMon":
                "Cuadros de Windows Graphics Capture. Para usar PresentMon, elegí Menú → Medir FPS del juego.";
            if(!windowWarp)
            {
                Hud.Detail.Text=limitKey?"L3 + R3 + X   Ajustar     ·     Ctrl + Alt + L   Detener":"L3 + R3 + X   Ajustes";
                return;
            }
            Hud.Detail.Text=$"{output.Warped} corregidos · {output.Reused} repetidos · {output.Gaps} huecos";
            return;
        }
        if (Plot.Mean == null)
        {
            Hud.UpdateStats();
            if(trace!=null) Stats.Text=$"PresentMon · {Hud.Rate.Text} enviados";
            return;
        }
        if (RtxMeasurements is { } gpu)
        {
            Plot.InvalidateVisual();
            Hud.UpdateStats();
            double ms=Plot.Mean.Value;
            string multiplier=rtx.Factor==1 ? "FG off" :
                gpu.Ratio<=1 ? "FG idle · focus scene" : FormattableString.Invariant($"FG {gpu.Ratio:F2}×");
            Stats.Text=FormattableString.Invariant($"{1000/ms:F1} FPS  |  {ms:F2} ms  |  {multiplier}");
            Hud.Detail.Text=$"{gpu.Width}×{gpu.Height} → 720p   ·   {multiplier}";
            return;
        }
        var source = mode switch { Mode.Clock => "QPC (64-bit)", Mode.Direct3D or Mode.Warp => "D3D11 (64-bit)", _ => Plot.Submissions?"Envíos":"Pantalla" };
        var avg = Plot.Mean!.Value;
        Stats.Text = panel == null ?
            FormattableString.Invariant($"{1000/avg:F0} FPS   ·   {avg:F2} ms   ·   {source}") :
            FormattableString.Invariant($"{1000/avg:F2} FPS  |  {avg:F4} ms  |  {panel.Gaps} gaps");
        Plot.InvalidateVisual();
        if (panel != null) Hud.UpdatePanel(panel);
        else Hud.UpdateStats();
    }
}
