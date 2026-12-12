using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace FrameAtTime;
public sealed class Graph : FrameworkElement
{
    static readonly Brush Surface = new SolidColorBrush(Color.FromRgb(45,45,45));
    static readonly Brush Fill = new SolidColorBrush(Color.FromArgb(41,0,190,142));
    static readonly Pen GridLine = new(new SolidColorBrush(Color.FromRgb(72,72,72)),1);
    static readonly Pen Trace = new(new SolidColorBrush(Color.FromRgb(0,201,153)),2);
    readonly Queue<double> samples = new();
    public int Target = 120;
    public double? Mean => samples.Count == 0 ? null : samples.TakeLast(120).Average();
    public string Hint = "";
    public void Add(double ms)
    {
        samples.Enqueue(ms);
        if (samples.Count > 180) samples.Dequeue();
    }
    public void Reset(string hint = "")
    {
        samples.Clear();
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
            var center = Target > 0 ? 1000d/Target : Mean!.Value;
            var span = Math.Max(2, center * .5);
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
            dc.DrawGeometry(Fill, null, fill);
            dc.DrawGeometry(null, Trace, line);
        }
        else if (Hint.Length > 0)
        {
            var message = new FormattedText(Hint, System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI"), 15, Brushes.LightGray,
                VisualTreeHelper.GetDpi(this).PixelsPerDip) { TextAlignment = TextAlignment.Center, MaxTextWidth = w-32 };
            dc.DrawText(message, new(16,(h-message.Height)/2));
        }
        dc.Pop();
        dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(56,56,56)),1),
            new Rect(.5,.5,w-1,h-1),10,10);
    }
}
