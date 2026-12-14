using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Runtime.InteropServices;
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
        if(!separate) StartWatcher();
        return true;
    }

    ContextMenu? trayMenu;
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint window);

    ContextMenu TrayMenu()
    {
        var menu=new ContextMenu {Placement=PlacementMode.MousePoint};
        Item(menu,!Idle?"Ver historial":"Abrir Frame At Time",()=>Restore(true),"LibraryIcon");
        if(watch.IsEnabled)
        {
            var toggle=Item(menu,"Auto global",()=>SetGlobalAuto(!globalEnabled),"Game");
            toggle.IsCheckable=true;
            toggle.IsChecked=globalEnabled;
            toggle.ToolTip=GlobalAuto.ToolTip;
        }
        if(!Idle)
        {
            Item(menu,"Ver en vivo",()=>{ Restore(false); ShowMeter(); },"Pulse");
            if(quickWindow==0 && mode!=Mode.Waiting) Item(menu,Hud.IsVisible?"Ocultar HUD":"Mostrar HUD",ToggleOverlay,"Screen",HasShortcut?"Ctrl + Alt + F":"Ocupado");
            Item(menu,"Detener sesión",()=>StopForLaunch("Sesión detenida"),"Power");
        }
        else Switch(menu,"Mostrar HUD en los juegos",meterEnabled,()=>SetMeter(!meterEnabled),"Pulse");
        menu.Items.Add(new Separator());
        Item(menu,updates?.Pending==true?"Salir y actualizar":"Salir de Frame At Time",Quit,"Power");
        return menu;
    }

    internal ContextMenu OpenTrayMenu()
    {
        if(trayMenu!=null) trayMenu.IsOpen=false;
        var menu=trayMenu=TrayMenu();
        menu.Opened+=(_,_)=>{
            if(PresentationSource.FromVisual(menu) is HwndSource source) SetForegroundWindow(source.Handle);
        };
        menu.Closed+=(_,_)=>{ if(trayMenu==menu) trayMenu=null; };
        menu.IsOpen=true;
        return menu;
    }

    internal void CreateTray()
    {
        tray=new Forms.NotifyIcon {
            Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application,
            Text="Frame At Time", Visible=true
        };
        tray.MouseClick+=(_,e)=>{
            if(!IsEnabled || exiting) return;
            if(e.Button==Forms.MouseButtons.Left) Restore(false);
            else if(e.Button==Forms.MouseButtons.Right) OpenTrayMenu();
        };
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
            if(trayMenu!=null) trayMenu.IsOpen=false;
        };
    }

    internal void ToTray() => Hide();

    internal void Restore(bool home)
    {
        if(exiting || !IsEnabled) return;
        if(trayMenu!=null) trayMenu.IsOpen=false;
        Show();
        if(WindowState==WindowState.Minimized) WindowState=WindowState.Normal;
        if(home && !Idle) ShowHome();
        Activate();
    }

    internal void Quit()
    {
        exiting=true;
        Close();
    }
    internal void AllowShutdown() => exiting=true;
}
