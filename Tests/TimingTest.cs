using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using FrameAtTime;

internal static class TimingTest
{
    internal static void Check()
    {
        var pacing=new Pacing();
        if(pacing.Settings!=0) throw new Exception("Latency should start disabled");
        pacing.Enabled=true;
        if(pacing.Settings!=(7|1<<23)) throw new Exception("Master switch must enable all four optimizations");
        pacing.Toggle(Pacing.Predict);
        pacing.Enabled=false;
        if(pacing.Settings!=0) throw new Exception("Master switch did not clear all flags");
        pacing.Enabled=true;
        if(pacing.Settings!=(Pacing.All & ~Pacing.Predict)) throw new Exception("Advanced settings lost");
        pacing.Toggle(Pacing.Adaptive);
        pacing.Toggle(Pacing.Assembly);
        pacing.Toggle(Pacing.LowLatencyFlag);
        if(pacing.Enabled || pacing.Settings!=0) throw new Exception("Empty selection should turn off latency");
        pacing.Enabled=true;
        if(pacing.Settings!=Pacing.All) throw new Exception("Next activation should restore defaults");
        // A running game may have the old, shorter channel open across an upgrade.
        var key=Environment.ProcessId;
        using var old=MemoryMappedFile.CreateNew($@"Local\FrameAtTime_Present1_{key}_1",12304);
        using var access=old.CreateViewAccessor();
        access.Write(0,1);
        using(var stream=new PresentStream(key,1)) {
            stream.Set(60,false,pacing.Settings);
            if(stream.SupportsTiming || stream.SupportsLowLatency || access.ReadInt32(4)!=60) throw new Exception("Legacy stream");
            stream.ReadTimings(_=>throw new Exception("Unexpected timing sample"));
        }
        if(access.ReadInt32(4)!=0) throw new Exception("Legacy stop");
        // The first timing extension predates split waits. Keep the supported flags.
        using var prior=MemoryMappedFile.CreateNew($@"Local\FrameAtTime_Present1_{key}_2",20512);
        using var timing=prior.CreateViewAccessor();
        timing.Write(0,1);
        timing.Write(12304,1);
        using(var stream=new PresentStream(key,2)) {
            stream.Set(30,false,pacing.Settings);
            if(!stream.SupportsTiming || stream.SupportsLowLatency || timing.ReadInt32(12308)!=7)
                throw new Exception("Legacy timing extension");
        }
        if(timing.ReadInt32(12308)!=0) throw new Exception("Legacy timing stop");
        Console.WriteLine("Single latency switch, advanced options and legacy stream tests passed.");
    }

    static PresentStream ConnectProbe(Process p)
    {
        for(int i=0;i<80 && !p.HasExited;i++) {
            Thread.Sleep(50);
            p.Refresh();
            if(p.MainWindowHandle==0) continue;
            try { return new PresentStream(p.Id,p.MainWindowHandle); }
            catch(FileNotFoundException) { }
        }
        throw new Exception("Missing probe session");
    }

    // The probe's own QPC timestamps bracket simulated button presses and the
    // actual call to Present. Neither the HUD nor the driver estimates this age.
    internal static int Input(bool dx12)
    {
        var path=Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Probe.exe");
        var mode=dx12?"--input12":"--input";
        using var p=Process.Start(new ProcessStartInfo(path,mode+" 240") {
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardInput=true })!;
        var output=p.StandardOutput.ReadToEndAsync();
        try {
            using var stream=ConnectProbe(p);
            if(!stream.SupportsLowLatency) throw new Exception("Missing low latency support");
            var phases=new List<(string name,long start,long end,double wait)>();
            void Phase(string name,bool low,bool auto=false)
            {
                stream.Set(30,auto,low?Pacing.All:0);
                Thread.Sleep(500);
                stream.ReadTimings(_=>{});
                long start=Stopwatch.GetTimestamp();
                var waits=new List<int>();
                while(Stopwatch.GetElapsedTime(start).TotalSeconds<3) {
                    stream.Renew();
                    Thread.Sleep(100);
                    stream.ReadTimings(c=>waits.Add(c.PostWaitUs));
                }
                if(waits.Count<75 || (low?waits.Average()<15000:waits.Any(w=>w!=0)))
                    throw new Exception($"Unexpected post-Present wait in {name}");
                phases.Add((name,start,Stopwatch.GetTimestamp(),waits.Average()/1000));
            }
            Phase("base",false);
            Phase("low",true);
            Phase("auto",true,true);
            Phase("reset",false);
            p.StandardInput.Close();
            if(!p.WaitForExit(3000) || p.ExitCode!=0) throw new Exception("Probe shutdown failed");
            var rows=output.Result.Split('\n',StringSplitOptions.RemoveEmptyEntries).Skip(1)
                .Select(s=>s.Split(',')).Select(s=>(ms:double.Parse(s[2],CultureInfo.InvariantCulture),
                    polls:int.Parse(s[3]),presses:int.Parse(s[4]),sample:double.Parse(s[5],CultureInfo.InvariantCulture),
                    press:double.Parse(s[6],CultureInfo.InvariantCulture),qpc:long.Parse(s[7]))).ToArray();
            if(rows.Any(r=>r.presses!=(r.polls+12)/13)) throw new Exception("Lost or replayed a short press");
            double baseline=0;
            foreach(var (name,start,end,wait) in phases) {
                var frames=rows.Where(r=>r.qpc>=start && r.qpc<end).ToArray();
                if(frames.Length<75) throw new Exception($"Too few frames in {name}");
                double fps=1000/frames.Average(r=>r.ms);
                double hz=(frames[^1].polls-frames[0].polls)/Stopwatch.GetElapsedTime(frames[0].qpc,frames[^1].qpc).TotalSeconds;
                var presses=frames.Where(r=>r.press>0).Select(r=>r.press).ToArray();
                double age=presses.Average();
                Console.WriteLine(FormattableString.Invariant(
                    $"{mode} {name}: {fps:F3} FPS, {hz:F1} polls/s, post-wait {wait:F2} ms, mean sample age {frames.Average(r=>r.sample):F2} ms, mean press to Present {age:F2} ms ({presses.Length} presses)"));
                if(name=="base") baseline=age;
                if(Math.Abs(fps-30)>0.5 || Math.Abs(hz-240)>10 || presses.Length<45 ||
                    (name=="reset"?Math.Abs(age-baseline)>6:name!="base" && age>baseline-12))
                    throw new Exception($"Unexpected input timing in {name}");
            }
            return 0;
        } finally {
            if(!p.HasExited) p.Kill();
            p.WaitForExit();
        }
    }
}
