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
        if (MainWindow == null) new MainWindow().Show();
    }
}
