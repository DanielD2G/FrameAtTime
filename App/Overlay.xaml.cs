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
    int frames;
    internal int Frames => frames;
    internal const double CompactHeight=202;
    public Overlay()
    {
        InitializeComponent();
        Height=CompactHeight;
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
    internal void Reset(string name,int target)
    {
        Rate.Foreground=Brushes.White;
        frames = 0;
        SourceLabel.Text = name;
        Plot.Target = target;
        LimitLabel.Text=target>0?$"Objetivo {target} FPS":"Sin límite";
        Clear("Esperando cuadros");
    }
    internal void Clear(string message)
    {
        Plot.Reset(message);
        SourceLabel.Foreground = Brushes.Silver;
        window.Clear();
        DataSource.Text=message;
        Rate.Text = "— FPS";
        Timing.Text = "— ms";
        Detail.Text = Plot.Target > 0 ? $"Objetivo {Plot.Target} FPS" : "Sin límite";
    }
    internal void ChangeRate(int fps)
    {
        window.Clear();
        LimitLabel.Text=$"Objetivo {fps} FPS";
        Plot.MarkChange(fps);
    }
    internal void Add(Sample sample)
    {
        ++frames;
        if(sample.Fault) Plot.Fault();
        Plot.Add(sample.Ms);
        window.Enqueue(sample.Ms);
        if (window.Count > 180) window.Dequeue();
    }
    internal void UpdateStats()
    {
        if (!IsVisible) return;
        Rate.Foreground = Plot.Limiting ? (Brush)FindResource("ActiveSignal") : Brushes.White;
        SourceLabel.Foreground = Plot.Highlighted ? (Brush)FindResource("ActiveSignal") : Brushes.Silver;
        if(window.Count==0) return;
        DataSource.Text="Medido";
        double ms = window.TakeLast(30).Average();
        var sorted = window.ToArray();
        Array.Sort(sorted);
        double p99 = sorted[(int)Math.Ceiling(.99*sorted.Length)-1];
        Rate.Text = FormattableString.Invariant($"{1000/ms:0.0} FPS");
        Timing.Text = FormattableString.Invariant($"{ms:0.00} ms");
        string tail = $"{frames:N0} muestras";
        Detail.Text = FormattableString.Invariant($"p99 {p99:0.00} ms   ·   {tail}") + (Plot.Target > 0 ? $"   ·   objetivo {Plot.Target}" : "");
        Plot.InvalidateVisual();
    }
}
