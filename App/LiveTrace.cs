using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Collections.Concurrent;
using System.Security.Principal;
using System.Threading.Tasks;

namespace FrameAtTime;

// The controller stays unelevated. Summary-only sessions stream over a
// per-user pipe, so tracking for hours does not create a per-frame file.
internal sealed class LiveTrace : IDisposable
{
    readonly Guid token = Guid.NewGuid();
    readonly EventWaitHandle stop;
    readonly Process worker;
    readonly NamedPipeServerStream pipe;
    readonly ConcurrentQueue<string> lines = new();
    readonly Task reading;
    internal bool Done => worker.HasExited && (reading.IsCompleted || !pipe.IsConnected);
    static string EventName(Guid id) => $@"Local\FrameAtTime_Stop_{id:N}";

    internal static bool CanTrace
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            var user = new WindowsPrincipal(identity);
            return user.IsInRole(WindowsBuiltInRole.Administrator) ||
                user.IsInRole(new SecurityIdentifier("S-1-5-32-559"));
        }
    }

    internal LiveTrace(int pid,bool benchmark)
    {
        stop = new(false,EventResetMode.ManualReset,EventName(token));
        try
        {
            pipe = new NamedPipeServerStream($"FrameAtTime_{token:N}",PipeDirection.In,1,
                    PipeTransmissionMode.Byte,PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"FrameAtTime.exe")) {
                UseShellExecute=true, Verb=CanTrace ? "open" : "runas", WindowStyle=ProcessWindowStyle.Hidden,
                Arguments=$"--stream {pid} {token:N} {Environment.ProcessId} {(benchmark ? 30 : 0)}"
            };
            worker = Process.Start(info) ?? throw new IOException("Could not start the performance monitor.");
            reading=Task.Run(async () => {
                try
                {
                    await pipe.WaitForConnectionAsync();
                    using var input=new StreamReader(pipe,leaveOpen:true);
                    while(await input.ReadLineAsync() is string line)
                        if(lines.Count<8192) lines.Enqueue(line);
                }
                catch(Exception ex) when(ex is IOException or ObjectDisposedException or OperationCanceledException) { }
            });
        }
        catch { pipe?.Dispose(); stop.Dispose(); throw; }
    }

    internal void Read(Action<string> accept)
    {
        while(lines.TryDequeue(out var item)) accept(item);
    }
    public void Dispose()
    {
        stop.Set();
        pipe?.Dispose();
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
        using var pipe=new NamedPipeClientStream(".", $"FrameAtTime_{id:N}", PipeDirection.Out,
            PipeOptions.None,TokenImpersonationLevel.Identification);
        pipe.Connect(5000);
        using var stream=new StreamWriter(pipe);
        var session = $"FrameAtTime_{id:N}";
        var timing = duration <= 0 ? "" : " --qpc_time --delay 5 --timed 30 --terminate_after_timed";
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
                stream.WriteLine(line);
                if (clock.ElapsedMilliseconds >= 50) { stream.Flush(); clock.Restart(); }
            }
            stream.Flush();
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
