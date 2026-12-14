using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace FrameAtTime;

// Direct3D is used by desktop apps too. Require positive game evidence before
// asking the limiter to check compatibility or open a session.
internal static class GameDetection
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int GetClassName(nint window,StringBuilder name,int size);

    internal static bool Recognized(string path,int pid,nint window,bool registered)
    {
        var name=Path.GetFileNameWithoutExtension(path);
        if(!path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) ||
           name.Contains("launcher",StringComparison.OrdinalIgnoreCase) ||
           name.Contains("crashreport",StringComparison.OrdinalIgnoreCase) ||
           name.EndsWith("helper",StringComparison.OrdinalIgnoreCase) ||
           name.EndsWith("updater",StringComparison.OrdinalIgnoreCase)) return false;
        var type=new StringBuilder(256);
        GetClassName(window,type,type.Capacity);
        string windowClass=type.ToString();
        if(windowClass=="#32770" || windowClass.StartsWith("Chrome_WidgetWin",StringComparison.Ordinal)) return false;
        if(registered) return true;
        try { using var stream=new PresentStream(pid,window); return true; }
        catch(FileNotFoundException) { }

        var folder=Path.GetDirectoryName(path)!;
        if(windowClass=="UnityWndClass" && File.Exists(Path.Combine(folder,"UnityPlayer.dll")) ||
           windowClass=="UnrealWindow" && name.EndsWith("-Win64-Shipping",StringComparison.OrdinalIgnoreCase))
            return true;

        // Windows may only add a match after the game has started. Read exact
        // executable paths, never a whole install directory or just a basename.
        using var games=Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
        if(games==null) return false;
        foreach(string key in games.GetSubKeyNames())
        {
            using var game=games.OpenSubKey(key);
            if(game?.GetValue("MatchedExeFullPath") is string match &&
               path.Equals(match,StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}

public partial class MainWindow
{
    bool globalEnabled,globalSession,globalBusy;
    readonly Dictionary<int,(DateTime started,bool protectedGame)> pausedGames=new();
    (int pid,nint window) globalCandidate;
    long globalRetry,protectionCheck;
    int globalRevision;

    void GlobalAutoClick(object sender,RoutedEventArgs e) => SetGlobalAuto(GlobalAuto.IsChecked==true);

    void SetGlobalAuto(bool enabled)
    {
        string? failure=null;
        try
        {
            if(enabled)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(globalFile)!);
                File.WriteAllText(globalFile,"");
            }
            else File.Delete(globalFile);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            // A settings error must never prevent an immediate stop.
            failure="No se pudo guardar Auto global · "+ex.Message;
            enabled=false;
        }
        GlobalAuto.IsChecked=enabled;
        globalEnabled=enabled;
        pausedGames.Clear();
        ResetGlobalCandidate();
        if(enabled && Idle) StopMeter();
        if(!enabled && globalSession) EndOutput("Auto global desactivado");
        else if(Idle) RefreshControls();
        if(failure!=null) Notice.Text=failure;
    }

    void PauseLaunch(int pid,bool protectedGame=false)
    {
        // Ignore this launch even through Alt+Tab. A reused PID is a new launch.
        try
        {
            using var game=Process.GetProcessById(pid);
            pausedGames[pid]=(game.StartTime,protectedGame);
        }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or Win32Exception) { }
    }

    void StopForLaunch(string message)
    {
        if(globalEnabled && outputSession is { } session) PauseLaunch(session.Id);
        EndOutput(message);
    }

    void ResetGlobalCandidate()
    {
        globalCandidate=default;
        globalRevision++;
    }

    bool CanStartGlobal => globalEnabled && (Idle || globalSession) && !exiting && IsEnabled && !PadOpen;

    async void WatchGlobal(nint window,int pid)
    {
        if(!globalEnabled || exiting || globalBusy) return;
        long now=Environment.TickCount64;
        if(globalSession && outputSession is { } active && now>=protectionCheck)
        {
            protectionCheck=now+5000;
            globalBusy=true;
            try { await Task.Run(()=>Injector.CheckGlobalGame(active.Id,active.Window,active.Path)); }
            catch(Exception ex)
            {
                if(globalSession && outputSession==active)
                {
                    // A game can replace its window during loading. Only a positive
                    // protection signal excludes all future windows of that launch.
                    if(ex is Injector.ProtectedGameException) PauseLaunch(active.Id,protectedGame:true);
                    EndOutput(ex.Message);
                }
            }
            finally { globalBusy=false; }
            return;
        }
        if(!CanStartGlobal || window==0 || pid<=0 || pid==Environment.ProcessId ||
            globalSession && window==quickWindow)
        {
            globalCandidate=default;
            return;
        }
        if(globalCandidate!=(pid,window))
        {
            globalCandidate=(pid,window);
            globalRetry=now+1200; // Skip transient focus and splash windows.
            return;
        }
        if(now<globalRetry) return;
        globalRetry=now+15000;
        globalBusy=true;
        int revision=globalRevision;
        bool Current() => revision==globalRevision && CanStartGlobal && GetForegroundWindow()==window &&
            GetWindowThreadProcessId(window,out int owner)!=0 && owner==pid;
        bool recognized=false;
        OutputSession? pending=null;
        try
        {
            using var game=Process.GetProcessById(pid);
            if(pausedGames.TryGetValue(pid,out var paused) && game.StartTime==paused.started) return;
            pausedGames.Remove(pid);
            var path=ExecutablePath.ForPid(pid);
            bool known=registered.Contains(path);
            recognized=await Task.Run(()=>GameDetection.Recognized(path,pid,window,known));
            if(!recognized || !Current()) return;
            await Task.Run(()=>Injector.CheckGlobalGame(pid,window,path));
            if(!Current() || game.HasExited) return;

            int cap=autoCaps.GetValueOrDefault(path);
            if(Idle && Home.Selected?.Path.Equals(path,StringComparison.OrdinalIgnoreCase)==true &&
                SelectedLimit(path) is { auto:true, cap:>0 } preset) cap=preset.cap;
            pending=await Task.Run(()=>OpenOutput(path,pid,cap,true,window));
            if(!Current() || game.HasExited || !pending.Stream.Connected) return;
            BeginOutput(pending,global:true);
            pending=null;
            protectionCheck=Environment.TickCount64+5000;
        }
        catch(FileNotFoundException)
        {
            // The game can have a window before its renderer is ready.
            if(Current()) globalRetry=Environment.TickCount64+3000;
        }
        catch(Exception ex)
        {
            if(revision==globalRevision && ex is Injector.ProtectedGameException) PauseLaunch(pid,protectedGame:true);
            if(recognized && Current() && Idle) Notice.Text="Auto global · "+ex.Message;
        }
        finally
        {
            if(pending!=outputSession) pending?.Dispose();
            globalBusy=false;
        }
    }
}
