using System.IO;
using FrameAtTime;

static class HistoryTest
{
    public static void Run()
    {
        var temp=Directory.CreateTempSubdirectory("GameHistory-");
        try
        {
            var path=Path.Combine(temp.FullName,"Racer.exe");
            var history=new GameHistory(Path.Combine(temp.FullName,"history.json"));
            var run=new RunSummary(path,"Measured",120);
            for(int i=0;i<90000;i++) run.Add(new Sample(0,1000d/45,1000d/45));
            var r=run.Snapshot()!;
            if(r.Fps!=45 || r.P99!=22.25 || r.Trend.Length>64 || r.Estimate!=45 || r.Target!=45 || r.Decisions.Length!=0)
                throw new Exception("Wrong projection or graph");
            foreach(var mode in new[]{"Paced","Limited","Imported","Benchmark"})
            {
                var capped=new RunSummary(path,mode,120,live:true);
                for(int i=0;i<180;i++) capped.Add(new Sample(30,1000d/30,1000d/30));
                var sample=capped.Snapshot()!;
                if(sample.Target!=0 || sample.Estimate!=0 || sample.Fps!=30)
                    throw new Exception("Capped samples must not predict capacity");
                if(mode=="Paced" && (!sample.InGame || sample.FixedLimit!=30)) throw new Exception("Missing fixed target");
            }
            var legacy=new GameHistory(Path.Combine(temp.FullName,"legacy.json"));
            legacy.Save(path,r with {Mode="Paced",Estimate=30});
            if(legacy.Read().Single().Runs.Single().Estimate!=0) throw new Exception("Legacy cap suggested");
            var auto=new RunSummary(path,"Auto",120);
            foreach(int rate in new[]{120,40,60,120})
                for(int i=0;i<rate*3;i++) auto.Add(new Sample(rate,1000d/rate,1000d/rate),1,rate);
            var actual=auto.Snapshot()!;
            if(!actual.Decisions.SequenceEqual(new[]{120,40,60,120}) || actual.Estimate!=0)
                throw new Exception("Auto decisions");
            var fallback=new RunSummary(path,"Auto",120,live:true);
            for(int i=0;i<160;i++) fallback.Add(new Sample(80,12.5),1,80);
            var sent=fallback.Snapshot()!;
            if(!sent.InGame || sent.Submitted || sent.Target!=80 || sent.Fps!=80) throw new Exception("Missing DXGI history");
            for(int i=0;i<160;i++) fallback.Add(new Sample(80,12.5,1000d/60),1,80);
            var displayed=fallback.Snapshot()!;
            if(displayed.Id!=sent.Id || displayed.Submitted || displayed.Fps!=80)
                throw new Exception("Mixed display and submission times");
            history.Save(path,r);
            history.Save(path,r);
            if(history.Read().Single().Runs.Count!=1) throw new Exception("Duplicate checkpoints");
            for(int i=0;i<16;i++) history.Save(path,actual with { Id=Guid.NewGuid(),Started=actual.Started.AddSeconds(i) });
            if(history.Read().Single().Runs.Count!=12) throw new Exception("History retention");
            history.Save(path,forget:true);
            if(history.Read().Count!=0) throw new Exception("Forget game");
            for(int i=0;i<66;i++) history.Save(Path.Combine(temp.FullName,$"game{i}.exe"),r);
            if(history.Read().Count!=64 || history.Bytes>GameHistory.Limit) throw new Exception("History limit");
            Console.WriteLine("History retention, Auto decisions and simulated target passed.");
        }
        finally {temp.Delete(true);}
    }

    internal static int Import(string exe,string hz,string[] files)
    {
        var history=new GameHistory(GameHistory.DefaultPath);
        foreach(string file in files)
        {
            var run=RunSummary.Import(exe,file,double.Parse(hz,System.Globalization.CultureInfo.InvariantCulture));
            history.Save(exe,run);
            Console.WriteLine($"{Path.GetFileName(file)} · {run.Fps} FPS · {run.Target} estimated · {history.Bytes} bytes");
        }
        return 0;
    }
}
