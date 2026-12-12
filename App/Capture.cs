using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace FrameAtTime;

internal record CaptureResult(int Presents, int Drops, double PresentedFps, double[] Displayed, double? ErrorP99)
{
    public double DisplayedFps => 1000 / Displayed.Average();

    public static CaptureResult Analyze(IEnumerable<string> lines,int pid,int target)
    {
        var parser = new PresentCsv(pid);
        int presents = 0, drops = 0;
        double total = 0;
        var shown = new List<double>();
        foreach (string line in lines)
        {
            if (parser.ReadFrame(line) is not { } sample) continue;
            presents++;
            total += sample.Presented;
            if (sample.Dropped == true) drops++;
            if (sample.Displayed.HasValue) shown.Add(sample.Displayed.Value);
        }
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
    public static async Task<(CaptureResult result,string path)> Record(int pid,string exe,int target)
    {
        if (!string.Equals(ExecutablePath.ForPid(pid),exe,StringComparison.OrdinalIgnoreCase))
            throw new IOException("The selected game has closed. Choose a running game.");
        if (!File.Exists(Intel)) throw new FileNotFoundException("The optional Intel PresentMon executable is missing. See README.");
        using var binary = File.OpenRead(Intel);
        if (Convert.ToHexString(SHA256.HashData(binary)) != Digest) throw new IOException("Unexpected PresentMon binary.");
        var folder = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),"FrameAtTime","Captures")).FullName;
        string name = $"capture-{Guid.NewGuid():N}";
        string path = Path.Combine(folder,name+".csv");
        var info = new ProcessStartInfo(Intel) {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = folder
        };
        foreach (var arg in new[] { "--process_id", pid.ToString(), "--v1_metrics", "--delay", "5",
            "--timed", "30", "--terminate_after_timed", "--no_console_stats", "--session_name", name, "--output_file", path })
            info.ArgumentList.Add(arg);
        using var capture = Process.Start(info) ?? throw new IOException("Could not start PresentMon.");
        await capture.WaitForExitAsync();
        if (capture.ExitCode != 0 || !File.Exists(path))
            throw new IOException($"PresentMon stopped (exit {capture.ExitCode}). No results available.");
        return (await Task.Run(() => CaptureResult.Analyze(File.ReadLines(path),pid,target)),path);
    }
}
