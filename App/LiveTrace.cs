using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;

namespace FrameAtTime;

// The controller stays unelevated. A separate worker runs only the pinned
// PresentMon build with a PID filter and streams its CSV to a new local file.
internal sealed class LiveTrace : IDisposable
{
    readonly Guid token = Guid.NewGuid();
    readonly EventWaitHandle stop;
    readonly Process worker;
    StreamReader? reader;
    readonly StringBuilder pending = new();
    readonly char[] chunk = new char[16384];
    internal string PathName => FileFor(token);
    internal bool Done => worker.HasExited;
    static string FileFor(Guid id) => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),"FrameAtTime","Captures",$"live-{id:N}.csv");
    static string EventName(Guid id) => $@"Local\FrameAtTime_Stop_{id:N}";

    internal LiveTrace(int pid,bool benchmark)
    {
        stop = new(false,EventResetMode.ManualReset,EventName(token));
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var user = new WindowsPrincipal(identity);
            bool canTrace = user.IsInRole(WindowsBuiltInRole.Administrator) ||
                user.IsInRole(new SecurityIdentifier("S-1-5-32-559"));
            var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"FrameAtTime.exe")) {
                UseShellExecute=true, Verb=canTrace ? "open" : "runas", WindowStyle=ProcessWindowStyle.Hidden,
                Arguments=$"--stream {pid} {token:N} {Environment.ProcessId} {(benchmark ? 30 : 0)}"
            };
            worker = Process.Start(info) ?? throw new IOException("Could not start the performance monitor.");
        }
        catch { stop.Dispose(); throw; }
    }

    internal void Read(Action<string> accept)
    {
        if (reader == null && File.Exists(PathName))
            reader = new StreamReader(new FileStream(PathName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite));
        if (reader == null) return;
        // The producer can flush in the middle of a row. Keep the suffix for the next tick.
        int count;
        while ((count = reader.Read(chunk,0,chunk.Length)) > 0)
        {
            int start = 0;
            for (int i=0;i<count;i++)
            {
                if (chunk[i] != '\n') continue;
                pending.Append(chunk,start,i-start);
                accept(pending.ToString().TrimEnd('\r'));
                pending.Clear();
                start = i+1;
            }
            pending.Append(chunk,start,count-start);
        }
    }
    public void Dispose()
    {
        stop.Set();
        reader?.Dispose();
        stop.Dispose();
        worker.Dispose();
    }

    internal static int Run(string[] args)
    {
        if (args.Length != 5 || !int.TryParse(args[1],out int pid) || pid < 1 ||
            !Guid.TryParseExact(args[2],"N",out var id) || !int.TryParse(args[3],out int owner) ||
            !int.TryParse(args[4],out int duration) || duration is not (0 or 30)) return 2;

        using var end = EventWaitHandle.OpenExisting(EventName(id));
        using var parent = Process.GetProcessById(owner);
        using var target = Process.GetProcessById(pid);
        using var binary = Capture.Verified();
        string file = FileFor(id);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using var csv = new StreamWriter(new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.Read));
        var session = $"FrameAtTime_{id:N}";
        var timing = duration == 0 ? "" : " --delay 5 --timed 30 --terminate_after_timed";
        ProcessStartInfo Command(string options) => new(Capture.Intel, $"--session_name {session} {options}") {
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true
        };
        using var pm = Process.Start(Command($"--process_id {pid} --output_stdout --v1_metrics --no_console_stats --terminate_on_proc_exit{timing}"))!;
        pm.BeginErrorReadLine();
        var read = Task.Run(async () =>
        {
            var clock = Stopwatch.StartNew();
            while (await pm.StandardOutput.ReadLineAsync() is string line)
            {
                csv.WriteLine(line);
                if (clock.ElapsedMilliseconds >= 50) { csv.Flush(); clock.Restart(); }
            }
            csv.Flush();
        });
        try
        {
            while (!pm.HasExited && !read.IsFaulted && !parent.HasExited && !target.HasExited && !end.WaitOne(150)) { }
        }
        finally
        {
            if (!pm.HasExited)
            {
                using var close = Process.Start(Command("--terminate_existing_session"));
                close?.WaitForExit(1500);
                if (!pm.WaitForExit(2000)) pm.Kill();
            }
            read.GetAwaiter().GetResult();
        }
        return pm.ExitCode;
    }
}
