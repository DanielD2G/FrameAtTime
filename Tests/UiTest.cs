using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using FrameAtTime;

static class UiTest
{
    internal static int Panel(int seconds, int fps,int changeAfter=0,int nextFps=0)
    {
        int exit = 1;
        var thread = new Thread(() =>
        {
            var app = new App();
            app.InitializeComponent();
            var hud = new Overlay();
            hud.Reset("NVIDIA · Whole display",fps,false);
            hud.Loaded += async (_,_) =>
            {
                try
                {
                    var display = Displays.Read().Single();
                    using var trace = new PanelTrace(display,display.Divisor(fps));
                    Console.WriteLine(trace.FileName);
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    bool captured = false;
                    var hwnd = new WindowInteropHelper(hud).Handle;
                    int hidden = 0;
                    while (watch.Elapsed.TotalSeconds < seconds)
                    {
                        await Task.Delay(200);
                        if (trace.Error != null) throw new IOException(trace.Error);
                        while (trace.TryRead(out var sample)) hud.Add(sample);
                        if (changeAfter > 0 && watch.Elapsed.TotalSeconds >= changeAfter)
                        {
                            changeAfter = 0;
                            trace.ChangeDivisor(display.Divisor(nextFps));
                            hud.ChangeRate(nextFps);
                        }
                        hud.UpdatePanel(trace);
                        if (!IsWindowVisible(hwnd)) hidden++;
                        if (!captured && watch.Elapsed.TotalSeconds > seconds/2.0)
                        {
                            captured = true;
                            var image = new RenderTargetBitmap((int)hud.ActualWidth,(int)hud.ActualHeight,
                                96,96,System.Windows.Media.PixelFormats.Pbgra32);
                            image.Render(hud);
                            var encoder = new PngBitmapEncoder();
                            encoder.Frames.Add(BitmapFrame.Create(image));
                            using var output = File.Create(Path.ChangeExtension(trace.FileName,"png"));
                            encoder.Save(output);
                        }
                    }
                    Console.WriteLine($"Screen samples={hud.Frames} gaps={trace.Gaps} hidden polls={hidden}");
                    exit = hud.Frames > 0 && hidden == 0 ? 0 : 1;
                }
                catch (Exception ex) { Console.Error.WriteLine(ex.Message); }
                finally { hud.Close(); }
            };
            app.Run(hud);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return exit;
    }
    [DllImport("user32.dll")]
    static extern bool PostMessageW(nint hwnd, int message, nint wParam, nint lParam);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")]
    static extern nint GetForegroundWindow();
    public static int Run(int externalPid=0,string? replay=null,bool output=false,RtxOptions? rtx=null,bool warp=false,int finalRate=30,bool auto=false,bool home=false,bool games=false)
    {
        int result = 1;
        var thread = new Thread(() =>
        {
            var app = new App();
            app.InitializeComponent();

            var history=home ? new GameHistory(GameHistory.DefaultPath) :
                auto || games ? new GameHistory(Path.Combine(AppContext.BaseDirectory,"test-history.json")) : null;
            string testGame=Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Probe.exe");
            if(games) history!.Save(testGame);
            var win = new MainWindow(history) { ShowActivated = false };
            win.Loaded += async (_,_) =>
            {
                try
                {
                    void Assert(bool test)
                    {
                        if (!test) throw new Exception(win.Status.Text + " / " + win.Stats.Text);
                    }
                    RenderTargetBitmap Capture(string name,FrameworkElement? target = null)
                    {
                        target ??= win;
                        target.UpdateLayout();
                        var bitmap = new RenderTargetBitmap((int)target.ActualWidth,(int)target.ActualHeight,
                            96,96,System.Windows.Media.PixelFormats.Pbgra32);
                        bitmap.Render(target);
                        var image = new PngBitmapEncoder();
                        image.Frames.Add(BitmapFrame.Create(bitmap));
                        using var output = File.Create(Path.Combine(AppContext.BaseDirectory,name + ".png"));
                        image.Save(output);
                        return bitmap;
                    }
                    void Click(System.Windows.Controls.Primitives.ButtonBase b)
                    {
                        if(b is System.Windows.Controls.Primitives.ToggleButton t) t.IsChecked=t.IsChecked!=true;
                        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    ContextMenu? opened=null;
                    EventManager.RegisterClassHandler(typeof(ContextMenu),ContextMenu.OpenedEvent,
                        new RoutedEventHandler((sender,_)=>opened=(ContextMenu)sender));
                    void ChooseOption(Button b,int i)
                    {
                        Click(b);
                        var menu=opened!;
                        ((MenuItem)menu.Items[i]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        menu.IsOpen=false;
                    }
                    if(games)
                    {
                        win.CreateTray();
                        win.StartWatcher();
                        await Task.Delay(350);
                        Assert(win.Idle && !win.Hud.IsVisible && !win.Watching);
                        Click(win.HideButton);
                        Assert(!win.IsVisible);
                        var handle=new WindowInteropHelper(win).Handle;
                        using var game=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(testGame,"--source 60") {
                            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true })!;
                        var drain=game.StandardOutput.ReadToEndAsync();
                        async Task WaitFor(Func<bool> ok,string label)
                        {
                            for(int i=0;i<70 && !ok();i++) await Task.Delay(100);
                            Console.WriteLine($"{label}  Focus {GetForegroundWindow()==game.MainWindowHandle} HUD {win.Hud.IsVisible}, auto {win.AutoLabel.Text}, meter {win.Watching}, frames {win.Hud.Frames}, {win.Home.Notice.Text}");
                            Assert(ok());
                        }
                        try
                        {
                            await WaitFor(()=>win.Watching && win.Hud.IsVisible && win.Hud.Frames>30,"Capture");
                            Capture("capture-meter",win.Hud);
                            win.Restore(true);
                            await WaitFor(()=>!win.Watching && !win.Hud.IsVisible,"Focus library");
                            Assert(SetForegroundWindow(game.MainWindowHandle));
                            Click(win.HideButton);
                            await WaitFor(()=>win.Watching && win.Hud.Frames>10,"Focus game");
                            Assert(PostMessageW(handle,0x312,0x4641,0));
                            await WaitFor(()=>!win.Hud.IsVisible && !win.Watching,"Hide");
                            Assert(PostMessageW(handle,0x312,0x4641,0));
                            await WaitFor(()=>win.Watching && win.Hud.IsVisible,"Show");
                            Assert(PostMessageW(handle,0x312,0x4642,0));
                            await WaitFor(()=>!win.Watching && win.AutoLabel.Text=="Stop Auto" && win.Hud.Frames>=30,"Limit on");
                            Assert(!win.IsVisible);
                            Capture("game-limit",win.Hud);
                            Assert(PostMessageW(handle,0x312,0x4642,0));
                            await WaitFor(()=>win.Watching && win.Idle && win.Hud.Frames>=10,"Limit off");
                        }
                        finally { game.StandardInput.Close(); await game.WaitForExitAsync(); await drain; }
                        await WaitFor(()=>!win.Watching && !win.Hud.IsVisible,"Game exited");
                        Assert(!win.IsVisible);
                        win.Restore(true);
                        Assert(win.Idle && win.IsVisible);
                        Console.WriteLine($"Limit key registered: {win.HasLimitKey}");
                        result=0;
                        return;
                    }
                    if(home)
                    {
                        win.CreateTray();
                        await Task.Delay(400);
                        Assert(win.Idle && win.Home.IsVisible && !win.Meter.IsVisible);
                        win.ShowHome();
                        await Task.Delay(100);
                        Capture("home");
                        Click(win.Home.Options);
                        await Task.Delay(180);
                        var menu=opened ?? throw new Exception("Library menu did not open");
                        var help=menu.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"How it works"));
                        help.RaiseEvent(new System.Windows.Input.MouseEventArgs(
                            System.Windows.Input.Mouse.PrimaryDevice,Environment.TickCount)
                            { RoutedEvent=UIElement.MouseEnterEvent });
                        Assert(help.IsHighlighted);
                        var snapshot=Capture("home-menu",menu);
                        // The stock WPF icon column used to cover the first letters of every row.
                        var row=(MenuItem)menu.Items[0];
                        var y=(int)row.TranslatePoint(new Point(0,row.ActualHeight/2),menu).Y;
                        var pixel=new byte[4];
                        snapshot.CopyPixels(new Int32Rect(10,y,1,1),pixel,4,0);
                        menu.MaxHeight=150;
                        menu.UpdateLayout();
                        help.BringIntoView();
                        await Task.Delay(100);
                        Capture("home-menu-short",menu);
                        var helpY=help.TranslatePoint(new Point(0,0),menu).Y;
                        Assert(helpY>=0 && helpY+help.ActualHeight<=menu.ActualHeight);
                        menu.IsOpen=false;
                        await Task.Delay(100);
                        if(pixel[3]!=255 || pixel.Take(3).Max()>100)
                            throw new Exception("Library menu has a light or transparent icon gutter");
                        Console.WriteLine("Dark menu, highlight and scrolling passed.");
                        Click(win.HideButton);
                        Assert(!win.IsVisible);
                        var tray=win.OpenTrayMenu();
                        await Task.Delay(150);
                        Assert(tray.IsOpen && !win.IsVisible);
                        Capture("tray",tray);
                        ((MenuItem)tray.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        Assert(!tray.IsOpen && win.Home.IsVisible);
                        var dialog=new Prompt(win,"Remove game");
                        dialog.ContentRendered+=(_,_)=>{ Capture("confirm",dialog); dialog.Close(); };
                        Assert(!dialog.ShowMessage("Remove this game and its session summaries? Saved profiles and CSV files will stay in place.","Remove"));
                        var picker=new FilePicker(".exe",false,AppContext.BaseDirectory){Owner=win};
                        picker.ContentRendered+=async (_,_)=>{
                            for(int i=0;i<30 && picker.Entries.Items.Count==0;i++) await Task.Delay(60);
                            picker.Filter.Text="FrameAtTime.Probe";
                            await Task.Delay(100);
                            Capture("picker",picker);
                            if(picker.Entries.Items.Count==1) {picker.Entries.SelectedIndex=0;Click(picker.Accept);}
                            else picker.Close();
                        };
                        Assert(picker.ShowDialog()==true && picker.Files.SequenceEqual(new[]{testGame}));
                        var config=new RtxWindow(60,new RtxOptions()) {Owner=win};
                        config.ContentRendered+=(_,_)=>{
                            Click(config.Latency);
                            ChooseOption(config.Quality,1);
                            ChooseOption(config.Generation,2);
                            Capture("studio",config);
                            config.Close();
                        };
                        config.ShowDialog();
                        Assert(config.Options is {Boost:true,Quality:1,Factor:3});
                        var warpDialog=new WarpWindow("Game   ·   120 Hz output") {Owner=win};
                        warpDialog.ContentRendered+=(_,_)=>{Click(warpDialog.MouseMode);Capture("warp-config",warpDialog);warpDialog.Close();};
                        warpDialog.ShowDialog();
                        var syncDialog=new SyncWindow {Owner=win};
                        syncDialog.ContentRendered+=(_,_)=>{Capture("screen-settings",syncDialog);syncDialog.Close();};
                        syncDialog.ShowDialog();
                        win.WindowState=WindowState.Minimized;
                        await Task.Delay(220);
                        Assert(!win.IsVisible && win.Idle);
                        win.Restore(true);
                        await Task.Delay(200);
                        win.Start(MainWindow.Mode.Clock);
                        await Task.Delay(1100);
                        Assert(win.Plot.Mean>0 && win.Meter.IsVisible);
                        Assert(Math.Abs(win.ActualWidth-426)<2 && Math.Abs(win.ActualHeight-301)<2);
                        Capture("meter-home");
                        Click(win.ReturnHome);
                        Assert(win.Idle && win.Home.IsVisible);
                        win.Close();
                        await Task.Delay(180);
                        Assert(!win.IsVisible);
                        win.Restore(true);
                        Assert(win.Home.IsVisible);
                        win.Home.LoadGames(new(),0);
                        await Task.Delay(120);
                        Capture("home-empty");
                        Console.WriteLine("Home, idle clock, meter navigation, tray close and restore passed.");
                        result=0;
                        return;
                    }
                    if (auto)
                    {
                        win.CreateTray();
                        string path = Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Probe.exe");
                        win.ArmAuto(path);
                        Assert(!win.ApplyButton.IsEnabled && win.AutoLabel.Text=="Cancel");
                        Click(win.AutoButton);
                        Assert(win.Idle && win.Home.IsVisible && win.AutoLabel.Text=="Auto FPS");
                        win.ArmAuto(path);
                        await Task.Delay(300);
                        Capture("auto-wait");
                        using var source = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path,"--source 120") {
                            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true })!;
                        var drain = source.StandardOutput.ReadToEndAsync();
                        try
                        {
                            for(int i=0;i<60 && win.Hud.Frames<60;i++) await Task.Delay(100);
                            Console.WriteLine(win.Stats.ToolTip);
                            Assert(win.Hud.IsVisible && win.Hud.Frames>=60 && win.AutoLabel.Text=="Stop Auto");
                            async Task Watch(int seconds)
                            {
                                for(int i=0;i<seconds;i++) {
                                    await Task.Delay(1000);
                                    Assert(win.Hud.IsVisible);
                                    Console.WriteLine($"{win.Status.Text}  {win.Stats.Text}  {win.Hud.Detail.Text}");
                                }
                            }
                            await Watch(2);
                            win.ToTray();
                            source.StandardInput.WriteLine(45);
                            await Watch(6);
                            Assert(!win.IsVisible);
                            win.Restore(false);
                            Capture("auto-low");
                            Capture("auto-low-overlay",win.Hud);
                            Assert(win.Plot.Target==40 && win.Plot.Mean is >24 and <26);
                            source.StandardInput.WriteLine(120);
                            await Watch(12);
                            Capture("auto-high");
                            Capture("auto-high-overlay",win.Hud);
                            Assert(win.Plot.Target==120 && win.Plot.Mean is >7 and <10);
                            win.Target.Text = "30";
                            Click(win.ApplyButton);
                            await Watch(2);
                            Assert(win.AutoLabel.Text=="Auto FPS" && win.Plot.Target==30 && win.Plot.Mean is >31 and <35);
                            Click(win.AutoButton);
                            await Watch(1);
                            Assert(win.AutoLabel.Text=="Stop Auto" && win.Plot.Target==120);
                        }
                        finally
                        {
                            source.StandardInput.Close();
                            await source.WaitForExitAsync();
                            await drain;
                        }
                        await Task.Delay(800);
                        Assert(!win.Hud.IsVisible && win.AutoLabel.Text=="Auto FPS");
                        var runs=history!.Read().Single().Runs;
                        Assert(runs.Any(r=>r.Decisions.Contains(40)) && runs.Any(r=>r.Mode=="Paced"));
                        win.Home.Runs.SelectedIndex=runs.FindIndex(r=>r.Decisions.Contains(40));
                        await Task.Delay(200);
                        Capture("auto-library");
                        result=0;
                        return;
                    }
                    if(rtx!=null)
                    {
                        var settings=new RtxWindow(60,rtx) { Owner=win };
                        settings.ContentRendered+=(_,_)=>{ Capture("rtx",settings); settings.Close(); };
                        settings.ShowDialog();
                        win.StartRtx(rtx,60);
                        Console.WriteLine(win.Stats.ToolTip);
                        for(int i=0;i<150 && win.RtxMeasurements is {Rendered: <45};i++) await Task.Delay(100);
                        Assert(win.RtxMeasurements is {Rendered: >=45} && win.Hud.IsVisible);
                        Console.WriteLine(win.Stats.Text);
                        win.Target.Text=finalRate.ToString();
                        Click(win.ApplyButton);
                        await Task.Delay(rtx.Factor>1?14000:5100);
                        Assert(win.Hud.IsVisible && win.RtxMeasurements is {Rendered:>120});
                        var counts=win.RtxMeasurements!;
                        Console.WriteLine($"{win.Stats.Text} · {win.Hud.Detail.Text} · {counts.Rendered} rendered, {counts.Presented} reported");
                        Capture($"rtx-{rtx.Quality}-{rtx.Factor}",win.Hud);
                        Assert(win.Plot.Mean is double ms && Math.Abs(1000/ms-finalRate)<.6 &&
                            (rtx.Factor==1 || counts.Presented>counts.Rendered && Math.Abs(counts.Ratio-rtx.Factor)<.1));
                        result=0;
                        return;
                    }
                    if (output)
                    {
                        if(warp)
                        {
                            var config=new WarpWindow("FrameAtTime.Probe.exe   ·   120 Hz output   ·   D3D11") {Owner=win};
                            config.ContentRendered+=(_,_)=>{ Click(config.MouseMode); Capture("window-warp",config); config.Close(); };
                            config.ShowDialog();
                        }
                        string path = Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Probe.exe");
                        using var source = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path,warp?"--source 30 18":"--source 120 18") {
                            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true })!;
                        var drain = source.StandardOutput.ReadToEndAsync();
                        await Task.Delay(800);
                        win.StartOutput(path,source.Id,warp?120:60,warp?new WarpOptions(90,12000,12,true):null);
                        bool rejected = false;
                        try { win.StartOutput(path,source.Id,60); }
                        catch (IOException ex) when (ex.Message.StartsWith("Another session")) { rejected = true; }
                        Assert(rejected);
                        Console.WriteLine(win.Stats.ToolTip);
                        await Task.Delay(4200);
                        Assert(win.Hud.IsVisible && win.Hud.Frames > 100 && (warp ? win.Plot.Mean is >7 and <10 : win.Plot.Mean is > 15 and < 18));
                        Capture(warp?"warp120":"output60",win.Hud);
                        Console.WriteLine(win.Stats.Text+" "+win.Hud.Detail.Text);
                        win.Target.Text = "30";
                        Click(win.ApplyButton);
                        await Task.Delay(4700);
                        Assert(win.Hud.IsVisible && win.Plot.Mean is > 31 and < 35);
                        Capture(warp?"warp30":"output30",win.Hud);
                        Console.WriteLine(win.Stats.Text+" "+win.Hud.Detail.Text);
                        win.Target.Text = "40";
                        Click(win.ApplyButton);
                        await Task.Delay(4800);
                        Assert(win.Hud.IsVisible && win.Plot.Mean is > 24 and < 26);
                        Capture(warp?"warp40":"output40",win.Hud);
                        Console.WriteLine(win.Stats.Text+" "+win.Hud.Detail.Text);
                        await source.WaitForExitAsync();
                        await drain;
                        await Task.Delay(1000);
                        Assert(!win.Hud.IsVisible && win.Status.Text.Contains("stopped"));
                        Console.WriteLine("Live output, duplicate session guard and shutdown passed.");
                        result = 0;
                        return;
                    }
                    if (replay != null)
                    {
                        win.ReplayFile(replay);
                        await Task.Delay(14000);
                        int before = win.Hud.Frames;
                        Assert(before > 100 && win.Hud.IsVisible && !win.ApplyButton.IsEnabled);
                        Capture("overlay-replay",win.Hud);
                        win.ToggleOverlay();
                        await Task.Delay(1000);
                        Assert(win.Hud.Frames > before && !win.Hud.IsVisible);
                        win.ToggleOverlay();
                        Console.WriteLine($"Replayed {win.Hud.Frames} presents. {win.Hud.Detail.Text}");
                        result = 0;
                        return;
                    }
                    if (externalPid != 0)
                    {
                        win.SelectProfile(ExecutablePath.ForPid(externalPid),externalPid);
                        win.MonitorGame(true);
                        win.WindowState = WindowState.Minimized;
                        await Task.Delay(14000);
                        Console.WriteLine($"Samples after 14 s: {win.Hud.Frames} · {win.Stats.Text}");
                        Capture("overlay-game",win.Hud);
                        int n = win.Hud.Frames;
                        await Task.Delay(24500);
                        Capture("overlay-result",win.Hud);
                        Console.WriteLine($"Final: {win.Hud.Frames} · {win.Status.Text} · {win.Stats.Text} · {win.Stats.ToolTip}");
                        Assert(n > 20 && win.Hud.Frames > n && win.Hud.IsVisible && win.Stats.Text.StartsWith("Dropped"));
                        result = 0;
                        return;
                    }
                    Assert(win.Home.IsVisible && win.Idle);
                    win.Start(MainWindow.Mode.Clock);
                    await Task.Delay(2000);
                    Assert(win.Plot.Mean is > 7 and < 10);
                    Capture("clock");
                    Click(win.Pin);
                    Assert(win.Topmost);
                    win.Start(MainWindow.Mode.Direct3D);
                    await Task.Delay(2400);
                    Assert(win.Plot.Mean is > 7 and < 10);
                    Capture("d3d11");
                    Assert(win.HasShortcut && win.Hud.IsVisible && win.Hud.Frames > 100);
                    Capture("overlay",win.Hud);
                    int previous = win.Hud.Frames;
                    var hwnd = new WindowInteropHelper(win).Handle;
                    Assert(PostMessageW(hwnd,0x312,0x4641,0));
                    await Task.Delay(350);
                    Assert(!win.Hud.IsVisible && win.Hud.Frames > previous);
                    Assert(PostMessageW(hwnd,0x312,0x4641,0));
                    await Task.Delay(120);
                    Assert(win.Hud.IsVisible);
                    win.Target.Text = "0";
                    Click(win.ApplyButton);
                    Assert(win.Status.Text.StartsWith("Enter"));
                    win.Target.Text = "60";
                    Click(win.ApplyButton);
                    await Task.Delay(1600);
                    Assert(win.Plot.Mean is > 16 and < 18);
                    Capture("live");
                    Capture("overlay-change",win.Hud);
                    win.Start(MainWindow.Mode.Warp);
                    await Task.Delay(2300);
                    Assert(win.Plot.Mean is > 15 and < 19);
                    Capture("warp");
                    var sync = new SyncWindow {Owner=win};
                    sync.ContentRendered += (_,_) =>
                    {
                        Capture("sync",sync);
                        if (sync.Preset.IsEnabled) Click(sync.Preset);
                        else sync.Close();
                    };
                    Assert(sync.ShowDialog() == true && sync.Selection == Displays.Read().First().Cap);
                    win.SelectProfile("FrameAtTime.Probe.exe",0);
                    var driver=new RtxWindow("Frame At Time - frameattime.probe.exe") {Owner=win};
                    driver.ContentRendered+=(_,_)=>{
                        ChooseOption(driver.Quality,1);
                        ChooseOption(driver.Generation,1);
                        Assert(driver.Options is {Quality:1,Factor:2} && driver.Run.IsEnabled);
                        Capture("dlss-profile",driver);
                        driver.Close();
                    };
                    driver.ShowDialog();
                    await Task.Delay(300);
                    Assert(win.Plot.Mean == null && win.Status.Text.StartsWith("NVIDIA profile"));
                    Capture("profile");
                    if (Displays.Read() is [{ Vrr: not null }])
                    {
                        win.StartPanel();
                        await Task.Delay(1200);
                        Assert(win.Hud.IsVisible && win.Hud.Frames > 1 && win.Plot.Mean > 0);
                        Capture("display-monitor");
                        int count = win.Hud.Frames;
                        win.ToggleOverlay();
                        await Task.Delay(600);
                        win.ToggleOverlay();
                        Assert(win.Hud.IsVisible && win.Hud.Frames > count);
                        win.SelectProfile("FrameAtTime.Probe.exe",0);
                        Assert(win.Plot.Mean == null);
                        Console.WriteLine("Whole display tracking and hidden HUD sampling passed.");
                    }
                    Console.WriteLine("WPF, D3D11, live 120 to 60 and profile selection passed.");
                    result = 0;
                }
                catch (Exception ex) { Console.Error.WriteLine(ex); }
                finally { win.Quit(); }
            };
            app.Run(win);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result;
    }
}
