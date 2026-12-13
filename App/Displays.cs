using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace FrameAtTime;

internal readonly record struct VrrState(uint Flags)
{
    public bool Enabled => (Flags & 1) != 0;
    public bool Possible => (Flags & 2) != 0;
    public bool Requested => (Flags & 4) != 0;
    public bool Active => (Flags & 16) != 0;
    public string Description => Enabled && Active ? "VRR active" : Enabled ? "VRR enabled" :
        Possible ? "VRR capable" : "VRR unavailable";
}

internal record Display(string Device, string Name, double Hertz, VrrState? Vrr)
{
    // Leave headroom below the refresh ceiling. This is a preset, not the panel's VRR range.
    public int? Cap => Hertz is >= 23 and <= 1003 ? (int)Math.Round(Hertz) - 3 : null;
    // Accept a rounded request for fractional modes (e.g. 119.88 / 2).
    public int Maximum => Math.Min(1000,(int)Math.Round(Hertz,MidpointRounding.AwayFromZero));
    public bool Supports(int rate,bool warp=false) => rate>=20 && rate<=Maximum && (!warp || Divisor(rate)>0);
    public int Divisor(int target) => target is <20 or >1000 ? 0 :
        Enumerable.Range(1,4).FirstOrDefault(n => Math.Round(Hertz/n,MidpointRounding.AwayFromZero) == target);
    public string FixedRates() => string.Join(", ",Enumerable.Range(1,4)
        .Select(n => Math.Round(Hertz/n,MidpointRounding.AwayFromZero)).Where(n => n is >=20 and <=1000));
    public override string ToString() => $"{Name}  ·  {Hertz:0.##} Hz  ·  {Device.Split('\\').Last()}";
}

// QueryDisplayConfig returns rational frequencies, including 60000/1001.
internal static unsafe class Displays
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct MonitorInfo
    {
        public int Size;
        public System.Drawing.Rectangle Monitor, Work;
        public uint Flags;
        public fixed char Device[32];
    }
    [DllImport("user32.dll")]
    static extern nint MonitorFromWindow(nint window,uint flags);
    [DllImport("user32.dll", SetLastError=true)]
    static extern bool GetMonitorInfoW(nint monitor,ref MonitorInfo info);
    internal static Display ForWindow(nint window)
    {
        var info = new MonitorInfo { Size = sizeof(MonitorInfo) };
        var monitor = MonitorFromWindow(window,0);
        if (monitor==0 || !GetMonitorInfoW(monitor,ref info))
            throw new InvalidOperationException("Move the game onto an active screen.");
        string name = new(info.Device);
        return Read().Single(d=>d.Device==name);
    }
    const uint ActivePaths = 2;
    const int InsufficientBuffer = 122;
    #pragma warning disable CS0649 // Native output fields populated by User32.
    struct Luid { public uint Low, High; }
    struct Endpoint { public Luid Adapter; public uint Id, ModeIndex; }
    struct Source { public Endpoint Endpoint; public uint Flags; }
    struct Target
    {
        public Endpoint Endpoint;
        public uint Technology, Rotation, Scaling, Numerator, Denominator, ScanLine, Available, Flags;
    }
    struct Path { public Source Source; public Target Target; public uint Flags; }
    [StructLayout(LayoutKind.Sequential, Size = 64)] struct Mode { }
    struct Header { public uint Type, Size; public Luid Adapter; public uint Id; }
    struct SourceName { public Header Header; public fixed char GdiName[32]; }
    struct TargetName
    {
        public Header Header;
        public uint Flags, Technology, VendorAndProduct, Instance;
        public fixed char Friendly[64];
        public fixed char DevicePath[128];
    }
    #pragma warning restore CS0649
    [DllImport("user32.dll")]
    static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")]
    static extern int QueryDisplayConfig(uint flags, ref uint count, [Out] Path[] paths,
        ref uint modeCount, [Out] Mode[] modes, nint topology);
    [DllImport("user32.dll")]
    static extern int DisplayConfigGetDeviceInfo(Header* query);

    public static List<Display> Read()
    {
        for (int attempt=0; attempt<3; attempt++)
        {
            int error = GetDisplayConfigBufferSizes(ActivePaths, out var count, out var modeCount);
            if (error != 0) throw new Win32Exception(error);
            var paths = new Path[count];
            error = QueryDisplayConfig(ActivePaths, ref count, paths, ref modeCount, new Mode[modeCount], 0);
            if (error == InsufficientBuffer) continue;
            if (error != 0) throw new Win32Exception(error);
            var displays = new List<Display>();
            foreach (var path in paths.Take((int)count))
            {
                var s = path.Source.Endpoint;
                var t = path.Target.Endpoint;
                var src = new SourceName { Header = new Header { Type=1, Size=(uint)sizeof(SourceName), Adapter=s.Adapter, Id=s.Id } };
                var dst = new TargetName { Header = new Header { Type=2, Size=(uint)sizeof(TargetName), Adapter=t.Adapter, Id=t.Id } };
                if (DisplayConfigGetDeviceInfo(&src.Header) != 0) continue;
                string device = new(src.GdiName);
                string name = DisplayConfigGetDeviceInfo(&dst.Header) == 0 ? new string(dst.Friendly) : "";
                double hz = path.Target.Denominator > 0 ? (double)path.Target.Numerator / path.Target.Denominator : 0;
                // A cloned source can resolve to a different physical panel in NVAPI.
                bool clone = paths.Take((int)count).Count(p => p.Source.Endpoint.Equals(s)) > 1;
                displays.Add(new Display(device, string.IsNullOrEmpty(name) ? "Display" : name,
                    hz, clone ? null : Nvidia.ReadVrr(device)));
            }
            return displays;
        }
        throw new Win32Exception(InsufficientBuffer);
    }
}
