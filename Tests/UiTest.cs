using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FrameAtTime;

static class UiTest
{
    static void SaveImage(string name,BitmapSource bitmap)
    {
        var image=new PngBitmapEncoder();
        image.Frames.Add(BitmapFrame.Create(bitmap));
        using var output=File.Create(Path.Combine(AppContext.BaseDirectory,name + ".png"));
        image.Save(output);
    }

    static void CheckOpaque(Window window,RenderTargetBitmap snapshot)
    {
        var pixel=new byte[4];
        snapshot.CopyPixels(new Int32Rect(9,45,1,1),pixel,4,0);
        if(window.AllowsTransparency || window.Opacity!=1 || pixel[3]!=255)
            throw new Exception($"{window.Title} should have an opaque background");
    }

    static void CheckGlass(Window window,string name,RenderTargetBitmap snapshot)
    {
        // Check the unobstructed left margin. Only the background should be translucent.
        var pixel=new byte[4];
        snapshot.CopyPixels(new Int32Rect(9,45,1,1),pixel,4,0);
        if(!window.AllowsTransparency || window.Opacity!=1 || pixel[3] is <180 or >244 || pixel.Take(3).Max()>5)
            throw new Exception($"{name} expected translucent black, got BGRA {string.Join(",",pixel)}");

        var w=snapshot.PixelWidth;
        var h=snapshot.PixelHeight;
        var scene=new DrawingVisual();
        using(var dc=scene.RenderOpen())
        {
            var dark=new Rect(0,0,w,h);
            var light=new Rect(w,0,w,h);
            dc.DrawRectangle(Brushes.Black,null,dark);
            dc.DrawRectangle(Brushes.White,null,light);
            dc.DrawImage(snapshot,dark);
            dc.DrawImage(snapshot,light);
        }
        var pair=new RenderTargetBitmap(2*w,h,96,96,PixelFormats.Pbgra32);
        pair.Render(scene);
        SaveImage(name+"-contrast",pair);
    }

