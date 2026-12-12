using FrameAtTime;

if (args is ["ui"]) return UiTest.Run();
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
    foreach (var d in Displays.Read()) Console.WriteLine($"{d} cap={d.Cap} VRR={d.Vrr}");
    return 0;
}
if (args.Length == 0)
{
    if (new Display("test","TV",119.88,null).Cap != 117 ||
        new Display("test","TV",0,null).Cap != null ||
        new VrrState(18).Description == "VRR active" || new VrrState(23).Description != "VRR active")
        throw new Exception("Display properties");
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
