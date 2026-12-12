using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace FrameAtTime;

public partial class MainWindow
{
    string outputName = "";
    bool automatic;
    long nextLookup;
    (int pid, nint window) candidate;

    void AutoState(bool active, bool waiting = false)
    {
        automatic = active;
        AutoLabel.Text = waiting ? "Cancel" : active ? "Stop Auto" : "Auto FPS";
        AutoButton.Foreground = active ? (Brush)FindResource("ActiveSignal") : Brushes.WhiteSmoke;
        AutoButton.ToolTip = active ? "Stop automatic pacing" : "Automatically adjust paced output for a game window";
    }

    void AutoClick(object sender, RoutedEventArgs e)
    {
        if (automatic) { EndOutput("Auto FPS stopped"); return; }
        if (mode == Mode.Output && !windowWarp)
        {
            try
            {
                child!.StandardInput.WriteLine("A");
                AutoState(true);
                ShowAuto(null);
            }
            catch (IOException) { EndOutput("Output stopped"); }
            return;
        }
        var m = Popup(sender);
        if (mode == Mode.Profile)
            Item(m,"Use " + Path.GetFileName(exe), () => ConfirmAuto(exe,processId));
        Item(m,"Choose game executable…", () =>
        {
            var dialog = new OpenFileDialog { Filter = "Game executable (*.exe)|*.exe", CheckFileExists = true };
            if (dialog.ShowDialog(this) == true) ConfirmAuto(dialog.FileName,0);
        });
        AddWindows(m,ConfirmAuto);
        m.IsOpen = true;
    }

    void ConfirmAuto(string path,int id)
    {
        var source = id == 0 ? $"the next visible window of {path}" : $"{Path.GetFileName(path)} (PID {id})";
        if (MessageBox.Show(this,
            $"Use Windows Graphics Capture for {source}?\n\nAuto adjusts a paced copy to the available frames and your display. The game keeps rendering independently. Use windowed SDR with V-Sync. Capture can add latency and GPU load. Only timing data is saved.\n\nStop Auto ends the session. Apply switches to a fixed output rate.",
            "Auto FPS",MessageBoxButton.OKCancel,MessageBoxImage.Information,MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        try
        {
            if (id == 0) ArmAuto(path);
            else StartOutput(path,id,0,auto:true);
        }
        catch (Exception ex) { Error(ex); }
    }

    internal void ArmAuto(string path)
    {
        Stop();
        mode = Mode.Waiting;
        ShowMeter();
        Remember(path);
        exe = Path.GetFullPath(path);
        candidate = default;
        nextLookup = 0;
        AutoState(true,true);
        Hud.Hide();
        Hud.Reset("Auto FPS · Waiting",0,true);
        Target.IsEnabled = ApplyButton.IsEnabled = false;
        Target.Text = "Auto";
        Status.Text = $"Waiting for {Path.GetFileName(path)}";
        Status.ToolTip = exe;
        Stats.Text = "Auto FPS  ·  Open the game in windowed mode";
        Stats.ToolTip = "Waiting for a visible window with this exact executable path";
        Plot.Target = 0;
        Plot.Reset("You can minimize Frame At Time.\nSelect Cancel to stop waiting.");
    }

    void FindAutoWindow()
    {
        if (Environment.TickCount64 < nextLookup) return;
        nextLookup = Environment.TickCount64 + 1000;
        (int pid, nint window) match = default;
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe));
        foreach (var p in processes)
        {
            using (p)
            {
                try
                {
                    if (p.Id == Environment.ProcessId || p.MainWindowHandle == 0 ||
                        !string.Equals(ExecutablePath.ForPid(p.Id),exe,StringComparison.OrdinalIgnoreCase)) continue;
                    if (match.pid != 0) { match = (-1,0); continue; }
                    match = (p.Id,p.MainWindowHandle);
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
            }
        }
        if (match.pid < 0) { EndOutput("Multiple windows · Choose a PID in Auto FPS"); return; }
        // Require the same window twice to skip transient launch screens.
        if (match.pid != 0 && match == candidate)
        {
            try { StartOutput(exe,match.pid,0,auto:true); }
            catch (Exception ex) { EndOutput(ex.Message); }
        }
        candidate = match;
    }

    void ShowAuto(double? input)
    {
        var source = input is > 0 ? $"{input:0.#} FPS" : "Measuring";
        int step = outputDisplay!.Divisor(fps);
        bool below = input is > 0 && input < outputDisplay.Hertz/step*.97 &&
            (step == 4 || Math.Round(outputDisplay.Hertz/(step+1),MidpointRounding.AwayFromZero) < 20);
        var summary = below ? $"Auto  ·  Below {fps} FPS floor" : $"Auto  ·  {source} → {fps}";
        Status.Text = $"{summary}  ·  {outputName}";
        Hud.SourceLabel.Text = summary;
    }
}
