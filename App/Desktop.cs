using System.Windows;
using Forms = System.Windows.Forms;

namespace FrameAtTime;

public partial class MainWindow
{
    Forms.NotifyIcon? tray;
    bool exiting;
    EventWaitHandle? activation;
    RegisteredWaitHandle? wait;
    internal bool InitializeDesktop(bool separate)
    {
        if (!separate)
        {
            activation=new EventWaitHandle(false,EventResetMode.AutoReset,
                @"Local\FrameAtTime_ShowHome_v1",out bool first);
            if(!first)
            {
                activation.Set();
                activation.Dispose();
                return false;
            }
            wait=ThreadPool.RegisterWaitForSingleObject(activation,
                (_,_)=>Dispatcher.BeginInvoke(()=>Restore(true)),null,Timeout.Infinite,false);
        }
        CreateTray();
        return true;
    }

    internal void CreateTray()
    {
        var context=new Forms.ContextMenuStrip();
        context.Items.Add("Open library",null,(_,_)=>Restore(true));
        context.Items.Add("Show meter",null,(_,_)=>{ Restore(false); OpenMeter(); });
        var overlay=context.Items.Add("Toggle overlay",null,(_,_)=>ToggleOverlay());
        var stop=context.Items.Add("Stop session",null,(_,_)=>EndOutput("Session stopped"));
        context.Items.Add(new Forms.ToolStripSeparator());
        var quit=context.Items.Add("Exit Frame At Time",null,(_,_)=>Quit());
        context.Opening+=(_,_)=>{
            overlay.Enabled=mode!=Mode.Idle;
            stop.Enabled=mode!=Mode.Idle;
            quit.Text=updates?.Pending==true?"Exit and update":"Exit Frame At Time";
        };
        tray=new Forms.NotifyIcon {
            Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application,
            Text="Frame At Time", ContextMenuStrip=context, Visible=true
        };
        tray.MouseClick+=(_,e)=>{ if(e.Button==Forms.MouseButtons.Left) Restore(false); };
        StateChanged+=(_,_)=> {
            if(WindowState==WindowState.Minimized)
                Dispatcher.BeginInvoke(()=>{ if(!exiting && WindowState==WindowState.Minimized) ToTray(); });
        };
        Closing+=(_,e)=>{ if(!exiting) { e.Cancel=true; ToTray(); } };
        Closed+=(_,_)=>{
            wait?.Unregister(null);
            activation?.Dispose();
            tray.Visible=false;
            tray.Icon?.Dispose();
            tray.Dispose();
            context.Dispose();
        };
    }

    internal void ToTray()
    {
        if(mode==Mode.Clock && !Hud.IsVisible) { Stop(); timer.Stop(); }
        Hide();
    }

    internal void Restore(bool home)
    {
        if(exiting) return;
        Show();
        if(WindowState==WindowState.Minimized) WindowState=WindowState.Normal;
        if(home || Home.Visibility==Visibility.Visible) ShowHome();
        else if(mode==Mode.Clock && child==null) Start(Mode.Clock);
        Activate();
    }

    internal void Quit()
    {
        exiting=true;
        Close();
    }
    internal void AllowShutdown() => exiting=true;
}
