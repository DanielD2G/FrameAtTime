using FrameAtTime;

if (args is ["games-sim"]) return UiTest.Run(games:true,simulateFocus:true);
if (args is ["games"]) return UiTest.Run(games:true);
if (args is ["home"]) return UiTest.Run(home:true);
if (args is ["history-import",var game,var hz,.. var files]) return HistoryTest.Import(game,hz,files);
if (args is ["update",var folder,var version]) return await UpdateTest.Run(folder,version);
if (args is ["session",var csvPath,var rateText,var startText,var endText])
    return OfflineSession.Run(csvPath,int.Parse(rateText),int.Parse(startText),int.Parse(endText));
if (args is ["ui"]) return UiTest.Run();
if (args is ["ui-shared"]) return UiTest.Run(shared:true);
if (args is ["output"]) return UiTest.Run(output:true);
if (args is ["output12"]) return UiTest.Run(output:true,dx12:true);
if (args is ["auto"]) return UiTest.Run(auto:true);
if (args is ["timing"]) return TimingTest.Bench(false);
if (args is ["timing12"]) return TimingTest.Bench(true);
if (args is ["hud-compare"]) return UiTest.Run(compare:true);
if (args is ["inject"]) return InjectTest.Run(dx12:false);
if (args is ["inject12"]) return InjectTest.Run(dx12:true);
if (args is ["game",var gamePid,var phaseSeconds]) return InjectTest.Game(int.Parse(gamePid),int.Parse(phaseSeconds));
if (args is ["panel",var seconds,var fps])
    return UiTest.Panel(int.Parse(seconds),int.Parse(fps));
if (args is ["panel",var duration,var startRate,var changeAt,var endRate])
    return UiTest.Panel(int.Parse(duration),int.Parse(startRate),int.Parse(changeAt),int.Parse(endRate));
