using FrameAtTime;

if (args is ["auto-global"]) return UiTest.Run(global:true,simulateFocus:true);
if (args is ["games-sim"]) return UiTest.Run(games:true,simulateFocus:true);
if (args is ["games"]) return UiTest.Run(games:true);
if (args is ["home"]) return UiTest.Run(home:true);
if (args is ["update",var folder,var version]) return await UpdateTest.Run(folder,version);
if (args is ["ui"]) return UiTest.Run();
if (args is ["ui-shared"]) return UiTest.Run(shared:true);
if (args is ["output"]) return UiTest.Run(output:true);
if (args is ["output12"]) return UiTest.Run(output:true,dx12:true);
if (args is ["auto"]) return UiTest.Run(auto:true);
if (args is ["timing"]) return TimingTest.Bench(false);
if (args is ["timing12"]) return TimingTest.Bench(true);
if (args is ["hud-compare"]) return UiTest.Run(compare:true);
if (args is ["auto12"]) return UiTest.Run(auto:true,dx12:true);
if (args is ["input"]) return TimingTest.Input(false);
if (args is ["input12"]) return TimingTest.Input(true);
if (args is ["inject"]) return InjectTest.Run(dx12:false);
if (args is ["inject12"]) return InjectTest.Run(dx12:true);
if (args is ["game",var gamePid,var phaseSeconds]) return InjectTest.Game(int.Parse(gamePid),int.Parse(phaseSeconds));
if (args is ["panel",var seconds,var fps])
    return UiTest.Panel(int.Parse(seconds),int.Parse(fps));
if (args is ["panel",var duration,var startRate,var changeAt,var endRate])
    return UiTest.Panel(int.Parse(duration),int.Parse(startRate),int.Parse(changeAt),int.Parse(endRate));
if (args is ["displays"])
{
    foreach (var d in Displays.Read()) Console.WriteLine(d);
    return 0;
}
if (args.Length == 0)
{
    GlobalAutoTest.Policy();
    UpdateTest.Policy();
    InjectTest.CheckBuild();
    TimingTest.Check();
    HistoryTest.Run();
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
    return 0;
}
Console.Error.WriteLine("Unknown test command.");
return 2;
