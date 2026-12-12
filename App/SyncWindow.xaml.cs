using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;

namespace FrameAtTime;
public partial class SyncWindow : Window
{
    readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromSeconds(1) };
    int index;
    string[] labels=[];
    int? cap, half;
    public int? Selection { get; private set; }

    public SyncWindow()
    {
        InitializeComponent();
        Refresh();
        poll.Tick += (_,_) => Refresh();
        Loaded += (_,_) => poll.Start();
        Closed += (_,_) => poll.Stop();
    }
    void Refresh()
    {
        try
        {
            var screens = Displays.Read();
            if (screens.Count == 0) throw new InvalidOperationException("No active displays");
            index %= screens.Count;
            labels=screens.Select(screen=>screen.ToString()).ToArray();
            var screen = screens[index];
            Monitor.Content = screen.ToString() + (screens.Count > 1 ? "   ⌄" : "");
            Monitor.IsHitTestVisible = screens.Count > 1;
            var v = screen.Vrr;
            State.Text = v?.Description ?? "Unknown";
            State.Foreground = v is { Enabled:true, Active:true } ? Brushes.MediumAquamarine : Brushes.LightGray;
            Details.Text = v == null ? "No VRR status from NVAPI. Verify the display in the driver." :
                $"Requested: {(v.Value.Requested ? "yes" : "no")}   ·   Enabled: {(v.Value.Enabled ? "yes" : "no")}   ·   Panel mode: {(v.Value.Active ? "VRR" : "fixed")}";
            cap = screen.Cap;
            half = screen.Hertz is >= 40 and <= 2000 ? (int)Math.Round(screen.Hertz/2) : null;
            Advice.Text = v switch {
                { Enabled:true, Active:true } => "The driver reports VRR active on this display. Keep the frame rate below the refresh ceiling.",
                { Possible:true } => "Verify G-SYNC in NVIDIA settings. Try fullscreen if windowed mode stays inactive.",
                _ => "Check Adaptive Sync in the display menu and the graphics driver. A cap alone cannot turn on VRR."
            };
            Scope.Text = "The VRR preset leaves 3 FPS below refresh. Choose a rate, then press Apply in the main window.";
            Preset.Content = cap == null ? "No preset" : $"VRR  ·  {cap} FPS";
            Half.Content = half == null ? "No preset" : $"Half  ·  {half} FPS";
            Preset.IsEnabled = cap.HasValue;
            Half.IsEnabled = half.HasValue;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            State.Text = "Unknown";
            Monitor.Content = "Display unavailable";
            Details.Text = ex.Message;
            Half.IsEnabled = Preset.IsEnabled = false;
        }
    }
    void PickDisplay(object sender,RoutedEventArgs e)
    {
        if(labels.Length>1) MainWindow.Choose(Monitor,labels,index,i=>{index=i; Refresh();});
    }
    void ChooseHalf(object sender, RoutedEventArgs e) { Selection = half; DialogResult = true; }
    void ChooseCap(object sender, RoutedEventArgs e) { Selection = cap; DialogResult = true; }

}