if (args is ["replay",var input]) return UiTest.Run(replay:input);
if (args is ["overlay",var selected]) return UiTest.Run(int.Parse(selected));
if (args is ["measure",var processId] && int.TryParse(processId,out int gameId))
{
    try
    {
        using var trace=new LiveTrace(gameId,true);
        var parser=new PresentCsv(gameId);
        var samples=new CaptureSamples();
        var intervals=new List<double>();
        void Read(string line)
        {
            if(parser.ReadFrame(line) is not { } frame) return;
            intervals.Add(frame.Presented);
            samples.Add(frame);
        }
        while(!trace.Done) {trace.Read(Read); await Task.Delay(80);}
        trace.Read(Read);
        if(intervals.Count==0) {Console.WriteLine("No Present events.");return 1;}
        Console.WriteLine($"Process {gameId}, {intervals.Count} intervals, {1000/intervals.Average():F3} FPS, p99 {intervals.Order().ElementAt((int)Math.Ceiling(intervals.Count*.99)-1):F3} ms");
        var result=samples.Result(0);
        Console.WriteLine($"Display {result.DisplayedFps:F3} FPS, {result.Drops} dropped");
        return 0;
    }
    catch(Exception ex) {Console.Error.WriteLine(ex.Message);return 1;}
}
if (args is ["capture"])
{
    var probe = System.IO.Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Probe.exe");
    using var run = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(probe,"--d3d 60 43") {
        UseShellExecute=false, CreateNoWindow=true,RedirectStandardOutput=true })!;
    var drain = run.StandardOutput.ReadToEndAsync();
    try
    {
        using var trace=new LiveTrace(run.Id,true);
        var samples=new CaptureSamples();
        var parser=new PresentCsv(run.Id);
        void Read(string line) { if(parser.ReadFrame(line) is { } frame) samples.Add(frame); }
        while(!trace.Done) {trace.Read(Read); await Task.Delay(80);}
        trace.Read(Read);
        var stats=samples.Result(60);
        Console.WriteLine(stats);
        return stats.Presents > 1200 && stats.PresentedFps is > 58 and < 62 ? 0 : 1;
    }
    finally { await run.WaitForExitAsync(); await drain; }
}
if (args is ["analyze",var path,var pid,var target])
{
    var measured = CaptureResult.Analyze(System.IO.File.ReadLines(path),int.Parse(pid),int.Parse(target));
    Console.WriteLine($"{measured} displayed={measured.DisplayedFps:F4}");
    return 0;
}
if (args is ["displays"])
{
    foreach (var d in Displays.Read()) Console.WriteLine(d);
    return 0;
}
if (args.Length == 0)
{
    UpdateTest.Policy();
    TimingTest.Check();
    HistoryTest.Run();
    var oldSync = System.Text.Json.JsonSerializer.Deserialize<Profiles.SyncBackup>(
        """{"Original":{"Vsync":null,"Vrr":1},"Previous":{"Vsync":3,"Vrr":4},"Last":{"Vsync":2,"Vrr":4},"Divisor":2,"Target":60}""")!;
    if (!oldSync.Matches(new(2,4),false) || !oldSync.Matches(new(3,4),true) ||
        oldSync.Matches(new(null,1),false) || !oldSync.Matches(new(null,1),true) ||
        oldSync.Matches(new(2,1),true)) throw new Exception("Previous driver backup compatibility");
    var pad=new PadInput();
    if(pad.Read(0,0x30,0,false)!=PadAction.None || pad.Read(0,0x4030,10,false)!=PadAction.Toggle ||
        pad.Read(0,0x4030,20,true)!=PadAction.None || pad.Read(1,4096,22,true)!=PadAction.None ||
        pad.Read(0,256,40,true)!=PadAction.Less || pad.Read(0,256,260,true)!=PadAction.None ||
        pad.Read(0,256,450,true)!=PadAction.Less || pad.Read(0,4096,500,true)!=PadAction.Apply ||
        pad.Read(0,8192,600,true)!=PadAction.Cancel) throw new Exception("Controller gesture");
    var stability = new Stability();
    void Feed(int fps,int count,double value) { for (int i=0;i<count;i++) stability.Observe(fps,value); }
    Feed(0,200,16.667);
    if (stability.Stable) throw new Exception("Unknown target must be gray");
    stability.Reset();
    Feed(60,29,16.667);
    if (stability.Stable) throw new Exception("Insufficient data");
    Feed(60,1,16.667);
    if (!stability.Stable) throw new Exception("Stable timing");
    Feed(60,1,17);
    Feed(60,179,16.667);
    if (stability.Stable) throw new Exception("Visible spike must be gray");
    Feed(60,1,16.667);
    if (!stability.Stable) throw new Exception("Spike expired");
    stability.Fault();
    if (stability.Stable) throw new Exception("Gap or drop must be gray");
    stability.Reset();
    Feed(144,40,7.06);
    if (stability.Stable) throw new Exception("Relative error");
    Console.WriteLine("Gray/green timing transitions passed.");
    var panel = new Display("test","LG",120);
    if (panel.Divisor(60)!=2 || panel.Divisor(30)!=4 || panel.Divisor(40)!=3 || panel.Divisor(120)!=1
        || panel.Divisor(59)!=0 || panel.Divisor(117)!=0 || panel.Divisor(0)!=0 ||
        (panel with { Hertz = 119.88 }).Divisor(60)!=2) throw new Exception("Invalid sync divisor");
    var flip = new PanelFlip(uint.MaxValue,1000,2);
    if ((flip with { Token=0, Timestamp=1010 }).Since(flip) == null ||
        (flip with { Token=1, Timestamp=1010 }).Since(flip) != null ||
        (flip with { Token=0 }).Since(flip) != null) throw new Exception("Invalid flip interval");
    if ((panel with { Hertz=119.88 }).Maximum!=120 || !panel.Supports(117) ||
        panel.Supports(121) || panel.Supports(19)) throw new Exception("Display limits");
    if (!string.Equals(ExecutablePath.ForPid(Environment.ProcessId),Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))
        throw new Exception("Executable path");
    var legacy = new PresentCsv(8);
    legacy.ReadFrame("ProcessID,SwapChainAddress,msBetweenPresents,Dropped,msBetweenDisplayChange");
    if (legacy.ReadFrame("8,abc,8.55,1,0") != (8.55,null,true) ||
        legacy.ReadFrame("8,abc,8.4,0,16.66") != (8.4,16.66,false)) throw new Exception("Display CSV parser");
    var result = CaptureResult.Analyze(["ProcessID,SwapChainAddress,msBetweenPresents,Dropped,msBetweenDisplayChange",
        "9,A,8,0,8","8,B,10,0,15","8,B,10,1,0","8,B,10,0,15"],8,100);
    if (result is not { Drops:1, Presents:3, PresentedFps:100, ErrorP99:5 } || result.Displayed.Length != 2)
        throw new Exception("Display capture analysis");
    var reader = new PresentCsv(8);
    string[] lines = ["Application,ProcessID,SwapChainAddress,MsBetweenPresents",
        "test,1,123,8.3","test,8,888,NaN","test,8,123,8.3","test,8,888,4.2","test,8,123,8.4"];
    if (!lines.Select(reader.Read).SequenceEqual(new double?[]{null,null,null,8.3,null,8.4}))
        throw new Exception("CSV parser");
    Console.WriteLine("PresentMon CSV tests passed.");
}
const string exe = "FrameAtTime.Probe.exe";
static void Show(Nvidia p) => Console.WriteLine($"{p.Name} apps={p.Apps} settings={p.Settings} override={p.Override} effective={p.Effective} owned={Profiles.Managed(p)}");
foreach (string arg in args)
{
    using var p = new Nvidia(exe);
    Show(p);
    if (arg == "read") continue;
    if (p.Exists && (!Profiles.Managed(p) || p.Apps != 1 || p.Name != "Frame At Time - " + exe.ToLowerInvariant()))
        throw new Exception("Not an isolated test profile.");
    Profiles.Change(exe, int.Parse(arg), p.Name, p.Apps);
    using var after = new Nvidia(exe);
    Show(after);
}
return 0;
