using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FrameAtTime;

// File-only sessions. No desktop windows, hotkeys, game launch, DRS or ETW.
internal static class OfflineSession
{
    internal static int Run(string path,int fps,int start,int end)
    {
        int code = 1;
        var thread = new Thread(() =>
        {
            try
            {
                if (fps is <20 or >1000 || start < 0 || end <= start)
                    throw new ArgumentException("Expected FPS, from and until in seconds.");
                var folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory,
                    "sessions",Guid.NewGuid().ToString("N"))).FullName;
                var app = new App();
                app.InitializeComponent();
                var main = new MainWindow();
                var hud = main.Hud;
                main.Target.Text = fps.ToString();
                main.Plot.Target = fps;
                main.ApplyButton.IsEnabled = false;
                using var reader = File.OpenText(path);
                var header = reader.ReadLine() ?? throw new IOException("Empty CSV");
                var keys = header.Split(',');
                int Column(string key) => Array.FindIndex(keys,s=>s.Trim().Equals(key,StringComparison.OrdinalIgnoreCase));
                int time = Column("TimeInSeconds"), pid = Column("ProcessID"), name = Column("Application");
                if (Math.Min(time,Math.Min(pid,name)) < 0) throw new IOException("Expected PresentMon v1 CSV");
                var lines = new List<string> { header };
                int id = 0;
                PresentCsv? parser = null;
                while (reader.ReadLine() is string line)
                {
                    var row = line.Split(',');
                    if (row.Length < keys.Length || !double.TryParse(row[time],CultureInfo.InvariantCulture,out var t)
                        || !double.IsFinite(t) || t < start || t >= end) continue;
                    if (parser == null)
                    {
                        id = int.Parse(row[pid]);
                        parser = new PresentCsv(id);
                        parser.ReadFrame(header);
                        main.Status.Text = $"Replay: {row[name]}  ·  {start}–{end} s";
                        hud.Reset($"Replay · {row[name]} · Displayed",fps,true);
                    }
                    if (parser.ReadFrame(line) is not { } sample) continue;
                    lines.Add(line);
                    hud.Add(new Sample(0,sample.Presented,sample.Displayed,sample.Dropped));
                    if (sample.Displayed is double ms) main.Plot.Add(ms);
                    else main.Plot.Fault();
                }
                var result = CaptureResult.Analyze(lines,id,fps);
                var peak = result.Displayed.Max(ms=>Math.Abs(ms-1000d/fps));
                var mean = main.Plot.Mean!.Value;
                main.Stats.Text = FormattableString.Invariant($"FPS: {1000/mean:F0}  |  Time: {mean:F2} ms  |  API: Displayed");
                hud.RenderStats();
                if (main.Plot.Stable != hud.Plot.Stable) throw new Exception("Graph states disagree");
                void Render(Window window,string file)
                {
                    var size = new Size(window.Width,window.Height);
                    var root = (FrameworkElement)window.Content;
                    if (root is System.Windows.Controls.Grid grid) grid.Background = window.Background;
                    root.Measure(size);
                    root.Arrange(new Rect(size));
                    root.UpdateLayout();
                    var bitmap = new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(root);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var stream = File.Create(Path.Combine(folder,file));
                    encoder.Save(stream);
                }
                Render(main,"review.png");
                Render(hud,"overlay.png");
                var summary = JsonSerializer.Serialize(new { Source = Path.GetFileName(path), id, fps, start, end,
                    result.Presents,result.Drops,result.DisplayedFps,result.ErrorP99,PeakMs=peak,
                    SpreadMs=result.Displayed.Max()-result.Displayed.Min(),
                    ZeroVariation=result.Displayed.Max()==result.Displayed.Min() && result.Drops==0,
                    LastWindowGreen=main.Plot.Stable },new JsonSerializerOptions { WriteIndented=true });
                File.WriteAllText(Path.Combine(folder,"result.json"),summary);
                Console.WriteLine(folder);
                Console.WriteLine(summary);
                code = 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return code;
    }
}
