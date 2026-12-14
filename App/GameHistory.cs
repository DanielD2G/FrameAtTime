using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FrameAtTime;

internal record GameRun(Guid Id, DateTimeOffset Started, string Mode, double Hertz, int Seconds,
    int Frames, double Fps, double P99, int[] Trend, int[] Decisions, int Estimate, int Events, bool Submitted=false, bool InGame=false, int FixedLimit=0)
{
    [JsonIgnore] public int Target => Mode=="Auto" ? Decisions.LastOrDefault() :
        Mode=="Measured" && !Submitted ? Estimate : 0;
    [JsonIgnore] public string Verdict => Decisions.Length > 0 ? "Auto applied" : Target > 0 ? "Auto estimate" : "Insufficient data";
    [JsonIgnore] public string Duration => TimeSpan.FromSeconds(Seconds).ToString(Seconds>=3600 ? @"h\:mm\:ss" : @"m\:ss");
}

internal record SavedGame(string Path, string Name, List<GameRun> Runs);

internal sealed class RunSummary(string path, string mode, double hertz, DateTimeOffset? start = null,bool live=false)
{
    [DllImport("FrameAtTime.Advice.dll",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int Recommend(uint milliHz, double[] rates, int count);
    // Keep a separate, bounded aggregate when DXGI/ETW cannot report display times.
    readonly RunSummary? submitted=live?new RunSummary(path,mode,hertz,start):null;
    int attempts, fixedLimit;
    readonly Guid id = Guid.NewGuid();
    readonly DateTimeOffset started = start ?? DateTimeOffset.Now;
    readonly int[] histogram = new int[4001]; // quarter milliseconds, final bucket is one second or more
    readonly List<int> decisions = new();
    readonly List<int> trend = new();
    readonly Queue<double> rates = new();
    int frames, events, points, sourceFrames, bucketFrames;
    double displayMs, inputMs, sourceMs, bucketMs;
    int span = 1;
    public string Path => path;
    public string Mode => mode;
    public void Add(Sample sample, int captured=1, int applied=0)
    {
        if (!double.IsFinite(sample.Ms) || sample.Ms <= 0) return;
        ++attempts;
        if(mode=="Paced") fixedLimit=sample.Fps;
        submitted?.Add(sample with {Shown=sample.Ms},captured,applied);
        if (applied > 0 && decisions.LastOrDefault() != applied) {
            decisions.Add(applied);
            if (decisions.Count>8) decisions.RemoveAt(0);
        }
        if (sample.Fault || sample.Dropped==true) ++events;
        inputMs += sample.Ms;
        sourceMs += sample.Ms;
        sourceFrames += captured;
        // Plugin timestamps are game presentations, not physical display times.
        double? interval=mode is "Auto" or "Paced" ? sample.Ms : sample.Shown;
        if (interval is double ms && double.IsFinite(ms) && ms > 0) {
            ++frames;
            displayMs += ms;
            histogram[(int)Math.Clamp(Math.Round(ms*4),1,4000)]++;
            bucketMs += ms;
            ++bucketFrames;
        }
        if (sourceMs<1000) return;
        rates.Enqueue(1000*sourceFrames/sourceMs);
        if (rates.Count>120) rates.Dequeue();
        sourceFrames = 0;
        sourceMs = 0;
        if (++points < span) return;
        trend.Add(bucketMs>0 ? (int)Math.Round(1000*bucketFrames/bucketMs) : 0);
        bucketMs = bucketFrames = points = 0;
        if (trend.Count < 64) return;
        for(int i=0;i<32;i++) trend[i]=(trend[2*i]+trend[2*i+1]+1)/2;
        trend.RemoveRange(32,32);
        span *= 2;
    }

    public GameRun? Snapshot()
    {
        if (submitted!=null && (frames<2 || frames<attempts*.1) && submitted.Snapshot() is { } fallback)
            return fallback with {Id=id,Started=started,Submitted=true};
        if (frames<2 || displayMs<=0) return null;
        int remaining = (int)Math.Ceiling(frames*.99), p=0;
        while (p<histogram.Length-1 && (remaining-=histogram[p])>0) ++p;
        int estimate=0;
        if (mode=="Measured" && decisions.Count==0 && rates.Count>=2 && hertz>0)
        {
            try { estimate = Recommend((uint)Math.Round(hertz*1000),rates.ToArray(),rates.Count); }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
        }
        var graph = new List<int>(trend);
        if (bucketMs>0) graph.Add((int)Math.Round(1000*bucketFrames/bucketMs));
        return new(id,started,mode,Math.Round(hertz,3),(int)Math.Round(inputMs/1000),frames,
            Math.Round(1000*frames/displayMs,2),p/4d,graph.ToArray(),decisions.ToArray(),estimate,events,InGame:mode is "Auto" or "Paced",FixedLimit:fixedLimit);
    }

    public static GameRun Import(string exe,string csv,double hz)
    {
        using var lines=File.ReadLines(csv).GetEnumerator();
        if (!lines.MoveNext()) throw new IOException("Empty CSV.");
        var header=lines.Current;
        var columns=header.Split(',');
        int app=Array.FindIndex(columns,x=>x.Trim().Equals("Application",StringComparison.OrdinalIgnoreCase));
        int pid=Array.FindIndex(columns,x=>x.Trim().Equals("ProcessID",StringComparison.OrdinalIgnoreCase));
        if(app<0 || pid<0) throw new IOException("Choose a PresentMon v1 CSV with application names.");
        var summary=new RunSummary(exe,"Imported",hz,File.GetLastWriteTimeUtc(csv));
        PresentCsv? parser=null;
        while(lines.MoveNext())
        {
            if(parser==null)
            {
                var row=lines.Current.Split(',');
                if (row.Length<=Math.Max(app,pid) || !row[app].Trim('"').Equals(System.IO.Path.GetFileName(exe),StringComparison.OrdinalIgnoreCase) ||
                    !int.TryParse(row[pid],NumberStyles.None,CultureInfo.InvariantCulture,out int id)) continue;
                parser=new PresentCsv(id);
                parser.ReadFrame(header);
            }
            if(parser.ReadFrame(lines.Current) is { } frame)
                summary.Add(new Sample(0,frame.Presented,frame.Displayed,frame.Dropped));
        }
        return summary.Snapshot() ?? throw new IOException("No displayed frames found for this executable.");
    }
}

internal sealed class GameHistory(string file)
{
    public static string DefaultPath => System.IO.Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),"FrameAtTime","history.json");
    public const int Limit = 512*1024;
    public int Bytes { get; private set; }
    public List<SavedGame> Read()
    {
        if(!File.Exists(file)) { Bytes=0; return new(); }
        if(new FileInfo(file).Length>Limit) throw new IOException("History exceeds 512 KiB.");
        var bytes=File.ReadAllBytes(file);
        Bytes=bytes.Length;
        var games=JsonSerializer.Deserialize<List<SavedGame>>(bytes);
        if(games==null || games.Any(g=>g==null || string.IsNullOrEmpty(g.Path) || string.IsNullOrEmpty(g.Name) ||
            g.Runs==null || g.Runs.Any(r=>r==null || r.Trend==null || r.Decisions==null || r.Mode==null)))
            throw new IOException("Invalid history.");
        // Do not present cached guesses made from old capped sessions.
        foreach(var game in games)
            for(int i=0;i<game.Runs.Count;i++)
                if(game.Runs[i] is { Estimate: >0 } r && (r.Mode!="Measured" || r.Submitted))
                    game.Runs[i]=r with {Estimate=0};
        return games;
    }

