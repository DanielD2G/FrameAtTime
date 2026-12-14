using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using FrameAtTime;

// Needs a GPU. Starts the probe without integration, injects Frame At Time's DLL,
// paces 60 → 30 → 40 → off and checks the intervals the game reports.
internal static class InjectTest
{
    internal static void CheckBuild()
    {
        var file=Path.Combine(AppContext.BaseDirectory,Injector.Library);
        if(!File.Exists(file)) return; // A standalone dotnet build has no native payload.
        var expected=typeof(Injector).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a=>a.Key=="PacerSha256").Value;
        using var dll=File.OpenRead(file);
        if(!Convert.ToHexString(SHA256.HashData(dll)).Equals(expected,StringComparison.OrdinalIgnoreCase))
            throw new Exception("Pacer DLL does not match the app metadata");
    }

    internal static int Run(bool dx12)
    {
        var probe = Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Probe.exe");
        using var run = Process.Start(new ProcessStartInfo(probe,(dx12?"--plain12":"--plain")+" 0 40") {
            UseShellExecute=false,RedirectStandardOutput=true })!;
        var drain = run.StandardOutput.ReadToEndAsync();
        try
        {
            nint window = 0;
            for (int i=0; i<100 && window==0; i++) { Thread.Sleep(100); run.Refresh(); window=run.MainWindowHandle; }
            if (window == 0) throw new Exception("Probe window");
            Thread.Sleep(500);
            var free = Measure(window,run.Id,0);
            Console.WriteLine($"Free: {free:F2} ms");
            foreach (var fps in new[]{60,30,40})
            {
                var ms = Measure(window,run.Id,fps);
                Console.WriteLine($"{fps} FPS: {ms:F3} ms");
                if (Math.Abs(ms-1000.0/fps) > 0.25) throw new Exception($"Injected pacing at {fps} FPS");
            }
            var after = Measure(window,run.Id,0);
            Console.WriteLine($"Stopped: {after:F2} ms");
            if (after > 12) throw new Exception("Limit stayed after stopping");
            // A second Attach on the same game must be harmless.
            Injector.Attach(run.Id,window);
            Console.WriteLine("Injected pacing passed.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally
        {
            if (!run.HasExited) run.Kill();
            run.WaitForExit();
            drain.Wait();
        }
    }

    // Acceptance run on a real game: free → 60 → 30 → 40 → stop → 60 → app gone.
    // Prints the QPC of each change so an independent frame capture can be split.
    internal static int Game(int pid,int seconds)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            var window = process.MainWindowHandle;
            var watch = Stopwatch.StartNew();
            Console.WriteLine($"mark,attach,{Stopwatch.GetTimestamp()}");
            var stream = MainWindow.Connect(pid,window);
            Console.WriteLine($"attached,{watch.Elapsed.TotalMilliseconds:F0} ms");
            void Phase(string name,int fps,bool renew)
            {
                Console.WriteLine($"mark,{name},{Stopwatch.GetTimestamp()}");
                if (fps > 0) stream.Set(fps,false);
                var values = new List<double>();
                stream.Read((_,_)=>{});
                var until = Environment.TickCount64+seconds*1000L;
                while (Environment.TickCount64 < until)
                {
                    if (renew && fps > 0) stream.Renew();
                    Thread.Sleep(100);
                    stream.Read((rate,ms)=>values.Add(ms));
                }
                Console.WriteLine(FormattableString.Invariant(
                    $"dll,{name},{values.Count},{(values.Count>0?1000/values.Average():0):F2} fps"));
            }
            Phase("free",0,false);
            Phase("60",60,true);
            Phase("30",30,true);
            Phase("40",40,true);
            stream.Dispose();
            stream = MainWindow.Connect(pid,window);
            Phase("stopped",0,false);
            Phase("again60",60,true);
            // The desktop disappears without writing 0: the heartbeat must expire by itself.
            Phase("appgone",60,false);
            Console.WriteLine($"mark,end,{Stopwatch.GetTimestamp()}");
            Console.WriteLine($"qpcfreq,{Stopwatch.Frequency}");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    static double Measure(nint window,int pid,int fps)
    {
        using var stream = MainWindow.Connect(pid,window);
        if (fps > 0) stream.Set(fps,false,fps==30?Pacing.All:0);
        Thread.Sleep(1000);
        stream.Read((_,_)=>{});
        stream.ReadTimings(_=>{});
        var values = new List<double>();
        var waits = new List<int>();
        var until = Environment.TickCount64+2000;
        while (Environment.TickCount64 < until)
        {
            if (fps > 0) stream.Renew();
            Thread.Sleep(100);
            stream.Read((rate,ms)=>{ if (rate==fps) values.Add(ms); });
            stream.ReadTimings(cost=>waits.Add(cost.PostWaitUs));
        }
        if (values.Count < 20) throw new Exception($"Few samples at {fps} FPS");
        if(fps==30) {
            if(waits.Count<40 || waits.Average()<10000) throw new Exception("Missing split wait");
            Console.WriteLine($"Mean wait after Present: {waits.Average()/1000:F2} ms");
        } else if(waits.Any(w=>w!=0)) throw new Exception("Split wait remained active");
        return values.Average();
    }
}
