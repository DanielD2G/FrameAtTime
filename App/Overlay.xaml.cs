using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FrameAtTime;

internal readonly record struct Sample(int Fps, double Ms, double? Shown=null, bool? Dropped=null);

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
        SourceLabel.Text = name;
        Plot.Target = target;
        Clear("Waiting for frames");
    }
    internal void Clear(string message)
    {
        Plot.Reset(message);
        window.Clear();
        Rate.Text = "— FPS";
        Timing.Text = "— ms";
        Detail.Text = Plot.Target > 0 ? $"Target {Plot.Target} FPS" : "No target";
    }
    internal void ChangeRate(int fps)
    {
        window.Clear();
        Plot.MarkChange(fps);
    }
    internal void Add(Sample sample)
    {
        ++frames;
        if (sample.Dropped == true) ++drops;
        // For a game, graph only actual display changes. A dropped present has no display interval.
        if (external && !sample.Shown.HasValue) return;
        var interval = sample.Shown ?? sample.Ms;
        window.Enqueue(interval);
        if (window.Count > 180) window.Dequeue();
        Plot.Add(interval);
    }
    internal void UpdateStats()
    {
        if (!IsVisible) return;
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
        Detail.Text = FormattableString.Invariant($"p99 {p99:0.00} ms   ·   {tail}") + (Plot.Target > 0 ? $"   ·   {Plot.Target} cap" : "");
        Plot.InvalidateVisual();
    }
}
