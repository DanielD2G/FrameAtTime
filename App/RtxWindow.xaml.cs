using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;

namespace FrameAtTime;

internal record RtxOptions(int Quality=0, int Factor=1, bool Boost=false)
{
    public string Label => Quality switch {0=>"DLSS Quality",1=>"DLAA",_=>"Native"};
    public string Args(int fps) => $"{(Quality switch {0=>"quality",1=>"dlaa",_=>"native"})} {fps} {Factor} {(Boost?1:0)}";
    static string Bundled => Path.Combine(AppContext.BaseDirectory,"RTX","FrameAtTime.RTX.exe");
    static string Runtime => File.Exists(Path.Combine(AppContext.BaseDirectory,"sq.version"))
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FrameAtTime","Streamline","2.14.16","RTX")
        : Path.Combine(AppContext.BaseDirectory,"RTX");
    public static bool Installed => File.Exists(Bundled) &&
        new[]{"sl.interposer","sl.common","sl.pcl","sl.reflex","sl.dlss","sl.dlss_g","nvngx_dlss","nvngx_dlssg"}
            .All(dll=>File.Exists(Path.Combine(Runtime,dll+".dll")));
    public static string PrepareProgram()
    {
        // Launch the current helper beside its matching optional DLLs.
        string path = Path.Combine(Runtime,Path.GetFileName(Bundled));
        if (path != Bundled) File.Copy(Bundled,path,true);
        return path;
    }
}

internal sealed class RtxStats
{
    readonly Queue<int> reports=new();
    public int Rendered {get; private set;}
    public long Presented {get; private set;}
    public int Width {get; private set;}
    public int Height {get; private set;}
    public string? Failure {get;private set;}
    public double Ratio => reports.Count>0 ? reports.Average() : 0;
    int rate;
    public Sample? Read(string line)
    {
        if(line.StartsWith("error,")) { Failure=line[6..]; return null; }
        var f=line.Split(',');
        if(f.Length!=6 || !int.TryParse(f[0],out int fps) || fps is <20 or >1000 ||
            !double.TryParse(f[2],CultureInfo.InvariantCulture,out var ms) || !double.IsFinite(ms) || ms<=0 ||
            !int.TryParse(f[3],out int count) || count<0 ||
            !int.TryParse(f[4],out int w) || w is <=0 or >1280 ||
            !int.TryParse(f[5],out int h) || h is <=0 or >720) return null;
        if(rate!=fps) { reports.Clear(); rate=fps; }
        reports.Enqueue(count);
        if(reports.Count>60) reports.Dequeue();
        Width=w; Height=h;
        Rendered++;
        Presented+=count;
        return new Sample(fps,ms);
    }
}

public partial class RtxWindow : Window
{
    internal RtxOptions Options {get; private set;}
    readonly int fps;
    readonly bool profile;
    internal RtxWindow(string name):this(0,new RtxOptions())
    {
        profile=true;
        Title="DLSS driver settings";
        Subtitle.Text=name;
        ReflexLabel.Visibility=Latency.Visibility=Visibility.Collapsed;
        ReflexRow.Height=new GridLength(0);
        UpdateLabels();
    }
    internal RtxWindow(int rate,RtxOptions options)
    {
        InitializeComponent();
        fps=rate;
        Options=options;
        UpdateLabels();
    }
    void UpdateLabels()
    {
        if(profile)
        {
            Quality.Content=new[]{"Original","Quality","DLAA","Balanced","Performance"}[Options.Quality]+"    ⌄";
            Generation.Content=(Options.Factor==1?"Original":$"{Options.Factor}×")+"    ⌄";
            bool restore=Options.Quality==0 && Options.Factor==1;
            Run.IsEnabled=!restore || DlssProfiles.Managed(Subtitle.Text);
            Run.Content=restore?"Restore original DLSS settings":"Save game profile";
            Summary.Text="Requires in-game DLSS support";
            Explanation.Text="Enable the corresponding feature in the game and restart after saving. Original restores the setting saved before your first change.";
            return;
        }
        Quality.Content=Options.Label+"    ⌄";
        Latency.IsChecked=Options.Boost;
        Generation.Content=(Options.Factor==1?"Off":$"{Options.Factor}×")+"    ⌄";
        Run.IsEnabled=RtxOptions.Installed;
        Summary.Text=Run.IsEnabled ? $"Render {fps} FPS   ·   Requested output {fps*Options.Factor} FPS" : "RTX package missing";
        Explanation.Text=!Run.IsEnabled ? "Install the optional NVIDIA runtime. See README for setup." :
            "Runs our own scene. Apply changes the FPS limit. The graph tracks rendered frames." +
            (Options.Factor>1 ? " Keep the scene focused. For a 120 Hz display, try "+(120/Options.Factor)+" FPS with this multiplier." : "");
    }
    void PickQuality(object sender,RoutedEventArgs args) =>
        MainWindow.Choose(Quality,profile?["Original","Quality","DLAA","Balanced","Performance"]:["DLSS Quality","DLAA","Native"],
            Options.Quality,i=>{ Options=Options with {Quality=i}; UpdateLabels(); });
    void ToggleBoost(object sender,RoutedEventArgs args) { Options=Options with {Boost=Latency.IsChecked==true}; UpdateLabels(); }
    void PickFrames(object sender,RoutedEventArgs args) =>
        MainWindow.Choose(Generation,[profile?"Original":"Off","2×","3×","4×","5×","6×"],Options.Factor-1,
            i=>{ Options=Options with {Factor=i+1}; UpdateLabels(); });
    void Start(object sender,RoutedEventArgs args) => DialogResult=true;
}
