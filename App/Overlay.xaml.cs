using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace FrameAtTime;

internal readonly record struct Sample(int Fps, double Ms, double? Shown=null, bool? Dropped=null, bool Fault=false);

public partial class Overlay : Window
{
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]
    static extern nint GetStyle(nint hwnd,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]
    static extern nint SetStyle(nint hwnd,int index,nint value);
    [DllImport("user32.dll")]
    internal static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    internal static extern bool UnregisterHotKey(nint hwnd, int id);

    readonly Queue<double> window = new();
    int drops, frames;
    double peakError;
    bool external;
    internal int Frames => frames;
    public Overlay()
    {
        InitializeComponent();
        Left = SystemParameters.WorkArea.Left+18;
        Top = SystemParameters.WorkArea.Top+18;
    }
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        // WS_EX_TRANSPARENT, NOACTIVATE and TOOLWINDOW. Never take game input.
        SetStyle(hwnd,-20, GetStyle(hwnd,-20) | 0x080000A0);
    }
    internal void Reset(string name,int target,bool game)
    {
        external = game;
        frames = drops = 0;
        peakError = 0;
        SourceLabel.Text = name;
        Plot.Target = target;
        Clear("Waiting for frames");
    }
    internal void Clear(string message)
    {
        Plot.Reset(message);
        SourceLabel.Foreground = Brushes.Silver;
        window.Clear();
        Rate.Text = "— FPS";
        Timing.Text = "— ms";
        Detail.Text = Plot.Target > 0 ? $"Target {Plot.Target} FPS" : "No target";
    }
    internal void ChangeRate(int fps,bool force=false)
    {
        window.Clear();
        peakError = 0;
        Plot.MarkChange(fps,force);
    }
    internal void Add(Sample sample)
    {
        ++frames;
        if (sample.Dropped == true) ++drops;
        if (sample.Fault || sample.Dropped == true || (external && !sample.Shown.HasValue)) Plot.Fault();
        // For a game, graph only actual display changes. A dropped present has no display interval.
        if (external && !sample.Shown.HasValue) return;
        var interval = sample.Shown ?? sample.Ms;
        if (Plot.Target > 0) peakError = Math.Max(peakError,Math.Abs(interval-1000.0/Plot.Target));
        window.Enqueue(interval);
        if (window.Count > 180) window.Dequeue();
        Plot.Add(interval);
    }
    internal void UpdateStats()
    {
        if (IsVisible) RenderStats();
    }
    internal void RenderStats()
    {
        SourceLabel.Foreground = Plot.Stable ? (Brush)FindResource("ActiveSignal") : Brushes.Silver;
        if (window.Count == 0)
        {
            if (frames > 0) Detail.Text = $"No display samples   ·   {drops} dropped";
            return;
        }
        double ms = window.TakeLast(30).Average();
        var sorted = window.ToArray();
        Array.Sort(sorted);
        double p99 = sorted[(int)Math.Ceiling(.99*sorted.Length)-1];
        Rate.Text = FormattableString.Invariant($"{1000/ms:0.0} FPS");
        Timing.Text = FormattableString.Invariant($"{ms:0.00} ms");
        string tail = external ? $"{drops} dropped" : $"{frames:N0} samples";
        Detail.Text = FormattableString.Invariant($"p99 {p99:0.00} ms   ·   {tail}") + (Plot.Target > 0 ? $"   ·   {Plot.Target} target" : "");
        Plot.InvalidateVisual();
    }
    internal void UpdatePanel(PanelTrace trace)
    {
        UpdateStats();
        if (window.Count == 0 || !IsVisible) return;
        var max = Plot.Target > 0 ? peakError : window.Max();
        var misses = trace.ExpectedRefreshes > 0 ? $"   ·   {trace.OffCadence} off" : "";
        Detail.Text = FormattableString.Invariant($"{(Plot.Target > 0 ? "Peak error" : "Max")} {max:0.0000} ms{misses}   ·   {trace.Gaps} gaps");
    }
}
