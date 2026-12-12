using System.Globalization;

namespace FrameAtTime;

// PresentMon v1 metrics. Ignore other processes and do not merge multiple swapchains.
internal class PresentCsv(int pid)
{
    int id = -1, interval = -1, address = -1;
    string? chain;
    public double? Read(string line)
    {
        var row = line.Split(',');
        if (id < 0)
        {
            interval = Array.IndexOf(row,"MsBetweenPresents");
            address = Array.IndexOf(row,"SwapChainAddress");
            if (interval >= 0 && address >= 0) id = Array.IndexOf(row,"ProcessID");
            return null;
        }
        if (row.Length <= Math.Max(id,Math.Max(interval,address)) || !int.TryParse(row[id], out var from) ||
            from != pid || !double.TryParse(row[interval],NumberStyles.Float,CultureInfo.InvariantCulture,out var ms)
            || !double.IsFinite(ms) || ms <= 0) return null;
        chain ??= row[address];
        return row[address] == chain ? ms : null;
    }
}
