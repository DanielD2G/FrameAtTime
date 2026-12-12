using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using FrameAtTime;

static class UiTest
{
    public static int Run()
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
                    void Capture(string name)
                    {
                        win.UpdateLayout();
                        var bitmap = new RenderTargetBitmap((int)win.ActualWidth,(int)win.ActualHeight,
                            96,96,System.Windows.Media.PixelFormats.Pbgra32);
                        bitmap.Render(win);
                        var image = new PngBitmapEncoder();
                        image.Frames.Add(BitmapFrame.Create(bitmap));
                        using var output = File.Create(Path.Combine(AppContext.BaseDirectory,name + ".png"));
                        image.Save(output);
                    }
                    void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Task.Delay(2000);
                    Assert(win.Plot.Mean is > 7 and < 10);
                    Capture("clock");
                    Click(win.Pin);
                    Assert(win.Topmost);
                    win.Start(MainWindow.Mode.Direct3D);
                    await Task.Delay(2400);
                    Assert(win.Plot.Mean is > 7 and < 10);
                    Capture("d3d11");
                    win.Target.Text = "0";
                    Click(win.ApplyButton);
                    Assert(win.Status.Text.StartsWith("Enter"));
                    win.Target.Text = "60";
                    Click(win.ApplyButton);
                    await Task.Delay(1600);
                    Assert(win.Plot.Mean is > 16 and < 18);
                    Capture("live");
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
