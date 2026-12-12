using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace FrameAtTime;

public partial class MainWindow : Window
{
    internal enum Mode { Clock, Direct3D, Profile }
    Mode mode;
    Process? child;
    ConcurrentQueue<(int fps,double ms)> buffer = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    int fps = 120;
    string exe = "", profile = "";
    uint apps;
    int processId;
    bool managed;
    long lastSample;
    readonly string probe = Path.Combine(AppContext.BaseDirectory, "FrameAtTime.Probe.exe");

    public MainWindow()
    {
        InitializeComponent();
        timer.Tick += Refresh;
        Loaded += (_,_) => { Start(Mode.Clock); timer.Start(); };
        Closed += (_,_) => { timer.Stop(); Stop(); };
        StateChanged += (_,_) =>
        {
            if (mode == Mode.Clock)
            {
                if (WindowState == WindowState.Minimized) Stop();
                else if (child == null) Start(Mode.Clock);
            }
        };
    }

    void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Maximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Normal ? WindowState.Maximized : WindowState.Normal;
    void Exit(object sender, RoutedEventArgs e) => Close();
    void TogglePin(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        Pin.Background = Topmost ? new SolidColorBrush(Color.FromRgb(57,57,57)) : Brushes.Transparent;
        Pin.BorderBrush = Topmost ? Brushes.DimGray : (Brush)FindResource("BorderBrush");
    }
    void SelectTarget(object sender, KeyboardFocusChangedEventArgs e) => Target.SelectAll();
    void TargetKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Apply(sender,e);
        if (e.Key == Key.Escape) { Target.Text = fps.ToString(); Keyboard.ClearFocus(); }
    }
    void Apply(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(Target.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int n)
            || ((n < 20 || n > 1000) && !(mode == Mode.Profile && n == 0 && managed)))
        {
            Status.Text = "Enter 20–1000 FPS" + (mode == Mode.Profile && managed ? " or 0 to restore." : ".");
            Target.Focus();
            Target.SelectAll();
            return;
        }
        Keyboard.ClearFocus();
        if (mode == Mode.Profile)
        {
            if (apps > 1 && MessageBox.Show(this,
                $"“{profile}” includes {apps} executables. Change the FPS setting for the entire profile?",
                "Shared NVIDIA profile", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK)
                return;
            try
            {
                Profiles.Change(exe, n, profile, apps);
                SelectProfile(exe, processId, n == 0 ? "Restored" : $"Saved {n} FPS");
            }
            catch (Exception ex) { Error(ex); }
            return;
        }
        fps = Plot.Target = n;
        if (child == null || child.HasExited) { Start(mode); return; }
        try
        {
            child.StandardInput.WriteLine(fps);
            Plot.Reset();
            Label();
        }
        catch (IOException) { Start(mode); }
    }

    void Error(Exception ex) => MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
    static void Item(ContextMenu m, string label, Action action)
    {
        var item = new MenuItem { Header = label };
        item.Click += (_,_) => action();
        m.Items.Add(item);
    }
    static ContextMenu Popup(object button) => new() { PlacementTarget = (Button)button, Placement = PlacementMode.Bottom, VerticalOffset = 4 };

    void Menu(object sender, RoutedEventArgs e)
    {
        var m = Popup(sender);
        Item(m, "Local timing test", () => Start(Mode.Clock));
        Item(m, "Direct3D 11 test", () => Start(Mode.Direct3D));
        Item(m, "Open game executable…", Browse);
        if (mode == Mode.Profile && managed)
            Item(m, "Restore previous NVIDIA limit", () => { Target.Text = "0"; Apply(sender,e); });
        if (mode == Mode.Profile && processId > 0)
            Item(m, child == null ? "Measure with PresentMon" : "Stop measuring",
                () => { if (child == null) MonitorGame(); else SelectProfile(exe,processId); });
        m.Items.Add(new Separator());
        Item(m, "How it works", () => MessageBox.Show(this,
            "Local timing measures a CPU clock. The Direct3D test measures calls to Present in our own window. Both support live changes.\n\nChoose a game with the four tiles. Apply saves a persistent NVIDIA profile by executable name. Restart the game to pick up changes. Use Restore to undo.\n\nExternal games always use the driver. Check the game's policy before enabling optional PresentMon monitoring. No anti-cheat compatibility is guaranteed.",
            Title));
        m.IsOpen = true;
    }

    void Games(object sender, RoutedEventArgs e)
    {
        var m = Popup(sender);
        Item(m, "Open game executable…", Browse);
        try
        {
            foreach (var file in Profiles.SavedGames())
                Item(m, "Saved  ·  " + file, () => SelectProfile(file,0));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Error(ex); }
        m.Items.Add(new Separator());
        var available = new List<(string file,int id)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.Id == Environment.ProcessId || p.MainWindowHandle == IntPtr.Zero ||
                        p.ProcessName.Equals("FrameAtTime.Probe",StringComparison.OrdinalIgnoreCase)) continue;
                    available.Add((p.ProcessName + ".exe",p.Id));
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        foreach (var entry in available.OrderBy(v=>v.file))
            Item(m, $"{entry.file}   ·   {entry.id}", () => SelectProfile(entry.file,entry.id));
        m.IsOpen = true;
    }
    void Browse()
    {
        var dialog = new OpenFileDialog { Filter = "Game executable (*.exe)|*.exe", CheckFileExists = true };
        if (dialog.ShowDialog(this) == true) SelectProfile(dialog.SafeFileName, 0);
    }
    internal void SelectProfile(string file, int id, string? result = null)
    {
        try
        {
            using var p = new Nvidia(file);
            Stop();
            mode = Mode.Profile;
            exe = file;
            processId = id;
            profile = p.Name;
            apps = p.Apps;
            managed = Profiles.Managed(p);
            if (p.Effective is >=20 and <=1000) fps = p.Effective;
            Target.Text = fps.ToString();
            Plot.Target = p.Effective;
            Status.Text = $"NVIDIA profile: {file}";
            Status.ToolTip = p.Name;
            string limit = p.Override switch { null => "inherited", 0 => "off", _ => $"{p.Override} FPS" };
            Stats.Text = $"Limit: {limit}  |  External driver";
            Plot.Reset(result == null ? "Apply saves a per-game limit.\nRestart the game to use it." :
                result + " · Restart the game to take effect.");
        }
        catch (DllNotFoundException) { Error(new NotSupportedException("NVIDIA driver required for external limits.")); }
        catch (Exception ex) { Error(ex); }
    }

    void Label()
    {
        Status.Text = mode == Mode.Clock ? "Timing test: Local clock" : "Limiting: FrameAtTime.Probe.exe";
        Status.ToolTip = mode == Mode.Clock ? "Local CPU timer only" : "Before each Direct3D Present";
        Stats.Text = "Waiting for samples…";
    }
    internal void Start(Mode next)
    {
        Stop();
        mode = next;
        Target.Text = fps.ToString();
        Plot.Target = fps;
        Plot.Reset();
        Label();
        var queue = buffer;
        var flag = mode == Mode.Clock ? "--clock" : "--d3d";
        Launch(probe, $"{flag} {fps}", line =>
        {
            var fields = line.Split(',');
            if (fields.Length == 3 && int.TryParse(fields[0],out var rate) && double.TryParse(fields[2],
                NumberStyles.Float, CultureInfo.InvariantCulture, out var ms)) queue.Enqueue((rate,ms));
        });
    }
    void MonitorGame()
    {
        try
        {
            using var game = Process.GetProcessById(processId);
            if (!(game.ProcessName+".exe").Equals(exe,StringComparison.OrdinalIgnoreCase)) throw new IOException("Select the game again.");
            var location = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                @"NVIDIA Corporation\FrameViewSDK\bin\PresentMon_x64.exe");
            if (!File.Exists(location)) throw new FileNotFoundException("Install NVIDIA FrameView SDK with PresentMon to measure games.");
            var queue = buffer;
            var parser = new PresentCsv(processId);
            Plot.Reset("Waiting for DirectX frames…");
            Stats.Text = "PresentMon  |  Waiting for samples…";
            Launch(location, $"--process_id {processId} --output_stdout --no_console_stats --v1_metrics --terminate_on_proc_exit --session_name FrameAtTime_{Environment.ProcessId}",
                line => { if (parser.Read(line) is double ms) queue.Enqueue((0,ms)); });
        }
        catch (Exception ex) { Error(ex); }
    }
    void Launch(string file, string args, Action<string> read)
    {
        var p = new Process { StartInfo = new ProcessStartInfo(file,args) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true } };
        p.OutputDataReceived += (_,e) => { if (e.Data is string line) read(line); };
        try
        {
            p.Start();
            child = p;
            lastSample = Environment.TickCount64;
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
        }
        catch (Exception ex) { p.Dispose(); child = null; Error(ex); }
    }
    void Stop()
    {
        if (child is not { } p) return;
        child = null;
        buffer = new();
        try
        {
            if (mode == Mode.Profile && !p.HasExited)
            {
                using var stop = Process.Start(new ProcessStartInfo(p.StartInfo.FileName,
                    $"--session_name FrameAtTime_{Environment.ProcessId} --terminate_existing_session")
                    { UseShellExecute = false, CreateNoWindow = true });
                stop?.WaitForExit(1000);
            }
            if (!p.HasExited) p.StandardInput.Close();
            if (!p.WaitForExit(600)) p.Kill();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        finally { p.Dispose(); }
    }
    void Refresh(object? sender,EventArgs e)
    {
        if (child == null) return;
        if (child.HasExited)
        {
            Stop();
            Stats.Text = mode == Mode.Profile ? "PresentMon stopped" : "Test stopped";
            Plot.Reset(mode == Mode.Profile ? "Check ETW permissions and game status." : "Press Apply to restart.");
            return;
        }
        bool changed = false;
        while (buffer.TryDequeue(out var sample))
        {
            if (mode != Mode.Profile && sample.fps != fps) continue;
            if (!double.IsFinite(sample.ms) || sample.ms <= 0) continue;
            Plot.Add(sample.ms);
            changed = true;
        }
        if (!changed)
        {
            if (Environment.TickCount64 - lastSample > 3000 && Plot.Mean != null)
            {
                Plot.Reset("Waiting for frames…");
                Stats.Text = "No recent samples";
            }
            return;
        }
        lastSample = Environment.TickCount64;
        var source = mode switch { Mode.Clock => "QPC (64-bit)", Mode.Direct3D => "D3D11 (64-bit)", _ => "PresentMon" };
        var avg = Plot.Mean!.Value;
        Stats.Text = FormattableString.Invariant($"FPS: {1000/avg:F0}  |  Time: {avg:F2} ms  |  API: {source}");
        Plot.InvalidateVisual();
    }
}
