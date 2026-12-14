using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace FrameAtTime;
// Presentation feedback only. The graph still plots every original interval.
internal sealed class Stability
{
    int clean, required;
    public bool Stable => clean >= Math.Max(30,required);
    public void Reset() => clean = required = 0;
    public void Fault() { clean = 0; required = 180; }
    public void Observe(int fps,double ms)
    {
        if (fps <= 0 || !double.IsFinite(ms) || Math.Abs(ms-1000.0/fps) > Math.Min(.25,15.0/fps))
            Fault();
        else if (clean < 180) clean++;
    }
}

public sealed class Graph : FrameworkElement
{
    static readonly Brush Surface = new SolidColorBrush(Color.FromArgb(112,6,6,6));
    static readonly Brush Fill = new SolidColorBrush(Color.FromArgb(41,0,190,142));
    static readonly Pen GridLine = new(new SolidColorBrush(Color.FromArgb(32,255,255,255)),1);
    static readonly Pen Trace = new(new SolidColorBrush(Color.FromRgb(84,230,188)),2);
    static readonly Pen Unsteady = new(new SolidColorBrush(Color.FromRgb(158,158,158)),2);
    static readonly Brush Neutral = new SolidColorBrush(Color.FromArgb(33,255,255,255));
    readonly Stability state = new();
    internal bool Stable => state.Stable;
    bool limiting;
    internal bool Limiting
    {
        get => limiting;
        set { if(limiting!=value) { limiting=value; InvalidateVisual(); } }
    }
    // Active pacing is explicit. Diagnostics still use the timing thresholds.
    internal bool Highlighted => Limiting || Stable;
    internal void Fault() { state.Fault(); InvalidateVisual(); }
    readonly Queue<double> samples = new();
    int afterChange = -1;
    public int Target = 120;
    public double? Mean => samples.Count == 0 || afterChange == 0 ? null :
        samples.TakeLast(afterChange < 0 ? 120 : Math.Min(afterChange,120)).Average();
    public void MarkChange(int target,bool force=false)
    {
        if (Target == target && !force) return;
        Target = target;
        state.Reset();
        afterChange = samples.Count == 0 ? -1 : 0;
    }
    internal bool Submissions {get; private set;}
    int missing;
    // Do not mix display and Present intervals in the same curve. A few
    // missing display timestamps are common when a swap chain starts up.
    internal void AddExternal(Sample sample)
    {
        missing=sample.Shown.HasValue?0:missing+1;
        bool fallback=missing>=4 || (missing>0 && (Submissions || samples.Count==0));
        if(fallback!=Submissions)
        {
            Reset();
            Submissions=fallback;
        }
        if(sample.Fault || sample.Dropped==true || !sample.Shown.HasValue) Fault();
        if(fallback) Add(sample.Ms);
        else if(sample.Shown is double shown) Add(shown);
    }
    public string Hint = "";
    public void Add(double ms)
    {
        state.Observe(Target,ms);
        samples.Enqueue(ms);
        if (afterChange >= 0 && ++afterChange >= 180) afterChange = -1;
        if (samples.Count > 180) samples.Dequeue();
    }
    public void Reset(string hint = "")
    {
        samples.Clear();
        missing=0;
        Submissions=false;
        state.Reset();
        afterChange = -1;
        Hint = hint;
        ToolTip = null;
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(RenderSize);
        var w = area.Width;
        var h = area.Height;
        if (w <= 0 || h <= 0) return;
        dc.PushClip(new RectangleGeometry(area, 10, 10));
        dc.DrawRectangle(Surface, null, area);
        if (samples.Count > 0)
        {
            for (double col=3.5; col<w; col+=36) dc.DrawLine(GridLine, new(col,0), new(col,h));
            for (double y=.5; y<h; y+=46) dc.DrawLine(GridLine, new(0,y), new(w,y));
            var center = Target > 0 ? 1000d/Target : Mean ?? samples.Average();
            var span = Math.Max(2, center * .5);
            if (afterChange >= 0)
            {
                span = Math.Max(span, samples.Max(ms => Math.Abs(ms-center))*1.15);
                double edge = w - (afterChange-.5)*w/179;
                dc.DrawLine(new Pen(Brushes.Goldenrod,1.5),new(edge,0),new(edge,h));
            }
            var line = new StreamGeometry();
            var fill = new StreamGeometry();
            var step = w/179;
            var x = w - step*(samples.Count-1);
            using (var path = line.Open())
            using (var region = fill.Open())
            {
                region.BeginFigure(new(x,h), true, true);
                bool first = true;
                foreach (double ms in samples)
                {
                    var point = new Point(x, Math.Clamp(.5 - (ms-center)/(2*span), .01, .99) * h);
                    if (first) path.BeginFigure(point, false, false);
                    else path.LineTo(point, true, true);
                    first = false;
                    region.LineTo(point, false, false);
                    x += step;
                }
                region.LineTo(new(w,h),false,false);
            }
            dc.DrawGeometry(Highlighted ? Fill : Neutral, null, fill);
            dc.DrawGeometry(null, Highlighted ? Trace : Unsteady, line);
        }
        else if (Hint.Length > 0)
        {
            var message = new FormattedText(Hint, System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI"), 15, Brushes.LightGray,
                VisualTreeHelper.GetDpi(this).PixelsPerDip) { TextAlignment = TextAlignment.Center, MaxTextWidth = w-32 };
            dc.DrawText(message, new(16,(h-message.Height)/2));
        }
        dc.Pop();
        dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(44,255,255,255)),1),
            new Rect(.5,.5,w-1,h-1),10,10);
    }
}
