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
    long shortest = long.MaxValue, longest;
    int observed;
    public double? SpreadUs => observed >= 2
        ? (longest-shortest)*1e6/Stopwatch.Frequency : null;
    public int Reused { get; private set; }
    public int UnevenSource { get; private set; }
    public int Gaps { get; private set; }
    public int Misses { get; private set; }
    public int Samples { get; private set; }
    public double? AutoInput { get; private set; }
    public double SubmittedFps { get; private set; }
    public int Captured { get; private set; }
    double elapsedMs;
    int captures;
    public double? CaptureRate { get; private set; }
    public Sample? Read(string line)
    {
        var fields = line.Split(',');
        // The last two fields carry input telemetry. Older captures can have an extra column.
        bool hasInput=fields.Length is 18 or 19;
        if ((!hasInput && fields.Length is not (10 or 11 or 16 or 17)) ||
            (fields.Length is 17 or 19 && fields[16] is not ("0" or "1")) ||
            !int.TryParse(fields[0],out var fps) ||
            !long.TryParse(fields[3],out long nextSource) || nextSource <= 0 ||
            !double.TryParse(fields[2],CultureInfo.InvariantCulture,out var present) ||
            !double.IsFinite(present) || present <= 0 || fields[4] is not ("0" or "1") ||
            !uint.TryParse(fields[5],out uint count) || count>4 || (count==0 && !hasInput) ||
            !uint.TryParse(fields[6],out uint nextId) || !uint.TryParse(fields[7],out uint shown) ||
            !uint.TryParse(fields[8],out uint sync) || !long.TryParse(fields[9],out long qpc)) return null;
        uint step = count;
        if (fields.Length >= 11 && (!uint.TryParse(fields[10],out step) || step>4 || (step==0 && !hasInput))) return null;
        double input = -1;
        uint captured=1;
        if (hasInput && (!uint.TryParse(fields[^2],out captured) || captured > 8 ||
            !double.TryParse(fields[^1],CultureInfo.InvariantCulture,out input) || !double.IsFinite(input) ||
            (input < 0 && input != -1))) return null;
        AutoInput = input < 0 ? null : input;
        Captured = (int)captured;
        SubmittedFps=SubmittedFps==0?1000/present:SubmittedFps*.9+100/present;
        if(present>500) { elapsedMs=0; captures=0; CaptureRate=null; }
        else if(hasInput)
        {
            captures+=Captured;
            elapsedMs+=present;
            if(elapsedMs>=500)
            {
                CaptureRate=captures>0 ? captures*1000/elapsedMs : null;
                captures=0;
                elapsedMs=0;
            }
        }
        if (rate != fps)
        {
            rate = fps;
            Reused = UnevenSource = Gaps = Misses = Samples = 0;
            shortest = long.MaxValue;
            longest = observed = 0;
            clock = 0;
        }
        var repeated = fields[4] == "1";
        if (repeated) Reused++;
        bool uneven = Samples>0 && Math.Abs((nextSource-source)*(double)fps/1e7-1) > (count==0?.5:.5/count);
        if (uneven && !repeated) UnevenSource++;
        source = nextSource;
        bool adjacent = unchecked(nextId-id) == 1 && clock > 0 && qpc > clock && shown == sync;
        bool wrong = adjacent && step!=0 && unchecked(shown-refresh) != step;
        if (wrong) Misses++;
        if (!adjacent && Samples > 0) Gaps++;
        // Compare only intervals commanded at the same rate. Transition frames
        // and discontinuities are still reported separately and plotted as faults.
        if (adjacent && step == count)
        {
            shortest = Math.Min(shortest,qpc-clock);
            longest = Math.Max(longest,qpc-clock);
            observed++;
        }
        double? elapsed = adjacent ? (qpc-clock)*1000.0/Stopwatch.Frequency : null;
        id = nextId;
        refresh = shown;
        clock = shown == sync ? qpc : 0;
        if (Samples++ == 0) return null;
        return new Sample(fps,present,elapsed,Fault:wrong || repeated || uneven || !adjacent || step != count);
    }
}
