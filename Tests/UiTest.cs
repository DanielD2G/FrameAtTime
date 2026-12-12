using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using FrameAtTime;

static class UiTest
{
    [DllImport("user32.dll")]
    static extern bool PostMessageW(nint hwnd, int message, nint wParam, nint lParam);
    public static int Run(int externalPid=0,string? replay=null)
    {
        int result = 1;
        var thread = new Thread(() =>
        {
            var app = new App();
            app.InitializeComponent();

            var win = new MainWindow { ShowActivated = false };
            win.Loaded += async (_,_) =>
            {
                try
                {
                    void Assert(bool test)
                    {
                        if (!test) throw new Exception(win.Status.Text + " / " + win.Stats.Text);
                    }
                    void Capture(string name,Window? target = null)
                    {
                        target ??= win;
                        target.UpdateLayout();
                        var bitmap = new RenderTargetBitmap((int)target.ActualWidth,(int)target.ActualHeight,
                            96,96,System.Windows.Media.PixelFormats.Pbgra32);
                        bitmap.Render(target);
                        var image = new PngBitmapEncoder();
                        image.Frames.Add(BitmapFrame.Create(bitmap));
                        using var output = File.Create(Path.Combine(AppContext.BaseDirectory,name + ".png"));
                        image.Save(output);
                    }
                    void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (replay != null)
                    {
                        win.ReplayFile(replay);
                        await Task.Delay(14000);
                        int before = win.Hud.Frames;
                        Assert(before > 100 && win.Hud.IsVisible && !win.ApplyButton.IsEnabled);
                        Capture("overlay-replay",win.Hud);
                        win.ToggleOverlay();
                        await Task.Delay(1000);
                        Assert(win.Hud.Frames > before && !win.Hud.IsVisible);
                        win.ToggleOverlay();
                        Console.WriteLine($"Replayed {win.Hud.Frames} presents. {win.Hud.Detail.Text}");
                        result = 0;
                        return;
                    }
                    if (externalPid != 0)
                    {
                        win.SelectProfile(ExecutablePath.ForPid(externalPid),externalPid);
                        win.MonitorGame(true);
                        win.WindowState = WindowState.Minimized;
                        await Task.Delay(14000);
                        Console.WriteLine($"Samples after 14 s: {win.Hud.Frames} · {win.Stats.Text}");
                        Capture("overlay-game",win.Hud);
                        int n = win.Hud.Frames;
                        await Task.Delay(24500);
                        Capture("overlay-result",win.Hud);
                        Console.WriteLine($"Final: {win.Hud.Frames} · {win.Status.Text} · {win.Stats.Text} · {win.Stats.ToolTip}");
                        Assert(n > 20 && win.Hud.Frames > n && win.Hud.IsVisible && win.Stats.Text.StartsWith("Dropped"));
                        result = 0;
                        return;
                    }
                    await Task.Delay(2000);
                    Assert(win.Plot.Mean is > 7 and < 10);
                    Capture("clock");
                    Click(win.Pin);
                    Assert(win.Topmost);
                    win.Start(MainWindow.Mode.Direct3D);
                    await Task.Delay(2400);
                    Assert(win.Plot.Mean is > 7 and < 10);
                    Capture("d3d11");
                    Assert(win.HasShortcut && win.Hud.IsVisible && win.Hud.Frames > 100);
                    Capture("overlay",win.Hud);
                    int previous = win.Hud.Frames;
                    var hwnd = new WindowInteropHelper(win).Handle;
                    Assert(PostMessageW(hwnd,0x312,0x4641,0));
                    await Task.Delay(350);
                    Assert(!win.Hud.IsVisible && win.Hud.Frames > previous);
                    Assert(PostMessageW(hwnd,0x312,0x4641,0));
                    await Task.Delay(120);
                    Assert(win.Hud.IsVisible);
                    win.Target.Text = "0";
                    Click(win.ApplyButton);
                    Assert(win.Status.Text.StartsWith("Enter"));
                    win.Target.Text = "60";
                    Click(win.ApplyButton);
                    await Task.Delay(1600);
                    Assert(win.Plot.Mean is > 16 and < 18);
                    Capture("live");
                    Capture("overlay-change",win.Hud);
                    win.Start(MainWindow.Mode.Warp);
                    await Task.Delay(2300);
                    Assert(win.Plot.Mean is > 15 and < 19);
                    Capture("warp");
                    var sync = new SyncWindow {Owner=win};
                    sync.ContentRendered += (_,_) =>
                    {
                        Capture("sync",sync);
                        if (sync.Preset.IsEnabled) Click(sync.Preset);
                        else sync.Close();
                    };
                    Assert(sync.ShowDialog() == true && sync.Selection == Displays.Read().First().Cap);
                    win.SelectProfile("FrameAtTime.Probe.exe",0);
                    await Task.Delay(300);
                    Assert(win.Plot.Mean == null && win.Status.Text.StartsWith("NVIDIA profile"));
                    Capture("profile");
                    Console.WriteLine("WPF, D3D11, live 120 to 60 and profile selection passed.");
                    result = 0;
                }
                catch (Exception ex) { Console.Error.WriteLine(ex); }
                finally { win.Close(); }
            };
            app.Run(win);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result;
    }
}
