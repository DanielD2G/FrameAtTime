global using System;
global using System.Linq;
global using System.Threading;
using System.Windows;
using Velopack;
namespace FrameAtTime;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // The elevated PresentMon worker never handles installation or updates.
        if (args.FirstOrDefault() != "--stream")
            VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.FirstOrDefault() == "--stream")
        {
            int code;
            try { code = LiveTrace.Run(e.Args); }
            catch (Exception) { code = 1; }
            Shutdown(code);
            return;
        }
        if (MainWindow == null)
        {
            var window = new MainWindow(new GameHistory(GameHistory.DefaultPath));
            if(!window.InitializeDesktop(e.Args.Contains("--new-window"))) { Shutdown(); return; }
            SessionEnding+=(_,_)=>window.AllowShutdown();
            window.Show();
            window.StartUpdates();
        }
    }
}
