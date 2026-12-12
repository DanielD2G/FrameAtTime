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
    internal MainWindow(GameHistory? history)
    {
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
            if (!HasShortcut) Hud.Shortcut.Text = "Shortcut busy";
            HwndSource.FromHwnd(hwnd).AddHook(HandleKey);
        };
        Loaded += (_,_) => ShowHome();
        Closed += (_,_) => { watch.Stop(); if(limitKey) Overlay.UnregisterHotKey(hwnd,LimitId); timer.Stop(); Stop(); Hud.Close(); if (HasShortcut) Overlay.UnregisterHotKey(hwnd,OverlayId); };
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
            var anchor=Home.IsVisible?Home.Options:MeterOptions;
            Menu(anchor,new RoutedEventArgs());
        }
        if (message == 0x0312 && wParam == LimitId) { handled=true; LimitShortcut(); }
        if (message == 0x0312 && wParam == OverlayId) { handled = true; ToggleOverlay(); }
        return 0;
    }
    internal void ToggleOverlay()
    {
        if(Watching) { muted=lastWindow; StopMeter(); return; }
        if(Idle) { muted=0; WatchGame(manual:true); return; }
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
        Pin.Background = (Brush)FindResource(Topmost?"Tint":"Surface");
        Pin.Foreground = (Brush)FindResource(Topmost?"ActiveSignal":"Ink");
        Pin.BorderBrush = (Brush)FindResource(Topmost?"ActiveSignal":"BorderBrush");
    }
    void SelectTarget(object sender, KeyboardFocusChangedEventArgs e) => Target.SelectAll();
    void TargetKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Apply(sender,e);
        if (e.Key == Key.Escape) { Target.Text = fps.ToString(); Keyboard.ClearFocus(); }
    }
    void Apply(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(Target.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int n)
            || ((n < 20 || n > 1000) && !(mode == Mode.Profile && n == 0 && managed)))
        {
            Status.Text = "Enter 20–1000 FPS" + (mode == Mode.Profile && managed ? " or 0 to restore." : ".");
            Target.Focus();
            Target.SelectAll();
            return;
        }
        Keyboard.ClearFocus();
        if (mode == Mode.Output)
        {
            if (outputDisplay!.Divisor(n) == 0)
            {
                Status.Text = $"Supported FPS: {outputDisplay.FixedRates()}";
                return;
            }
            try
            {
                child!.StandardInput.WriteLine(n);
                if (automatic)
                {
                    AutoState(false);
                    Status.Text = "Paced window: " + outputName;
                    Hud.SourceLabel.Text = "Paced window · DXGI";
                }
                fps = n;
                Plot.MarkChange(n);
                Hud.ChangeRate(n);
            }
            catch (IOException) { EndOutput("Output stopped"); }
            return;
        }
        if (mode == Mode.Profile)
        {
            if (apps > 1 && !Prompt.Confirm(this,"Shared NVIDIA profile",$"“{profile}” includes {apps} executables. Change the FPS setting for the entire profile?"))
                return;
            try
            {
                Profiles.Change(exe, n, profile, apps);
                SelectProfile(exe, processId, n == 0 ? "Restored" : $"Saved {n} FPS");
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
        if (Meter.IsVisible) Item(m,"Game library",()=>ShowHome(),"LibraryIcon");
        if (mode == Mode.Output) Item(m,"Stop paced output",()=>EndOutput("Output stopped"));
        if (mode==Mode.Tracking) Item(m,"Stop measuring",()=>EndOutput("Measurement stopped"));
        if(mode!=Mode.Idle && quickWindow==0) Item(m,Hud.IsVisible?"Hide overlay":"Show overlay",ToggleOverlay,"Screen",HasShortcut?"Ctrl + Alt + F":"Busy");
        Switch(m,"Show meter in games",meterEnabled,()=>SetMeter(!meterEnabled),"Pulse");
        Switch(m,"Detailed CSV for new sessions",saveCsv,()=>saveCsv=!saveCsv,"FileIcon");
        Item(m, "Open captures folder", () =>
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
                if(Idle) { pendingRate=rate; Home.Notice.Text=$"{rate} FPS selected. Pick a game profile to apply it."; }
            }
        },"Screen");
        if (mode == Mode.Profile)
        {
            Item(m,"Sync to fixed refresh…",SyncProfile);
            if(apps>0) Item(m,"DLSS driver settings…",()=>
            {
                try
                {
                    var dialog=new RtxWindow(profile) {Owner=this};
                    if(dialog.ShowDialog()!=true) return;
                    if(apps>1 && !Prompt.Confirm(this,"Shared NVIDIA profile",$"Apply to all {apps} programs in “{profile}”?")) return;
                    DlssProfiles.Change(exe,profile,apps,dialog.Options.Quality,dialog.Options.Factor);
                    SelectProfile(exe,processId,DlssProfiles.Managed(profile)?"DLSS requested":"DLSS restored");
                }
                catch(Exception ex) { Error(ex); }
            });
            if (panel == null) Item(m,"Track whole display · NVIDIA",StartPanel);
            else Item(m,"Stop display tracking", () => SelectProfile(exe,processId));
        }
        Item(m,"Open game executable…",Browse,"Game");
        int.TryParse(Target.Text, out int reference);
        if (reference is <20 or >1000) reference = 0;
        if (mode == Mode.Profile && managed)
            Item(m, "Restore previous NVIDIA limit", () => { Target.Text = "0"; Apply(sender,e); });
        if (mode == Mode.Profile && processId > 0)
        {
            Item(m,"Pace window live · Experimental…",ConfirmOutput);
            Item(m,"Window warp · Mouse look…",()=>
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
                Item(m, saveCsv?"Track live + save CSV (UAC)…":"Track live · summary only (UAC)…", () => MonitorGame(false));
                Item(m, "Benchmark 30 seconds (UAC)…", () => MonitorGame(true));
            }
            else Item(m, "Stop tracking", () => SelectProfile(exe,processId));
        }
        m.Items.Add(new Separator());
        Item(m,"Tests and tools",()=>ToolsMenu((Button)sender,reference),"Sliders","›");
        if (updates != null) Item(m, updates.Label, CheckUpdates,"Download");
        Item(m,"How it works",()=>Prompt.Info(this,"How it works",
            "The meter follows registered games in the foreground. It uses Windows Graphics Capture for timing and saves no images. Measure uses PresentMon to record displayed frames.\n\nCtrl + Alt + F toggles the meter. Ctrl + Alt + L toggles Auto for the active game. Auto paces a captured copy in windowed SDR. It can add latency and GPU load.\n\nGame profiles change persistent NVIDIA settings. Restart the game after applying a limit. Restore undoes the change. Check your game's policy before using capture tools."),"HelpIcon");
        if(tray!=null) Item(m,updates?.Pending==true?"Exit and update":"Exit Frame At Time",Quit,"Power");
        m.IsOpen=true;
    }

    void ToolsMenu(Button anchor,int reference)
    {
        var m=Popup(anchor);
        Item(m,"Back to menu",()=>Menu(anchor,new RoutedEventArgs()),"Sliders");
        m.Items.Add(new Separator());
        Item(m,reference==0?"Replay PresentMon CSV…":$"Replay CSV at {reference} FPS…",()=>{
            if(FilePicker.Pick(this,".csv") is [var file])
                try { ReplayFile(file,reference); } catch(Exception ex) { Error(ex); }
        },"FileIcon");
        Item(m,"Local timing test",()=>Start(Mode.Clock),"ClockIcon");
        Item(m,"Direct3D 11 test",()=>Start(Mode.Direct3D),"Play");
        Item(m,"RTX studio · DLSS + Reflex…",()=>{
            var settings=new RtxWindow(reference>0?reference:fps,rtx) {Owner=this};
            if(settings.ShowDialog()==true) StartRtx(settings.Options,reference>0?reference:fps);
        },"Screen");
        Item(m,"Late warp experiment",()=>Start(Mode.Warp),"Pulse");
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
            if (!int.TryParse(Target.Text,out int rate)) throw new IOException("Enter the output FPS first.");
            if (!Prompt.Confirm(this,"Paced window",$"Capture only {Path.GetFileName(exe)} (PID {processId}) with Windows Graphics Capture and display a paced copy over its window?\n\nExperimental, for windowed SDR games with V-Sync enabled at display refresh. This can increase latency and GPU load. The game keeps rendering independently. Only timing data is saved. Select Stop paced output in the menu to end capture.")) return;
            StartOutput(exe,processId,rate);
        }
        catch (Exception ex) { Error(ex); }
    }

    internal void StartOutput(string path,int id,int rate,WarpOptions? warp=null,bool auto=false)
    {
        if (!string.Equals(ExecutablePath.ForPid(id),path,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Select the game window again.");
        using var process = Process.GetProcessById(id);
        var window = process.MainWindowHandle;
        if (window == 0) throw new IOException("Select a visible game window.");
        var display = Displays.ForWindow(window);
        if (auto) rate = (int)Math.Round(display.Hertz,MidpointRounding.AwayFromZero);
        if (display.Divisor(rate) == 0) throw new IOException($"Enter one of these rates: {display.FixedRates()}.");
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
        Stop();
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
        fps = rate;
        Target.Text = fps.ToString();
        Plot.Target = fps;
        Plot.Reset("Waiting for DXGI display timestamps…");
        Hud.Reset(windowWarp?"Window warp · DXGI":"Paced window · DXGI",fps,true);
        Hud.Show();
        outputName = Path.GetFileName(path);
        Status.Text = (windowWarp?"Window warp: ":"Paced window: ")+outputName;
        AutoState(auto);
        if (auto) ShowAuto(null);
        Status.ToolTip = "Apply changes output only. Δ is the difference between the longest and shortest measured DXGI intervals at this rate.";
        Stats.Text = "Starting window capture…";
        Stats.ToolTip = saveCsv?file:"Compact history only";
    }

    internal void StartRtx(RtxOptions settings,int rate)
    {
        Stop();
        mode=Mode.Rtx;
        ShowMeter();
        rtx=settings;
        fps=rate;
        ApplyButton.IsEnabled=Target.IsEnabled=true;
        Target.Text=fps.ToString();
        Plot.Target=fps;
        Plot.Reset("Initializing NVIDIA Streamline…");
        Hud.Reset("RTX · Rendered frames",fps,false);
        Hud.Show();
        Status.Text=$"{rtx.Label}  ·  Reflex{(rtx.Boost?" + Boost":"")}" +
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
                    if (!Target.IsKeyboardFocusWithin) Target.Text = fps.ToString();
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
        ShowHome();
        Home.Notice.Text=message;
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
        Item(m, "Open game executable…", Browse,"Folder");
        try
        {
            foreach (var file in Profiles.SavedGames())
                Item(m, "Saved  ·  " + Path.GetFileName(file), () => SelectProfile(file,0));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Error(ex); }
        AddWindows(m,(file,id) => SelectProfile(file,id));
        m.IsOpen = true;
    }
    void AddWindows(ContextMenu m,Action<string,int> select)
    {
        var available = new List<(string file,int id)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.Id == Environment.ProcessId || p.MainWindowHandle == IntPtr.Zero ||
                        p.ProcessName.Equals("FrameAtTime.Probe",StringComparison.OrdinalIgnoreCase)) continue;
                    available.Add((p.ProcessName + ".exe",p.Id));
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        if(available.Count>0) m.Items.Add(new Separator());
        foreach (var entry in available.OrderBy(v=>v.file))
            Item(m,entry.file, () =>
            {
                try { select(ExecutablePath.ForPid(entry.id), entry.id); }
                catch (System.ComponentModel.Win32Exception ex) { Error(ex); }
            },"Screen",entry.id.ToString());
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
            ResetHud();
            Status.Text = $"NVIDIA profile: {Path.GetFileName(file)}";
            Status.ToolTip = p.Name+(DlssProfiles.Managed(p.Name)?" · DLSS overrides saved":"");
            Stats.ToolTip = "Profile settings. Restart the game after changing the cap.";
            string limit = p.Override switch { null => "inherited", 0 => "off", _ => $"{p.Override} FPS" };
            Stats.Text = cadence.HasValue ? $"Fixed · {cadence.Value.divisor} refreshes per frame  |  {fps} FPS target" :
                $"Limit: {limit}  |  External driver";
            Plot.Reset(cadence.HasValue ? "Restart in fullscreen with V-Sync enabled.\nApply switches back to a timer cap." :
                result == null ? "For even frame spacing, open the menu and\nchoose Sync to fixed refresh.\nApply saves a standard FPS cap." :
                result + " · Restart the game to take effect.");
        }
        catch (DllNotFoundException) { Error(new NotSupportedException("NVIDIA driver required for external limits.")); }
        catch (Exception ex) { Error(ex); }
    }

    void ResetHud()
    {
        string label = mode switch {
            Mode.Clock => "Local clock · CPU only",
            Mode.Direct3D => "Direct3D 11 · Present",
            Mode.Warp => "Late warp · Present",
            _ => Path.GetFileName(exe) + " · Displayed"
        };
        Hud.Reset(label,Plot.Target,mode is Mode.Profile or Mode.Tracking);
        if (mode == Mode.Profile) Hud.Clear("Select live tracking");
    }
    void Label()
    {
        Status.Text = mode == Mode.Clock ? "Timing test: Local clock" : "Limiting: FrameAtTime.Probe.exe";
        if (mode == Mode.Warp) Status.Text = "Late warp test: Original left · corrected right";
        Status.ToolTip = mode == Mode.Clock ? "Local CPU timer only" : "Before each Direct3D Present";
        Stats.ToolTip = "Mean of the last 120 intervals";
        Stats.Text = "Waiting for samples…";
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
            Hud.Clear(benchmark ? "Return to the game · 5 s" : "Waiting for display data");
            Hud.Show();
            Plot.Reset("Waiting for PresentMon…");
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
        StopMeter();
        quickWindow=0;
        quickHidden=false;
        AutoState(false);
        panel?.Dispose();
        panel = null;
        replay?.Dispose();
        replay = null;
        trace?.Dispose();
        trace = null;
        parser = null;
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
            try { DrainOutput(); }
            catch (IOException) { EndOutput("Output stopped · CSV write failed"); return; }
            if (child is { HasExited:true } ended)
            {
                EndOutput(ended.ExitCode switch {
                    0 => "Paced output stopped",
                    4 => "Output stopped · Unsupported FPS",
                    9 => "Window size or monitor changed · Reopen",
                    11 => "No new frames · Output stopped",
                    _ => $"Window capture unavailable ({ended.ExitCode})"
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
        if (trace != null)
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
            if (sample.Fault || sample.Dropped == true) Plot.Fault();
            if (mode is Mode.Replay or Mode.Output || trace != null)
            {
                if (sample.Shown is double shown) Plot.Add(shown);
                else Plot.Fault();
            }
            else Plot.Add(sample.Ms);
            changed = true;
        }
        if (finished) { FinishTrace(); return; }
        if (!changed)
        {
            if (Environment.TickCount64 - lastSample > 3000 && Plot.Mean != null)
            {
                Plot.Reset("Waiting for frames…");
                Stats.Text = "No recent samples";
                Hud.Clear("Waiting for frames");
            }
            return;
        }
        lastSample = Environment.TickCount64;
        if (outputStats is { } output)
        {
            if (automatic) ShowAuto(output.AutoInput);
            Plot.InvalidateVisual();
            Hud.UpdateStats();
            var spread = output.SpreadUs is double us ? (us < 1000
                ? FormattableString.Invariant($"Δ {us:F1} µs")
                : FormattableString.Invariant($"Δ {us/1000:F3} ms")) : "Δ —";
            Stats.Text = Plot.Mean is double dt
                ? FormattableString.Invariant($"{1000/dt:F2} FPS  |  {dt:F4} ms  |  {spread}")
                : "Waiting for consecutive DXGI timestamps…";
            if(quickWindow!=0) { Hud.Detail.Text=$"Auto  ·  {fps} FPS     /     Ctrl + Alt + L to stop"; return; }
            Hud.Detail.Text = windowWarp ? $"{output.Warped} warped · {output.Reused} reused · {output.Misses} off · {output.Gaps} gaps" :
                $"{output.Reused} reused · {output.UnevenSource} uneven · {output.Misses} off · {output.Gaps} gaps";
            return;
        }
        if (Plot.Mean == null) { Hud.UpdateStats(); return; }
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
        var source = mode switch { Mode.Clock => "QPC (64-bit)", Mode.Direct3D or Mode.Warp => "D3D11 (64-bit)", _ => "Displayed" };
        var avg = Plot.Mean!.Value;
        Stats.Text = panel == null ?
            FormattableString.Invariant($"FPS: {1000/avg:F0}  |  Time: {avg:F2} ms  |  API: {source}") :
            FormattableString.Invariant($"{1000/avg:F2} FPS  |  {avg:F4} ms  |  {panel.Gaps} gaps");
        Plot.InvalidateVisual();
        if (panel != null) Hud.UpdatePanel(panel);
        else Hud.UpdateStats();
    }
}
