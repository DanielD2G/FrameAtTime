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
            if(r.Fps!=45 || r.P99!=22.25 || r.Trend.Length>64 || r.Estimate!=40 || r.Target!=40 || r.Decisions.Length!=0)
                throw new Exception("Wrong projection or graph");
            var auto=new RunSummary(path,"Auto",120);
            foreach(int rate in new[]{120,40,60,120})
                for(int i=0;i<rate*3;i++) auto.Add(new Sample(rate,1000d/rate,1000d/rate),1,rate);
            var actual=auto.Snapshot()!;
            if(!actual.Decisions.SequenceEqual(new[]{120,40,60,120}) || actual.Estimate!=0)
                throw new Exception("Auto decisions");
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
