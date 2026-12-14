using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using FrameAtTime;

internal static class TimingTest
{
    internal static void Check()
    {
        var display=new Display("test","test",119.88);
        var fixedClock=new Pacing(RefreshMode.Fixed,true,true,true);
        var vrr=new Pacing(RefreshMode.Variable);
        if(vrr.Limit(120,display)!=117 || vrr.Limit(60,display)!=60 ||
           fixedClock.Settings(display)!=(119880<<3|7) || fixedClock.EffectiveHz(60,display)!=59.94 ||
           fixedClock.EffectiveHz(70,display)!=70 || vrr.Settings(display)!=0)
            throw new Exception("Fixed refresh or VRR policy");
        // A running game may have the old, shorter channel open across an upgrade.
        var key=Environment.ProcessId;
        using var old=MemoryMappedFile.CreateNew($@"Local\FrameAtTime_Present1_{key}_1",12304);
        using var access=old.CreateViewAccessor();
        access.Write(0,1);
        using(var stream=new PresentStream(key,1)) {
            stream.Set(60,false,7);
            if(stream.SupportsTiming || access.ReadInt32(4)!=60) throw new Exception("Legacy stream");
            stream.ReadTimings(_=>throw new Exception("Unexpected timing sample"));
        }
        if(access.ReadInt32(4)!=0) throw new Exception("Legacy stop");
        var compare=new HudComparison(24,true,30);
        const string header="ProcessID,SwapChainAddress,msBetweenPresents,Dropped,msBetweenDisplayChange,msInPresentAPI,msUntilDisplayed,msSinceInput,QPCTime";
        compare.Read(header);
        var csv=new PresentCsv(24);
        csv.ReadFrame(header);
        csv.ReadFrame("24,abc,33,0,33,1,4,10,100");
        if(csv.InputToDisplay!=14 || csv.PresentMs!=1 || csv.Timestamp!=100) throw new Exception("Input timings");
        csv.ReadFrame("24,abc,33,0,33,1,4,0,200");
        if(csv.InputToDisplay!=null) throw new Exception("Missing input reported as zero");
        csv.ReadFrame("24,abc,33,1,0,1,4,10,300");
        if(csv.UntilDisplay!=null || csv.InputToDisplay!=null) throw new Exception("Dropped frame");
        int switches=0;
        for(int i=0;i<900;++i) {
            long stamp=1+i*Stopwatch.Frequency/30;
            compare.Read($"24,abc,33,0,33,1,4,0,{stamp}");
            if(compare.Change(stamp) is bool state && state!=(++switches==2))
                throw new Exception("Wrong HUD phase");
        }
        string report=compare.Summary();
        if(switches!=2 || !report.Contains("HUD visible") || !report.Contains("HUD oculto") ||
           !report.Contains("sin datos (0 muestras)")) throw new Exception(report);
        Console.WriteLine("HUD comparison, latency, refresh profiles and legacy channel passed.");
    }

    internal static int Bench(bool dx12)
    {
        foreach(bool queue in new[]{false,true}) {
            var path=Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Probe.exe");
            var mode=(queue?"--queue":"--source")+(dx12?"12":"");
            using var p=Process.Start(new ProcessStartInfo(path,mode+" 0 40") {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true })!;
            var output=p.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
            var errors=p.StandardError.ReadToEndAsync();
            try {
                PresentStream? connected=null;
                for(int i=0;i<80 && !p.HasExited;i++) {
                    Thread.Sleep(50);
                    p.Refresh();
                    if(p.MainWindowHandle==0) continue;
                    try { connected=new PresentStream(p.Id,p.MainWindowHandle); break; }
                    catch(FileNotFoundException) { }
                }
                using var stream=connected??throw new Exception("Missing probe session");
                if(!stream.SupportsTiming) throw new Exception("Missing timing extension");
                var display=Displays.ForWindow(p.MainWindowHandle);
                foreach(var (name,settings) in new (string,Pacing)[] {
                    ("base",new()), ("adaptive",new(Adaptive:true)), ("asm",new(Assembly:true)),
                    ("predict",new(Predict:true)), ("all",new(RefreshMode.Fixed,true,true,true)) }) {
                    int target=settings.Limit(60,display);
                    stream.Set(target,false,settings.Settings(display));
                    Thread.Sleep(400);
                    stream.Read((_,_)=>{});
                    stream.ReadTimings(_=>{});
                    var samples=new List<double>();
                    var costs=new List<PresentCost>();
                    var cpu=p.TotalProcessorTime;
                    var watch=Stopwatch.StartNew();
                    while(watch.ElapsedMilliseconds<3000) {
                        stream.Renew();
                        Thread.Sleep(60);
                        stream.Read((fps,ms)=>{if(fps==target) samples.Add(ms);});
                        stream.ReadTimings(costs.Add);
                    }
                    var used=(p.TotalProcessorTime-cpu).TotalMilliseconds/watch.Elapsed.TotalSeconds;
                    var expected=settings.EffectiveHz(target,display);
                    if(samples.Count<130 || Math.Abs(costs.Count-samples.Count)>4 || Math.Abs(1000/samples.Average()-expected)>2)
                        throw new Exception($"{mode} {name} incomplete samples {samples.Count}/{costs.Count}");
                    var err=samples.Select(ms=>Math.Abs(ms-1000/expected)).Order().ToArray();
                    Console.WriteLine(FormattableString.Invariant(
                        $"{mode} {name} {1000/samples.Average():F3} FPS, error p99 {err[(int)Math.Ceiling(.99*err.Length)-1]:F4} ms, CPU {used:F1} ms/s, guard {costs[^1].GuardUs} us, advances {costs.Count(c=>c.AdvanceUs>0)}"));
                }
                if(p.HasExited) throw new Exception("Early exit");
            } finally {
                if(!p.HasExited) p.Kill();
                p.WaitForExit();
                output.Wait();
                Console.Write(errors.Result);
            }
            if(queue && (!errors.Result.Contains("wait: enabled") || errors.Result.Contains("disabled after")))
                throw new Exception("DXGI waitable swap chain unavailable or timed out");
        }
        return 0;
    }
}
