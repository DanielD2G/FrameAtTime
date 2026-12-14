using System.Globalization;

namespace FrameAtTime;

// PresentMon v1 metrics. Ignore other processes and do not merge multiple swapchains.
internal class PresentCsv(int pid)
{
    int id = -1, interval = -1, address = -1, display = -1, dropped = -1;
    int qpc=-1, api=-1, untilDisplay=-1, input=-1;
    internal long Timestamp { get; private set; }
    internal double? PresentMs { get; private set; }
    internal double? UntilDisplay { get; private set; }
    internal double? InputToDisplay { get; private set; }
    string? chain;
    public double? Read(string line) => ReadFrame(line)?.Presented;
    public (double Presented, double? Displayed, bool? Dropped)? ReadFrame(string line)
    {
        var row = line.Split(',');
        if (id < 0)
        {
            int Find(string name) => Array.FindIndex(row, s => s.Trim().Equals(name,StringComparison.OrdinalIgnoreCase));
            interval = Find("MsBetweenPresents");
            address = Find("SwapChainAddress");
            display = Find("MsBetweenDisplayChange");
            dropped = Find("Dropped");
            qpc=Find("QPCTime");
            api=Find("msInPresentAPI");
            untilDisplay=Find("msUntilDisplayed");
            input=Find("msSinceInput");
            if (interval >= 0 && address >= 0) id = Find("ProcessID");
            return null;
        }
        if (row.Length <= Math.Max(id,Math.Max(interval,address)) || !int.TryParse(row[id], out var from) ||
            from != pid || !double.TryParse(row[interval],NumberStyles.Float,CultureInfo.InvariantCulture,out var ms)
            || !double.IsFinite(ms) || ms <= 0) return null;
        chain ??= row[address];
        if (row[address] != chain) return null;
        bool? lost = dropped >= 0 && dropped < row.Length ? row[dropped] switch { "1" => true, "0" => false, _ => null } : null;
        double? shown = null;
        if (lost != true && display >= 0 && display < row.Length &&
            double.TryParse(row[display], NumberStyles.Float,CultureInfo.InvariantCulture,out double dt)
            && dt > 0 && double.IsFinite(dt)) shown = dt;
        if(qpc>=0) {
            double? ReadMs(int field) => field>=0 && field<row.Length &&
                double.TryParse(row[field],NumberStyles.Float,CultureInfo.InvariantCulture,out double x) &&
                x>=0 && double.IsFinite(x) ? x : null;
            Timestamp=qpc<row.Length && long.TryParse(row[qpc],out var stamp)?stamp:0;
            PresentMs=ReadMs(api);
            UntilDisplay=lost!=true && shown.HasValue ? ReadMs(untilDisplay) : null;
            // v1 uses zero when no input was associated with this frame.
            InputToDisplay=ReadMs(input) is double age && age>0 ? age+UntilDisplay : null;
        }
        return (ms,shown,lost);
    }
}
