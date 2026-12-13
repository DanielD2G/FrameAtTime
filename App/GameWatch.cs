using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace FrameAtTime;

public partial class MainWindow
{
    const int LimitId=0x4642;
    [DllImport("user32.dll",EntryPoint="GetForegroundWindow")] static extern nint ForegroundWindow();
    readonly Func<nint> GetForegroundWindow;
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window,out int pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint window,out NativeRect rect);
    [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left,Top,Right,Bottom; }
    readonly DispatcherTimer watch=new() {Interval=TimeSpan.FromMilliseconds(600)};
    readonly HashSet<string> registered=new(StringComparer.OrdinalIgnoreCase);
    bool limitKey;
    static readonly string DisableFile=Path.Combine(Path.GetDirectoryName(GameHistory.DefaultPath)!,"meter.off");
    bool meterEnabled=!File.Exists(DisableFile);
    nint lastWindow, muted, quickWindow;
    int lastPid;
    long retryAt;
    bool quickHidden,previewing;
    Process? meterChild;
    ConcurrentQueue<double> arrivals=new();
    internal bool Watching => meterChild!=null;
    bool PreviewAvailable => Idle || mode==Mode.Profile && panel==null && trace==null && !recording;
    bool CanControl(int pid) => PreviewAvailable ||
        (processId==pid && ((mode==Mode.Output && !windowWarp) || mode==Mode.Tracking && !recording));
    internal bool HasLimitKey => limitKey;
    internal void StartWatcher()
    {
        nint checkedWindow=0;
        int checkedPid=0;
        bool known=false;
        padTimer.Tick+=(_,_)=>PollPad();
        watch.Tick+=(_,_)=>
        {
            var active=GetForegroundWindow();
            GetWindowThreadProcessId(active,out int pid);
            if(active!=checkedWindow || pid!=checkedPid || !known && retryAt<=Environment.TickCount64)
            {
                checkedWindow=active;
                checkedPid=pid;
                known=MatchGame(active,pid,out _);
            }
            if(known && CanControl(pid))
                padTimer.Start();
            else { padTimer.Stop(); DismissPad(); }
            if(!PadOpen) WatchGame();
        };
        watch.Start();
    }

    void SetMeter(bool enabled)
    {
        try
        {
            if(enabled) File.Delete(DisableFile);
            else { Directory.CreateDirectory(Path.GetDirectoryName(DisableFile)!); File.WriteAllText(DisableFile,""); }
            meterEnabled=enabled;
            RefreshHud();
            if(!enabled) StopMeter();
            muted=lastWindow=0;
        }
        catch(Exception ex) { Error(ex); }
    }

    bool MatchGame(nint window,int pid,out string path)
    {
        path="";
        if(pid<=0 || pid==Environment.ProcessId || window==0 || registered.Count==0) return false;
        try
        {
            path=ExecutablePath.ForPid(pid);
            if(!registered.Contains(path)) return false;
            // Splash screens and launchers can make Process.MainWindowHandle stale.
            return GetForegroundWindow()==window;
        }
        catch(Exception ex) when(ex is Win32Exception or InvalidOperationException or ArgumentException) { return false; }
    }

    void WatchGame(bool manual=false)
    {
        if(exiting || !IsEnabled) return;
        var window=GetForegroundWindow();
        GetWindowThreadProcessId(window,out int pid);
        if(quickWindow!=0 && mode==Mode.Output)
        {
            if(window!=quickWindow || quickHidden) Hud.Hide();
            else if(!Hud.IsVisible) { PlaceHud(window); Hud.Show(); Hud.UpdateStats(); }
            return;
        }
        if(!PreviewAvailable || registered.Count==0 || (!manual && !meterEnabled)) return;
        if(window!=lastWindow || pid!=lastPid)
        {
            StopMeter();
            lastWindow=window;
            lastPid=pid;
            muted=0;
            retryAt=0;
            if(!manual) return;
        }
        if(Watching || muted==window || (!manual && Environment.TickCount64<retryAt)) return;
        if(!MatchGame(window,pid,out string path))
        {
            // Do not resolve the same unrelated executable every tick.
            retryAt=Environment.TickCount64+10000;
            return;
        }
        try
        {
            var queue=arrivals=new();
            var launch=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Output.exe"),$"{window} {pid} 0 meter") {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true
            };
            meterChild=Process.Start(launch) ?? throw new IOException("Meter unavailable");
            meterChild.OutputDataReceived+=(_,e)=>{
                if(long.TryParse(e.Data,out long ticks) && ticks>0 && queue.Count<2048) queue.Enqueue(ticks/10000d);
            };
            meterChild.BeginOutputReadLine();
            // A pinned app follows the same registered window as the HUD.
            // History stays separate from the live samples.
            if(Idle)
            {
                if(Home.Selected?.Path.Equals(path,StringComparison.OrdinalIgnoreCase)!=true &&
                    Home.Games.FirstOrDefault(g=>g.Path.Equals(path,StringComparison.OrdinalIgnoreCase)) is { } activeGame)
                    Home.SelectGame(activeGame);
                FollowDisplay(window);
                Plot.Target=0;
                Plot.Reset("Esperando cuadros del juego…");
                Stats.Text="Midiendo la ventana…";
                Stats.ToolTip="FPS de captura de Windows";
                previewing=true;
            }
            Hud.Reset(Path.GetFileNameWithoutExtension(path),0,false);
            Hud.Clear("Esperando cuadros de la ventana");
            Hud.Effects.Text=EffectsFor(path);
            if(mode==Mode.Profile && string.Equals(exe,path,StringComparison.OrdinalIgnoreCase))
            {
                Hud.LimitLabel.Text=Plot.Target>0?$"Perfil {Plot.Target} FPS":"Sin límite de la app";
                Hud.Effects.Text=ProfileEffects();
            }
            PlaceHud(window);
            Hud.Show();
            lastSample=Environment.TickCount64;
            timer.Start();
        }
        catch(Exception ex) when(ex is Win32Exception or IOException or InvalidOperationException)
        {
            StopMeter();
            muted=window;
            Notice.Text=ex.Message;
        }
    }

    void PlaceHud(nint window)
    {
        if(!GetWindowRect(window,out var r)) return;
        var work=System.Windows.Forms.Screen.FromHandle(window).WorkingArea;
        var scale=HwndSource.FromHwnd(new WindowInteropHelper(Hud).EnsureHandle()).CompositionTarget.TransformToDevice;
        double x=Math.Max(r.Left,work.Left)/scale.M11+16;
        double y=Math.Max(r.Top,work.Top)/scale.M22+38;
        Hud.Left=Math.Min(x,work.Right/scale.M11-Hud.Width-12);
        Hud.Top=Math.Min(y,work.Bottom/scale.M22-Hud.Height-12);
    }

    void MeterTick()
    {
        if(meterChild==null) return;
        if(GetForegroundWindow()!=lastWindow || meterChild.HasExited)
        {
            if(GetForegroundWindow()==lastWindow && meterChild.HasExited && meterChild.ExitCode!=0)
            {
                muted=lastWindow;
                Notice.Text="Captura no disponible. Probá Medir FPS.";
            }
            StopMeter();
            return;
        }
        if(previewing && Idle && IsVisible && !Meter.IsVisible)
        {
            Meter.Visibility=Visibility.Visible;
            Home.Visibility=Visibility.Collapsed;
        }
        while(arrivals.TryDequeue(out double interval))
        {
            lastSample=Environment.TickCount64;
            Hud.Add(new Sample(0,interval));
            if(previewing) Plot.Add(interval);
        }
        if(Environment.TickCount64-lastSample>3000 && Hud.Plot.Mean!=null)
        {
            Hud.Clear("Esperando cuadros del juego");
            if(previewing)
            {
                Plot.Reset("Probá el modo ventana o sin bordes.");
                Stats.Text="Sin muestras recientes";
            }
        }
        if(previewing && IsVisible && Plot.Mean is double ms)
        {
            Stats.Text=$"{1000/ms:0.#} FPS    ·    {ms:0.00} ms    ·    Captura";
            Plot.InvalidateVisual();
        }
        Hud.UpdateStats();
        if(Hud.Plot.Mean!=null) Hud.DataSource.Text="Captura · Windows";
        else if(Environment.TickCount64-lastSample>3000) Hud.DataSource.Text="Sin captura · probá modo ventana";
        Hud.Detail.Text=limitKey?"Ctrl + Alt + L   Limitar     ·     L3 + R3 + X   Ajustes":"L3 + R3 + X   Ajustes";
    }

    void StopMeter()
    {
        if(meterChild is not { } p) return;
        meterChild=null;
        if(previewing)
        {
            previewing=false;
            Meter.Visibility=Visibility.Collapsed;
            Home.Visibility=Visibility.Visible;
        }
        Hud.Hide();
        if(PreviewAvailable) timer.Stop();
        try
        {
            p.StandardInput.Close();
            if(!p.WaitForExit(500)) p.Kill();
        }
        catch(Exception ex) when(ex is IOException or Win32Exception or InvalidOperationException) { }
        finally { p.Dispose(); }
    }

    internal void LimitShortcut()
    {
        if(!IsEnabled || exiting) return;
        DismissPad();
        var window=GetForegroundWindow();
        GetWindowThreadProcessId(window,out int pid);
        if(mode==Mode.Output && !windowWarp && pid==processId)
        {
            EndOutput("Límite desactivado");
            lastWindow=0;
            muted=0;
            return;
        }
        if(!MatchGame(window,pid,out string path)) return;
        bool sameProfile=mode==Mode.Profile && path.Equals(exe,StringComparison.OrdinalIgnoreCase) &&
            panel==null && (trace==null || !recording && pid==processId);
        if(!Idle && !sameProfile && !(mode==Mode.Tracking && pid==processId && !recording)) return;
        try
        {
            var preset=SelectedLimit(path);
            StartOutput(path,pid,preset.cap,auto:preset.auto,preferred:window);
            quickWindow=window;
            quickHidden=!meterEnabled;
            RefreshControls();
            PlaceHud(window);
        }
        catch(Exception ex) { Notice.Text=ex.Message; }
    }
}
