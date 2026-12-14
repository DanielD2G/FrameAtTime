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
if (args is ["auto-capture"]) return UiTest.Run(auto:true,captureOnly:true);
if (args is ["auto"]) return UiTest.Run(auto:true);
if (args is ["panel",var seconds,var fps])
    return UiTest.Panel(int.Parse(seconds),int.Parse(fps));
if (args is ["panel",var duration,var startRate,var changeAt,var endRate])
    return UiTest.Panel(int.Parse(duration),int.Parse(startRate),int.Parse(changeAt),int.Parse(endRate));
if (args is ["replay",var input]) return UiTest.Run(replay:input);
if (args is ["overlay",var selected]) return UiTest.Run(int.Parse(selected));
if (args is ["capture"])
{
    var probe = System.IO.Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Probe.exe");
    using var run = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(probe,"--d3d 60 43") {
        UseShellExecute=false, CreateNoWindow=true,RedirectStandardOutput=true })!;
    var drain = run.StandardOutput.ReadToEndAsync();
    try
    {
        var (stats,csv) = await Capture.Record(run.Id,probe,60);
        Console.WriteLine($"{stats} saved to {csv}");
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
    var gameFps=new GameTelemetry();
    for(int i=0;i<39;++i) if(gameFps.Add(12.5)!=null) throw new Exception("Premature FPS estimate");
    if(gameFps.Add(12.5)!=800 || gameFps.Current!=80 || gameFps.Add(double.NaN)!=null || gameFps.Current!=null)
        throw new Exception("Game rate measurement");
    var paced=new OutputStats();
    for(int i=0;i<40;i++) paced.Read($"80,1,12.5,{(i+1)*125000},0,0,0,0,0,0,0,300,10000000,2,0,23,1,80");
    if(paced.CaptureRate!=80 || paced.AutoInput!=80 || paced.SubmittedFps!=80 || paced.Gaps!=39)
        throw new Exception("Missing display telemetry");
    Console.WriteLine("Gamepad and independent FPS measurements passed.");
    var output = new OutputStats();
    var inputs = new OutputStats();
    inputs.Read("120,0.01,8.33,123,0,1,1,1,1,100,1,300,10000000,2,0,23,1,-1");
    if(inputs.Captured!=1 || inputs.AutoInput!=null) throw new Exception("Fixed output telemetry");
    inputs.Read("120,0.02,8.33,83123,0,1,2,2,2,83100,1,83300,10000000,3,0,23,2,59.955");
    if(inputs.AutoInput!=59.955 || inputs.Captured!=2 || inputs.Samples!=2 ||
        inputs.Read("120,0.03,8.33,166123,0,1,3,3,3,166100,1,166300,10000000,4,0,23,1,NaN")!=null ||
        inputs.Read("120,0.03,8.33,166123,0,1,3,3,3,166100,1,166300,10000000,4,0,23,9,80")!=null)
        throw new Exception("Auto FPS telemetry");
    if(inputs.Read("120,0.03,8.33,166123,0,1,3,3,3,166100,1,166300,10000000,4,0,23,0,3,60")==null ||
        inputs.Captured!=3 || inputs.AutoInput!=60) throw new Exception("Legacy output telemetry");
    if (output.Read("60,0,16.62,123,0,2,101,302,302,1000") != null ||
        output.Read("60,0,16.65,166790,0,2,102,304,304,167667") is not { Fault:false, Shown:>0 } ||
        output.Read("60,0,16.64,166790,1,2,103,306,306,334333") is not { Fault:true } ||
        output.Read("60,0,16.65,789,0,2,104,309,309,584333") is not { Fault:true } ||
        output.Read("60,0,16.65,800,0,2,106,313,313,917667") is not { Shown:null, Fault:true } ||
        output.Read("60,0,16.65,900,0,2,107,315,316,1094333") is not { Shown:null, Fault:true } ||
        output.Reused != 1 || output.Misses != 1 || output.Gaps != 2 ||
        output.Read("30,0,33.3,999,0,4,108,319,319,1327666") != null || output.Gaps != 0)
        throw new Exception("DXGI refresh verification failed");
    var absolute = new OutputStats();
    if (absolute.Read("60,0.10,16.6,100000,0,2,23,30,30,183333,2,183800,10000000,24,100000,110") != null ||
        absolute.Read("60,0.12,16.7,266666,0,2,24,32,32,350000,2,350100,10000000,25,266666,80")
            is not { Fault:false, Shown:>0 } ||
        absolute.Read("60,0.14,16.6,350001,0,2,25,34,34,516667,2,516800,10000000,26,433333,150")
            is not { Fault:true, Shown:>0 } || absolute.UnevenSource != 1 || absolute.SpreadUs != 0 ||
        absolute.Read("60,.16,16.7,516668,0,2,26,36,36,683337,2,683500,10000000,27,516668,90") == null ||
        absolute.SpreadUs != 3e6/System.Diagnostics.Stopwatch.Frequency ||
        absolute.Read("30,.18,16.6,683335,0,4,27,38,38,850004,2,850300,10000000,28,683335,90") != null ||
        absolute.SpreadUs != null)
        throw new Exception("QPC trace parser did not preserve a source timing fault");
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
