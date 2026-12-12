using FrameAtTime;

if (args is ["ui"]) return UiTest.Run();
if (args.Length == 0)
{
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
