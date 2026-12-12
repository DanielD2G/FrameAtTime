using System.Globalization;

namespace FrameAtTime;

// PresentMon v1 metrics. Ignore other processes and do not merge multiple swapchains.
internal class PresentCsv(int pid)
{
    int id = -1, interval = -1, address = -1, display = -1, dropped = -1;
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
        return (ms,shown,lost);
    }
}
