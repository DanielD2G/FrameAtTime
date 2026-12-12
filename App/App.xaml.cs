global using System;
global using System.Linq;
global using System.Threading;
using System.Windows;
namespace FrameAtTime;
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
        if (MainWindow == null) new MainWindow().Show();
    }
}
