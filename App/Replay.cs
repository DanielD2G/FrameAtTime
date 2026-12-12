using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace FrameAtTime;

// Replay recorded PresentMon events against their original time base.
internal sealed class Replay : IDisposable
{
    readonly StreamReader input;
    readonly Stopwatch clock = new();
    readonly PresentCsv parser;
    readonly int time;
    double origin;
    (double seconds,Sample sample)? next;
    public readonly string Name;

    public Replay(string path)
    {
        input = File.OpenText(path);
        try
        {
            var header = input.ReadLine() ?? throw new IOException("Empty CSV.");
            var keys = header.Split(',');
            int Column(string key) => Array.FindIndex(keys,x => x.Trim().Equals(key,StringComparison.OrdinalIgnoreCase));
            int pid = Column("ProcessID"), name = Column("Application");
            time = Column("TimeInSeconds");
            string? row = input.ReadLine();
            var parts = row?.Split(',');
            if (time < 0 || pid < 0 || name < 0 || parts == null || parts.Length < keys.Length ||
                !int.TryParse(parts[pid],out int id)) throw new IOException("Select a PresentMon v1 CSV capture.");
            Name = parts[name];
            parser = new PresentCsv(id);
            parser.ReadFrame(header);
            Advance(row);
            origin = next?.seconds ?? throw new IOException("No valid frames found.");
            clock.Start();
        }
        catch { input.Dispose(); throw; }
    }

    void Advance(string? line)
    {
        next = null;
        while (line != null)
        {
            if (parser.ReadFrame(line) is { } data &&
                double.TryParse(line.Split(',').ElementAtOrDefault(time), NumberStyles.Float, CultureInfo.InvariantCulture,out double t)
                && double.IsFinite(t))
            {
                next = (t,new Sample(0,data.Presented,data.Displayed,data.Dropped));
                break;
            }
            line = input.ReadLine();
        }
    }

    public bool Pump(Action<Sample> add)
    {
        var until = origin + clock.Elapsed.TotalSeconds;
        for (int i=0;i<4096 && next is { } current && current.seconds <= until;i++)
        {
            add(current.sample);
            Advance(input.ReadLine());
        }
        return next.HasValue;
    }
    public void Dispose() => input.Dispose();
}
