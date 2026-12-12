using System.Diagnostics;
using System.Globalization;

namespace FrameAtTime;

// DXGI reports the refresh of the last presentation separately from the
// refresh whose QPC timestamp is available. Never interpolate across either.
internal sealed class OutputStats
{
    uint id, refresh;
    long clock, source;
    int rate;
    public int Reused { get; private set; }
    public int UnevenSource { get; private set; }
    public int Gaps { get; private set; }
    public int Misses { get; private set; }
    public int Samples { get; private set; }
    public Sample? Read(string line)
    {
        var fields = line.Split(',');
        if (fields.Length is not (10 or 11) || !int.TryParse(fields[0],out var fps) ||
            !long.TryParse(fields[3],out long nextSource) || nextSource <= 0 ||
            !double.TryParse(fields[2],CultureInfo.InvariantCulture,out var present) ||
            !double.IsFinite(present) || present <= 0 || fields[4] is not ("0" or "1") ||
            !uint.TryParse(fields[5],out uint count) || count is <1 or >4 ||
            !uint.TryParse(fields[6],out uint nextId) || !uint.TryParse(fields[7],out uint shown) ||
            !uint.TryParse(fields[8],out uint sync) || !long.TryParse(fields[9],out long qpc)) return null;
        if (rate != fps)
        {
            rate = fps;
            Reused = UnevenSource = Gaps = Misses = Samples = 0;
            clock = 0;
        }
        var repeated = fields[4] == "1";
        if (repeated) Reused++;
        uint step = count;
        if (fields.Length == 11 && (!uint.TryParse(fields[10],out step) || step is <1 or >4)) return null;
        bool uneven = Samples > 0 && Math.Abs((nextSource-source)*fps*count/1e7-step) > .5;
        if (uneven && !repeated) UnevenSource++;
        source = nextSource;
        bool adjacent = unchecked(nextId-id) == 1 && clock > 0 && qpc > clock && shown == sync;
        bool wrong = adjacent && unchecked(shown-refresh) != step;
        if (wrong) Misses++;
        if (!adjacent && Samples > 0) Gaps++;
        double? elapsed = adjacent ? (qpc-clock)*1000.0/Stopwatch.Frequency : null;
        id = nextId;
        refresh = shown;
        clock = shown == sync ? qpc : 0;
        if (Samples++ == 0) return null;
        return new Sample(fps,present,elapsed,Fault:wrong || repeated || uneven || !adjacent || step != count);
    }
}
