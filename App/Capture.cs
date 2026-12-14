using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace FrameAtTime;

internal record CaptureResult(int Presents, int Drops, double PresentedFps, double[] Displayed, double? ErrorP99)
{
    public double DisplayedFps => 1000 / Displayed.Average();

    public static CaptureResult Analyze(IEnumerable<string> lines,int pid,int target)
    {
        var parser = new PresentCsv(pid);
        var samples = new CaptureSamples();
        foreach (var line in lines)
            if(parser.ReadFrame(line) is { } sample) samples.Add(sample);
        return samples.Result(target);
    }
}

// Only timed benchmarks collect per-frame data, and only in memory.
internal sealed class CaptureSamples
{
    readonly List<double> shown=new();
    int presents,drops;
    double total;

    public void Add((double Presented,double? Displayed,bool? Dropped) sample)
    {
        presents++;
        total += sample.Presented;
        if(sample.Dropped==true) drops++;
        if(sample.Displayed.HasValue) shown.Add(sample.Displayed.Value);
    }

    public CaptureResult Result(int target)
    {
        if (shown.Count < 2) throw new IOException("No display intervals recorded. Check the selected process and its presentation mode.");
        double? p99 = target > 0 ? shown.Select(ms => Math.Abs(ms - 1000d/target))
            .Order().ElementAt((int)Math.Ceiling(.99*shown.Count)-1) : null;
        return new(presents,drops,presents*1000/total,shown.ToArray(),p99);
    }
}

internal static class Capture
{
    public static readonly string Intel = Path.Combine(AppContext.BaseDirectory, "PresentMon-2.3.0-x64.exe");
    const string Digest = "690533CF5C2591EF571A3037AA4C205C8E75860EF3F56927BF3A98ACF7198485";
    internal static FileStream Verified()
    {
        var file = File.OpenRead(Intel);
        if (Convert.ToHexString(SHA256.HashData(file)) == Digest) return file;
        file.Dispose();
        throw new IOException("Unexpected PresentMon binary.");
    }
}