    internal static int Panel(int seconds, int fps,int changeAfter=0,int nextFps=0)
    {
        int exit = 1;
        var thread = new Thread(() =>
        {
            var app = new App();
            app.InitializeComponent();
            var hud = new Overlay();
            hud.Reset("NVIDIA · Whole display",fps);
            hud.Loaded += async (_,_) =>
            {
                try
                {
                    var display = Displays.Read().Single();
                    using var trace = new PanelTrace(display,display.Divisor(fps));
                    string screenshot=Path.Combine(AppContext.BaseDirectory,$"panel-{Guid.NewGuid():N}.png");
                    Console.WriteLine(screenshot);
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    bool captured = false;
                    var hwnd = new WindowInteropHelper(hud).Handle;
                    int hidden = 0;
                    double peak = 0;
                    while (watch.Elapsed.TotalSeconds < seconds)
                    {
                        await Task.Delay(200);
                        if (trace.Error != null) throw new IOException(trace.Error);
                        while (trace.TryRead(out var sample))
                        {
                            hud.Add(sample);
                            peak = Math.Max(peak, fps>0 ? Math.Abs(sample.Ms-1000d/fps) : sample.Ms);
                        }
                        if (changeAfter > 0 && watch.Elapsed.TotalSeconds >= changeAfter)
                        {
                            changeAfter = 0;
                            trace.ChangeDivisor(display.Divisor(nextFps));
                            hud.ChangeRate(nextFps);
                            fps=nextFps;
                            peak=0;
                        }
                        hud.UpdateStats();
                        var misses = trace.ExpectedRefreshes > 0 ? $"   ·   {trace.OffCadence} off" : "";
                        hud.Detail.Text = FormattableString.Invariant($"{(fps>0?"Peak error":"Max")} {peak:0.0000} ms{misses}   ·   {trace.Gaps} gaps");
                        if (!IsWindowVisible(hwnd)) hidden++;
                        if (!captured && watch.Elapsed.TotalSeconds > seconds/2.0)
                        {
                            captured = true;
                            var image = new RenderTargetBitmap((int)hud.ActualWidth,(int)hud.ActualHeight,
                                96,96,System.Windows.Media.PixelFormats.Pbgra32);
                            image.Render(hud);
                            var encoder = new PngBitmapEncoder();
                            encoder.Frames.Add(BitmapFrame.Create(image));
                            using var output = File.Create(screenshot);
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
    static extern nint SendMessageW(nint hwnd, int message, nint wParam, nint lParam);
    [DllImport("user32.dll")]
    static extern bool PostMessageW(nint hwnd, int message, nint wParam, nint lParam);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")]
    static extern nint GetForegroundWindow();
    public static int Run(bool output=false,bool auto=false,bool home=false,bool games=false,bool simulateFocus=false, bool shared=false,bool dx12=false,bool global=false,bool compare=false)
    {
        int result = 1;
        var thread = new Thread(() =>
        {
            var app = new App();
            app.InitializeComponent();

            string settings=Path.Combine(AppContext.BaseDirectory,$"settings-{Guid.NewGuid():N}");
            var history=global ? new GameHistory(Path.Combine(settings,"history.json")) :
                home ? new GameHistory(GameHistory.DefaultPath) :
                auto || games || output || compare ? new GameHistory(Path.Combine(AppContext.BaseDirectory,$"test-{Guid.NewGuid():N}.json")) : null;
            string testGame=Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Probe.exe");
            if(games) history!.Save(testGame);
            nint activeWindow=0;
            var win = new MainWindow(history,simulateFocus?()=>activeWindow:null,settings) { ShowActivated = false };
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
                        SaveImage(name,bitmap);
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
                    if(compare)
                    {
                        using var run=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(testGame,"--queue12 0 90") {
                            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true })!;
                        var drain=run.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
                        try {
                            await Task.Delay(900);
                            win.StartOutput(testGame,run.Id,60);
                            await Task.Delay(1600);
                            Assert(win.Plot.Limiting && win.Stats.ToolTip?.ToString()?.Contains("p99")==true);
                            bool visible=win.Hud.IsVisible;
                            Click(win.MeterOptions);
                            await Task.Delay(150);
                            var item=opened!.Items.OfType<MenuItem>().Single(i=>i.Header.ToString()!.StartsWith("Comparar HUD"));
                            opened.IsOpen=false;
                            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                            bool switched=false;
                            for(int i=0;i<300 && win.LastComparison==null;i++) {
                                await Task.Delay(200);
                                if(win.Hud.IsVisible!=visible) switched=true;
                                if(i%25==0) Console.WriteLine(win.Notice.Text);
                                if(!win.Notice.Text.StartsWith("Preparando") && !win.Notice.Text.StartsWith("Midiendo")) break;
                            }
                            Console.WriteLine(win.LastComparison??win.Notice.Text);
                            Assert(win.LastComparison!=null && switched && win.Hud.IsVisible==visible && win.Plot.Limiting);
                            Click(win.ApplyButton);
                            result=0;
                        }
                        finally {
                            if(!run.HasExited) run.Kill();
                            await run.WaitForExitAsync();
                            await drain;
                        }
                        return;
                    }
                    if(global)
                    {
                        await GlobalAutoTest.Run(win,history!,settings,w=>activeWindow=w,Click,name=>Capture(name));
                        result=0;
                        return;
                    }
                    if(games)
                    {
                        win.CreateTray();
                        win.StartWatcher();
                        await Task.Delay(350);
                        Assert(win.Idle && !win.Hud.IsVisible && !win.Watching);
                        if(simulateFocus) Click(win.Pin);
                        else { Click(win.HideButton); Assert(!win.IsVisible ); }
                        var handle=new WindowInteropHelper(win).Handle;
                        using var game=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(testGame,"--source 60") {
                            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true })!;
                        var drain=game.StandardOutput.ReadToEndAsync();
                        async Task WaitFor(Func<bool> ok,string label)
                        {
                            for(int i=0;i<70 && !ok();i++) await Task.Delay(100);
                            Console.WriteLine($"{label}  Focus {(simulateFocus?"simulated":(GetForegroundWindow()==game.MainWindowHandle).ToString())} HUD {win.Hud.IsVisible}, action {win.ApplyButton.Content}, meter {win.Watching}, frames {win.Hud.Frames}, {win.Notice.Text}");
                            Assert(ok());
                        }
                        try
                        {
                            for(int i=0;i<50 && game.MainWindowHandle==0;i++) { await Task.Delay(100); game.Refresh(); }
                            if(simulateFocus) activeWindow=game.MainWindowHandle;
                            else SetForegroundWindow(game.MainWindowHandle);
                            await WaitFor(()=>win.Watching && win.Hud.IsVisible && win.Hud.Frames>30,"Capture");
                            Capture("capture-meter",win.Hud);
                            if(simulateFocus)
                            {
                                Assert(win.Topmost && win.Meter.IsVisible && win.Stats.Text.Contains("Juego") && win.Plot.Mean>0);
                                Assert(win.Target.Text==Displays.ForWindow(activeWindow).Maximum.ToString());
                                Capture("pinned-preview");
                                Click(win.Pin);
                            }
                            win.Restore(true);
                            if(simulateFocus) activeWindow=handle;
                            await WaitFor(()=>!win.Watching && !win.Hud.IsVisible,"Focus library");
                            Assert(win.Home.IsVisible && !win.Meter.IsVisible);
                            if(simulateFocus) activeWindow=game.MainWindowHandle;
                            else Assert(SetForegroundWindow(game.MainWindowHandle));
                            Click(win.HideButton);
                            await WaitFor(()=>win.Watching && win.Hud.Frames>10,"Focus game");
                            Assert(PostMessageW(handle,0x312,0x4641,0));
                            await WaitFor(()=>!win.Hud.IsVisible && !win.Watching,"Hide");
                            Assert(PostMessageW(handle,0x312,0x4641,0));
                            await WaitFor(()=>win.Watching && win.Hud.IsVisible,"Show");
                            Assert(PostMessageW(handle,0x312,0x4642,0));
                            await WaitFor(()=>!win.Watching && win.StateLabel.Text.StartsWith("Auto") && win.Hud.Frames>=30 && win.Hud.SourceLabel.Text.Contains("·"),"Limit on");
                            Assert(!win.IsVisible);
                            Capture("game-limit",win.Hud);
                            Assert(PostMessageW(handle,0x312,0x4642,0));
                            await WaitFor(()=>win.Watching && win.Idle && win.Hud.Frames>=10,"Limit off");
                            var pad=new PadInput();
                            void Send(ushort bits)
                            {
                                var action=pad.Read(0,bits,Environment.TickCount64,win.PadOpen);
                                Assert(action!=PadAction.None);
                                win.HandlePad(action);
                                Assert(pad.Read(0,bits,Environment.TickCount64,win.PadOpen)==PadAction.None);
                                pad.Read(0,0,Environment.TickCount64,win.PadOpen);
                            }
                            Send(0x4030);
                            Assert(win.PadOpen && pad.Read(1,4096,Environment.TickCount64,true)==PadAction.None);
                            Send(8); Send(8); Send(256);
                            int fixedCap=Displays.ForWindow(game.MainWindowHandle).Maximum-5;
                            await Task.Delay(250);
                            Assert(win.Hud.CapValue.Text==$"{fixedCap} FPS");
                            Capture("pad-controls",win.Hud);
                            Send(4096);
                            await WaitFor(()=>!win.PadOpen && !win.Watching && win.Plot.Target==fixedCap &&
                                win.Hud.IsVisible && win.Hud.Frames>35 && !win.Hud.Rate.Text.Contains('—'),"Pad fixed limit");
                            Send(0x4030); Send(256); Send(8192);
                            Assert(!win.PadOpen && win.Plot.Target==fixedCap && win.Hud.Height==Overlay.CompactHeight);
                            Send(0x4030); Send(8); Send(4096);
                            await WaitFor(()=>win.Watching && win.Idle && win.Hud.Frames>10,"Pad limit off");
                        }
                        finally { activeWindow=0; game.StandardInput.Close(); await game.WaitForExitAsync(); await drain; }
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
                        var demoGames=history!.Read().Where(g=>g.Name=="Assetto Corsa").ToList();
                        if(demoGames.Count>0) {
                            win.Home.LoadGames(demoGames,history.Bytes);
                            await Task.Delay(150);
                            Capture("library-docs");
                            Click(win.FixedMode);
                            Assert(win.Notice.Text.StartsWith("Fijo"));
                            Click(win.AutoMode);
                            Assert(win.Notice.Text.StartsWith("Auto"));
                            Click(win.Home.Sessions);
                            await Task.Delay(120);
                            Assert(opened!.IsOpen && opened.Items.Count==demoGames[0].Runs.Count);
                            Capture("history-choices",opened);
                            ((MenuItem)opened.Items[^1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                            opened.IsOpen=false;
                            Assert(win.Home.SelectedRun==demoGames[0].Runs[^1]);
                        }
                        Click(win.MeterOptions);
                        await Task.Delay(180);
                        var menu=opened ?? throw new Exception("Library menu did not open");
                        var help=menu.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"Cómo funciona"));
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
                        if(pixel[3]!=255 || pixel.Take(3).Max()>24)
                            throw new Exception("Library menu has a light or transparent icon gutter");
                        Console.WriteLine("Dark menu, highlight and scrolling passed.");
                        if(win.Home.Selected!=null) { Click(win.FixedMode); win.Target.Text="57"; }
                        Click(win.HideButton);
                        Assert(!win.IsVisible);
                        var tray=win.OpenTrayMenu();
                        await Task.Delay(150);
                        Assert(tray.IsOpen && !win.IsVisible);
                        Capture("tray",tray);
                        ((MenuItem)tray.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        Assert(!tray.IsOpen && win.Home.IsVisible);
                        if(win.Home.Selected!=null) Assert(win.Target.Text=="57" && win.Target.ToolTip?.ToString()=="FPS objetivo");
                        var dialog=new Prompt(win,"Remove game");
                        dialog.ContentRendered+=(_,_)=>{ CheckOpaque(dialog,Capture("confirm",dialog)); dialog.Close(); };
                        Assert(!dialog.ShowMessage("Remove this game and its session summaries?","Remove"));
                        var picker=new FilePicker(AppContext.BaseDirectory){Owner=win};
                        picker.ContentRendered+=async (_,_)=>{
                            for(int i=0;i<30 && picker.Entries.Items.Count==0;i++) await Task.Delay(60);
                            picker.Filter.Text="FrameAtTime.Probe";
                            await Task.Delay(100);
                            CheckOpaque(picker,Capture("picker",picker));
                            if(picker.Entries.Items.Count==1) {picker.Entries.SelectedIndex=0;Click(picker.Accept);}
                            else picker.Close();
                        };
                        Assert(picker.ShowDialog()==true && picker.SelectedFile==testGame);
                        win.WindowState=WindowState.Minimized;
                        await Task.Delay(220);
                        Assert(!win.IsVisible && win.Idle);
                        win.Restore(true);
                        await Task.Delay(200);
                        Assert(win.Home.IsVisible && !win.ReturnHome.IsVisible && Equals(win.ApplyButton.Content,"Aplicar"));
                        Assert(Math.Abs(win.ActualWidth-488)<2 && Math.Abs(win.ActualHeight-338)<2);
                        win.Close();
                        await Task.Delay(180);
                        Assert(!win.IsVisible);
                        win.Restore(true);
                        Assert(win.Home.IsVisible);
                        win.Home.LoadGames(new(),0);
                        await Task.Delay(120);
                        CheckOpaque(win,Capture("home-empty"));
                        // The frameless window must remain draggable, resizable and clickable.
                        nint Hit(double x,double y)
                        {
                            var p=win.PointToScreen(new Point(x,y));
                            var position=((int)p.X&0xffff) | ((int)p.Y<<16);
                            return SendMessageW(new WindowInteropHelper(win).Handle,0x84,0,position); // WM_NCHITTEST
                        }
                        Assert(Hit(180,20)==2 && Hit(2,100)==10 && Hit(win.ActualWidth-25,22)==1);
                        Assert(!win.ApplyButton.IsEnabled && win.Home.GetStarted.IsVisible && !win.GamePicker.IsVisible);
                        Console.WriteLine("Home, game picker, tray close and restore passed.");
                        result=0;
                        return;
                    }
                    if (auto)
                    {
                        win.CreateTray();
                        string path = Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Probe.exe");
                        win.ArmAuto(path);
                        Assert(win.ApplyButton.IsEnabled && Equals(win.ApplyButton.Content,"Cancelar"));
                        Click(win.ApplyButton);
                        Assert(win.Idle && win.Home.IsVisible && Equals(win.ApplyButton.Content,"Aplicar"));
                        Assert(win.Home.Selected?.Path==path);
                        win.Target.Text="90";
                        Click(win.AutoMode);
                        Click(win.ApplyButton);
                        Assert(win.ApplyButton.IsEnabled && Equals(win.ApplyButton.Content,"Cancelar"));
                        await Task.Delay(300);
                        Capture("auto-wait");
                        using var source = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path,dx12?"--source12 90":"--source 90") {
                            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true })!;
                        var drain=source.StandardOutput.ReadToEndAsync();
                        string measurements;
                        try
                        {
                            for(int i=0;i<60 && win.Hud.Frames<60;i++) await Task.Delay(100);
                            Console.WriteLine(win.Stats.ToolTip);
                            Assert(win.Hud.IsVisible && win.Hud.Frames>=60 && win.StateLabel.Text.StartsWith("Auto"));
                            async Task Watch(int seconds)
                            {
                                for(int i=0;i<seconds;i++) {
                                    await Task.Delay(1000);
                                    Assert(win.Hud.IsVisible);
                                    Console.WriteLine($"{win.Status.Text}  {win.Stats.Text}  {win.Hud.Rate.Text}");
                                }
                            }
                            await Watch(2);
                            win.ToTray();
                            source.StandardInput.WriteLine(80);
                            await Watch(6);
                            Assert(!win.IsVisible);
                            win.Restore(false);
                            Capture("auto-low");
                            Capture("auto-low-overlay",win.Hud);
                            Assert(win.Target.Text=="90" && !win.Hud.Rate.Text.Contains('—') && win.Hud.DataSource.Text.StartsWith("Juego") && win.Stats.Text.Contains("FPS"));
                            Assert(win.Plot.Target==80 && win.Plot.Mean is >12 and <13 && win.Plot.Limiting);
                            source.StandardInput.WriteLine(90);
                            await Watch(8);
                            Capture("auto-high");
                            Capture("auto-high-overlay",win.Hud);
                            Assert(win.Plot.Target==90 && win.Plot.Mean is >10.7 and <11.5);
                            Assert(win.ApplyButton.IsEnabled && Equals(win.ApplyButton.Content,"Detener") && win.ActualWidth==488 && win.ActualHeight==338);
                            Click(win.ReturnHome);
                            await Task.Delay(150);
                            Assert(win.Home.IsVisible && !win.Meter.IsVisible && win.Hud.IsVisible);
                            Click(win.ReturnHome);
                            Assert(win.Meter.IsVisible && win.Plot.Target==90);
                            Click(win.HudButton);
                            Assert(!win.Hud.IsVisible);
                            Click(win.HudButton);
                            Assert(win.Hud.IsVisible);
                            Click(win.FixedMode);
                            Assert(Equals(win.ApplyButton.Content,"Aplicar") && win.StateLabel.Text.StartsWith("Auto"));
                            win.Target.Text="30";
                            await Task.Delay(100);
                            Assert(win.Plot.Target==90 && win.ApplyButton.IsEnabled && win.Notice.Text.Contains("confirmar"));
                            Capture("edit-limit");
                            Click(win.ApplyButton);
                            await Watch(2);
                            Capture("fixed-limit");
                            Assert(win.ApplyButton.IsEnabled && win.StateLabel.Text.Contains("Fijo") && Equals(win.ApplyButton.Content,"Detener") && win.Plot.Target==30 && win.Plot.Mean is >31 and <35);
                            Click(win.AutoMode);
                            Assert(win.Target.Text=="90");
                            Click(win.ApplyButton);
                            await Watch(1);
                            Assert(win.StateLabel.Text.StartsWith("Auto") && win.Plot.Target==90);
                            // Four 8 ms frames and one 14.29 ms frame average
                            // 108 FPS, but 90 would miss one deadline in five.
                            source.StandardInput.WriteLine("125 70");
                            await Watch(4);
                            Assert(win.Plot.Target==70 && win.Plot.Mean is >14 and <14.6);
                        }
                        finally
                        {
                            source.StandardInput.Close();
                            await source.WaitForExitAsync();
                            measurements=await drain;
                        }
                        var intervals=measurements.Split('\n').Where(row=>row.StartsWith("125,"))
                            .TakeLast(100).Select(row=>double.Parse(row.Split(',')[2],System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                        Assert(intervals.Length==100 && intervals.Average() is >14 and <14.6);
                        double error95=intervals.Select(ms=>Math.Abs(ms-1000d/70)).Order().ElementAt(94);
                        Console.WriteLine($"Uneven scene, last 100 Present intervals averaged {intervals.Average():F3} ms, p95 absolute error {error95:F3} ms.");
                        Assert(error95<.5);
                        await Task.Delay(800);
                        Assert(!win.Hud.IsVisible && !win.Plot.Limiting && !win.Hud.Plot.Limiting && Equals(win.ApplyButton.Content,"Aplicar"));
                        var runs=history!.Read().Single().Runs;
                        Assert(runs.Any(r=>r.Decisions.Contains(80)) && runs.Any(r=>r.Mode=="Paced"));
                        win.Home.SelectRun(runs.First(r=>r.Decisions.Contains(80)));
                        await Task.Delay(200);
                        Capture("auto-library");
                        result=0;
                        return;
                    }
                    if (output)
                    {
                        string path = Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Probe.exe");
                        using(var plain=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path,dx12?"--plain12 90 4":"--plain 90 4") {
                            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true })!)
                        {
                            var plainLog=plain.StandardOutput.ReadToEndAsync();
                            await Task.Delay(700);
                            try { using var absent=new PresentStream(plain.Id,plain.MainWindowHandle); throw new Exception("Unexpected session before Apply"); }
                            catch(FileNotFoundException) {}
                            win.StartOutput(path,plain.Id,60);
                            await Task.Delay(1400);
                            Assert(win.Plot.Limiting && win.Hud.Plot.Limiting && win.Plot.Mean is >15 and <18);
                            Click(win.MeterOptions);
                            await Task.Delay(100);
                            var low=opened!.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"Baja latencia"));
                            Assert(low.IsCheckable && !low.IsChecked);
                            opened.IsOpen=false;
                            low.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                            await Task.Delay(350);
                            Assert(win.Stats.ToolTip?.ToString()?.Contains("Espera tras Present")==true);
                            low.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                            Assert(win.Stats.ToolTip?.ToString()?.Contains("Espera tras Present")==false);
                            Click(win.ApplyButton);
                            Assert(win.Idle && !win.Plot.Limiting && !win.Hud.Plot.Limiting);
                            await plain.WaitForExitAsync();
                            await plainLog;
                        }
                        using var source = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path,dx12?"--source12 120 19":"--source 120 19") {
                            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true })!;
                        var drain = source.StandardOutput.ReadToEndAsync();
                        await Task.Delay(800);
                        win.StartOutput(path,source.Id,60);
                        bool rejected = false;
                        try { win.StartOutput(path,source.Id,60); }
                        catch (IOException ex) when (ex.Message.StartsWith("Another session")) { rejected = true; }
                        Assert(rejected);
                        Console.WriteLine(win.Stats.ToolTip);
                        await Task.Delay(4200);
                        Assert(win.Hud.IsVisible && win.Hud.Frames > 100 && win.Plot.Mean is > 15 and < 18);
                        Assert(win.Hud.Plot.Limiting && win.Plot.Limiting && win.Hud.Plot.Highlighted);
                        win.Plot.Fault();
                        Assert(win.Plot.Highlighted && !win.Plot.Stable);
                        Capture("output60",win.Hud);
                        Assert(win.Stats.Text.Contains("ms") && win.Hud.DataSource.Text.Contains("Juego"));
                        Capture("session60");
                        Console.WriteLine(win.Stats.Text+" "+win.Hud.Detail.Text);
                        win.Target.Text = "30";
                        Click(win.ApplyButton);
                        await Task.Delay(4700);
                        Assert(win.Hud.IsVisible && win.Plot.Mean is > 31 and < 35);
                        Capture("output30",win.Hud);
                        Capture("session30");
                        Console.WriteLine(win.Stats.Text+" "+win.Hud.Detail.Text);
                        win.Target.Text = "40";
                        Click(win.ApplyButton);
                        await Task.Delay(4800);
                        Assert(win.Hud.IsVisible && win.Plot.Mean is > 24 and < 26);
                        Capture("output40",win.Hud);
                        Capture("session40");
                        Console.WriteLine(win.Stats.Text+" "+win.Hud.Detail.Text);
                        if(dx12)
                        {
                            Click(win.ApplyButton);
                            Assert(win.Idle && !win.Hud.Plot.Limiting && !win.Plot.Limiting);
                        }
                        await source.WaitForExitAsync();
                        // The renderer timestamps its own calls, separately from the shared HUD samples.
                        var observations=(await drain).Split('\n',StringSplitOptions.RemoveEmptyEntries)
                            .Skip(1).Select(row=>row.Split(',')).Select(row=>(
                                time:double.Parse(row[1],System.Globalization.CultureInfo.InvariantCulture),
                                interval:double.Parse(row[2],System.Globalization.CultureInfo.InvariantCulture))).ToArray();
                        void VerifyPresent(int start,int end,int target)
                        {
                            var rows=observations.Where(v=>v.time>=start && v.time<end).ToArray();
                            double fps=1000/rows.Average(v=>v.interval);
                            var p99=rows.Select(v=>v.interval).Order().ElementAt((int)Math.Ceiling(rows.Length*.99)-1);
                            double ideal=1000.0/target;
                            var errors=rows.Select(v=>Math.Abs(v.interval-ideal)).Order().ToArray();
                            double p99Error=errors[(int)Math.Ceiling(rows.Length*.99)-1];
                            Console.WriteLine($"D3D{(dx12?12:11)} {start}-{end}s: {rows.Length} Present calls, {fps:F3} FPS, p99 {p99:F3} ms, absolute error p99 {p99Error:F3} ms, worst {errors[^1]:F3} ms");
                            Assert(Math.Abs(fps-target)<1.25 && Math.Abs(rows.Length-(end-start)*target)<=2);
                            if(target!=120) Assert(p99Error<=.25);
                        }
                        VerifyPresent(2,4,60);
                        VerifyPresent(7,9,30);
                        VerifyPresent(12,14,40);
                        if(dx12) VerifyPresent(16,18,120);
                        await Task.Delay(1000);
                        Assert(win.Idle && win.Home.IsVisible && !win.Hud.IsVisible);
                        if(!dx12) Assert(win.Notice.Text.Contains("detenida"));
                        Console.WriteLine("Live output, duplicate session guard and shutdown passed.");
                        result = 0;
                        return;
                    }
                    async Task CheckMenu(string name,params string[] expected)
                    {
                        Click(win.MeterOptions);
                        await Task.Delay(160);
                        var menu=opened ?? throw new Exception("Settings menu unavailable");
                        var items=menu.Items.OfType<MenuItem>().ToArray();
                        Assert(menu.IsOpen && menu.Items[0] is MenuItem && menu.Items[^1] is MenuItem);
                        Assert(items.Select(x=>x.Header.ToString()).SequenceEqual(expected));
                        Assert(items.All(x=>string.IsNullOrEmpty(x.InputGestureText)));
                        Capture(name,menu);
                        menu.IsOpen=false;
                        await Task.Delay(120);
                    }
                    Assert(win.Home.IsVisible && win.Idle);
                    await CheckMenu("empty-menu","Baja latencia","Ritmo de presentación","Cómo funciona");
                    async Task PickSetting(string name)
                    {
                        Click(win.MeterOptions);
                        await Task.Delay(120);
                        var choice=opened!.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,name));
                        opened.IsOpen=false;
                        choice.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        await Task.Delay(120);
                    }
                    await PickSetting("Baja latencia");
                    await CheckMenu("latency-enabled","Baja latencia","Avanzado…","Ritmo de presentación","Cómo funciona");
                    await PickSetting("Avanzado…");
                    var features=opened!.Items.OfType<MenuItem>().Where(i=>i.IsCheckable).ToArray();
                    Assert(features.Length==4 && features.All(i=>i.IsChecked));
                    Capture("latency-advanced",opened);
                    features[2].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    opened.IsOpen=false;
                    await PickSetting("Baja latencia");
                    await PickSetting("Baja latencia");
                    await PickSetting("Avanzado…");
                    Assert(opened!.Items.OfType<MenuItem>().Single(i=>i.IsCheckable && !i.IsChecked).Header.Equals(features[2].Header));
                    opened.IsOpen=false;
                    await PickSetting("Baja latencia");
                    win.Home.LoadGames(new(){new SavedGame(testGame,"Probe",new())},0);
                    await CheckMenu("game-menu","Quitar juego…","Baja latencia","Ritmo de presentación","Cómo funciona");
                    Assert(win.ApplyButton.IsEnabled && Equals(win.ApplyButton.Content,"Aplicar"));
                    CheckOpaque(win,Capture("game-ready"));
                    Click(win.Pin);
                    Assert(win.Topmost);
                    using var probe = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(testGame,"--source 120") {
                        UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true })!;
                    var log=probe.StandardOutput.ReadToEndAsync();
                    try
                    {
                        for(int i=0;i<50 && probe.MainWindowHandle==0;i++) { await Task.Delay(100); probe.Refresh(); }
                        int start=Math.Min(120,Displays.ForWindow(probe.MainWindowHandle).Maximum);
                        Click(win.FixedMode);
                        win.Target.Text=start.ToString();
                        Click(win.ApplyButton);
                        Assert(win.ApplyButton.IsEnabled && Equals(win.ApplyButton.Content,"Detener"));
                        await Task.Delay(2400);
                        Assert(win.Plot.Mean is double mean && Math.Abs(mean-1000d/start)<1);
                        Assert(win.Hud.IsVisible && win.Hud.Frames>30);
                        await CheckMenu("live-menu","Mostrar HUD al abrir un juego","Baja latencia","Ritmo de presentación","Comparar HUD y latencia · 30 s","Cómo funciona");
                        Assert(win.Stats.ToolTip?.ToString()?.Contains("Present p99")==true);
                        win.Target.Text="25";
                        await PickSetting("Ritmo de presentación");
                        var refresh=opened!.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"Refresco fijo"));
                        opened.IsOpen=false;
                        refresh.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                        await Task.Delay(550);
                        Assert(win.Target.Text=="25" && win.Plot.Limiting && win.Plot.Mean is double aligned && Math.Abs(aligned-1000d/start)<1);
                        win.Target.Text=start.ToString();
                        if(shared) Assert(!win.HasShortcut && win.Hud.Shortcut.Text=="HUD");
                        else Assert(win.HasShortcut);
                        CheckGlass(win.Hud,"hud",Capture("overlay",win.Hud));
                        int previous = win.Hud.Frames;
                        var hwnd = new WindowInteropHelper(win).Handle;
                        Assert(PostMessageW(hwnd,0x312,0x4641,0));
                        await Task.Delay(350);
                        Assert(!win.Hud.IsVisible && win.Hud.Frames > previous);
                        Assert(PostMessageW(hwnd,0x312,0x4641,0));
                        await Task.Delay(120);
                        Assert(win.Hud.IsVisible);
                        Click(win.AutoMode);
                        Assert(Equals(win.ApplyButton.Content,"Aplicar"));
                        var escape = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                            PresentationSource.FromVisual(win)!,Environment.TickCount,System.Windows.Input.Key.Escape)
                            { RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent };
                        win.AutoMode.RaiseEvent(escape);
                        Assert(escape.Handled && Equals(win.ApplyButton.Content,"Detener") && win.Target.Text==start.ToString());
                        win.Target.Text = "0";
                        Assert(Equals(win.ApplyButton.Content,"Aplicar"));
                        Click(win.ApplyButton);
                        Assert(win.Notice.Text.StartsWith("Elegí"));
                        int next=start>=90?60:30;
                        win.Target.Text = next.ToString();
                        Click(win.ApplyButton);
                        await Task.Delay(1600);
                        Assert(win.Plot.Mean is double changed && Math.Abs(changed-1000d/next)<1);
                        Assert(Equals(win.ApplyButton.Content,"Detener"));
                        CheckOpaque(win,Capture("live"));
                        Capture("overlay-change",win.Hud);
                        Click(win.ApplyButton);
                        Assert(win.Idle && win.Home.IsVisible && !win.Hud.IsVisible && Equals(win.ApplyButton.Content,"Aplicar"));
                        Console.WriteLine($"WPF menus, HUD and live D3D11 change from {start} to {next} FPS passed.");
                    }
                    finally { probe.StandardInput.Close(); await probe.WaitForExitAsync(); await log; }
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