    public void Save(string path,GameRun? run=null,bool forget=false)
    {
        if(!System.IO.Path.IsPathFullyQualified(path)) return;
        using var gate = new Mutex(false,@"Local\FrameAtTime_History_v1");
        try { if (!gate.WaitOne(1500)) throw new IOException("History is busy."); }
        catch(AbandonedMutexException) { }
        try
        {
            var games=Read();
            var existing=games.Find(g=>g.Path.Equals(path,StringComparison.OrdinalIgnoreCase));
            if(existing!=null && run==null && !forget) return;
            if(existing!=null) games.Remove(existing);
            if(!forget)
            {
                var runs=existing?.Runs ?? new();
                if(run!=null)
                {
                    runs.RemoveAll(r=>r.Id==run.Id || r.Started==run.Started && r.Mode=="Imported" && r.Mode==run.Mode);
                    runs.Add(run);
                    runs=runs.OrderByDescending(r=>r.Started).Take(12).ToList();
                }
                games.Insert(0,new(path,existing?.Name ?? GameName(path),runs));
            }
            games=games.Take(64).ToList();
            byte[] data;
            while((data=JsonSerializer.SerializeToUtf8Bytes(games)).Length>Limit)
            {
                var oldest=games.Where(g=>g.Runs.Count>1).MinBy(g=>g.Runs[^1].Started);
                if(oldest!=null) oldest.Runs.RemoveAt(oldest.Runs.Count-1);
                else games.RemoveAt(games.Count-1);
            }
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file+".tmp",data);
            File.Move(file+".tmp",file,true);
            Bytes=data.Length;
        }
        finally { gate.ReleaseMutex(); }
    }

    static string GameName(string path)
    {
        string name=System.IO.Path.GetFileNameWithoutExtension(path);
        try
        {
            var product=System.Diagnostics.FileVersionInfo.GetVersionInfo(path).ProductName?.Trim();
            if(!string.IsNullOrWhiteSpace(product) && product.Length<=80) return product;
        }
        catch (Exception ex) when(ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
        var dir=new DirectoryInfo(System.IO.Path.GetDirectoryName(path)!);
        if (dir.Parent?.Name.Equals("common",StringComparison.OrdinalIgnoreCase)==true) return dir.Name;
        return name;
    }
}
