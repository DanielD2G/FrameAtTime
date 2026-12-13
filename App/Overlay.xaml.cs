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
    readonly Queue<double> submitted=new();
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
        Effects.Text=DlssProfiles.Disabled;
        LimitLabel.Text=target>0?$"Objetivo {target} FPS":"Sin límite";
        Clear("Esperando cuadros");
    }
    internal void Clear(string message)
    {
        Plot.Reset(message);
        SourceLabel.Foreground = Brushes.Silver;
        window.Clear();
        submitted.Clear();
        DataSource.Text=message;
        Rate.Text = "— FPS";
        Timing.Text = "— ms";
        Detail.Text = Plot.Target > 0 ? $"Objetivo {Plot.Target} FPS" : "Sin límite";
    }
    internal void ChangeRate(int fps,bool force=false)
    {
        window.Clear();
        submitted.Clear();
        LimitLabel.Text=$"Objetivo {fps} FPS";
        peakError = 0;
        Plot.MarkChange(fps,force);
    }
    internal void Add(Sample sample)
    {
        ++frames;
        if(external && sample.Ms>0 && double.IsFinite(sample.Ms))
        {
            submitted.Enqueue(sample.Ms);
            if(submitted.Count>60) submitted.Dequeue();
        }
        if (sample.Dropped == true) ++drops;
        if(external)
        {
            bool wasFallback=Plot.Submissions;
            Plot.AddExternal(sample);
            if(Plot.Submissions!=wasFallback) window.Clear();
            if(!sample.Shown.HasValue) return;
        }
        else
        {
            if(sample.Fault || sample.Dropped==true) Plot.Fault();
            Plot.Add(sample.Shown??sample.Ms);
        }
        var interval = sample.Shown ?? sample.Ms;
        if (Plot.Target > 0) peakError = Math.Max(peakError,Math.Abs(interval-1000.0/Plot.Target));
        window.Enqueue(interval);
        if (window.Count > 180) window.Dequeue();
    }
    internal void UpdateStats()
    {
        if (IsVisible) RenderStats();
    }
    internal void RenderStats()
    {
        SourceLabel.Foreground = Plot.Stable ? (Brush)FindResource("ActiveSignal") : Brushes.Silver;
        bool fallback=external && (window.Count==0 || Plot.Submissions);
        var intervals=fallback?submitted:window;
        if(intervals.Count==0) return;
        DataSource.Text=fallback?"Envíos · sin datos de pantalla":external?"Pantalla · medido":"Medido";
        double ms = intervals.TakeLast(30).Average();
        var sorted = intervals.ToArray();
        Array.Sort(sorted);
        double p99 = sorted[(int)Math.Ceiling(.99*sorted.Length)-1];
        Rate.Text = FormattableString.Invariant($"{1000/ms:0.0} FPS");
        Timing.Text = FormattableString.Invariant($"{ms:0.00} ms");
        string tail = external ? $"{drops} descartados" : $"{frames:N0} muestras";
        Detail.Text = FormattableString.Invariant($"p99 {p99:0.00} ms   ·   {tail}") + (Plot.Target > 0 ? $"   ·   objetivo {Plot.Target}" : "");
        Plot.InvalidateVisual();
    }
    internal void OutputReading(double? game,double? capture,bool auto,int target,bool warp)
    {
        if(!IsVisible) return;
        var output=Rate.Text;
        var source=window.Count==0 || Plot.Submissions ? "Envíos" : "Pantalla";
        if((game??capture) is double input && input>0)
        {
            Rate.Text=$"{input:0.0} FPS";
            Timing.Text=$"{1000/input:0.00} ms";
            SourceLabel.Text=game.HasValue?"Juego · PresentMon":"Captura · Windows";
            DataSource.Text=$"{source}   {output}";
        }
        else SourceLabel.Text=source;
        LimitLabel.Text=(auto?"Auto":"Fijo")+$"   {target} FPS";
        if(warp) Effects.Text="Window Warp activo";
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
