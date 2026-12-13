using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;

namespace FrameAtTime;

internal record RtxOptions(int Quality=2, int Factor=1, bool Boost=false, bool Reflex=false)
{
    public string Label => Quality switch {0=>"DLSS Quality",1=>"DLAA",_=>"Native"};
    public bool UsesReflex => Reflex || Boost || Factor>1;
    public string ReflexLabel => Boost?"Boost":UsesReflex?"On":"Off";
    public string Args(int fps) => $"{(Quality switch {0=>"quality",1=>"dlaa",_=>"native"})} {fps} {Factor} {(Boost?1:UsesReflex?0:-1)}";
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
    internal RtxWindow(string name):this(0,new RtxOptions(Quality:0))
    {
        profile=true;
        Title="Perfil DLSS de NVIDIA";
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
            Run.Content=restore?"Restaurar ajustes originales":"Guardar perfil";
            Summary.Text="El juego debe admitir DLSS";
            Explanation.Text="El juego debe tener la función activa. Reinicialo al guardar. Original restaura los valores anteriores a tu primer cambio.";
            return;
        }
        Quality.Content=Options.Label+"    ⌄";
        Latency.Content=Options.ReflexLabel+"    ⌄";
        Latency.ToolTip=Options.Factor>1?"Frame Generation requiere Reflex. Apagá la generación antes de desactivar Reflex.":"Solo para esta prueba";
        Generation.Content=(Options.Factor==1?"Off":$"{Options.Factor}×")+"    ⌄";
        Run.IsEnabled=RtxOptions.Installed;
        Summary.Text=Run.IsEnabled ? $"Render {fps} FPS   ·   Salida solicitada {fps*Options.Factor} FPS" : "Falta el paquete RTX";
        Explanation.Text=!Run.IsEnabled ? "Instalá el paquete opcional de NVIDIA según el README." :
            "Solo afecta a la escena de prueba. El gráfico sigue los cuadros renderizados." +
            (Options.Factor>1 ? " Mantené la escena en primer plano. A 120 Hz probá "+(120/Options.Factor)+" FPS con este multiplicador." : "");
    }
    void PickQuality(object sender,RoutedEventArgs args) =>
        MainWindow.Choose(Quality,profile?["Original","Quality","DLAA","Balanced","Performance"]:["DLSS Quality","DLAA","Native"],
            Options.Quality,i=>{ Options=Options with {Quality=i}; UpdateLabels(); });
    void PickLatency(object sender,RoutedEventArgs args)
    {
        int offset=Options.Factor>1?1:0;
        MainWindow.Choose(Latency,offset==1?["On","Boost"]:["Off","On","Boost"],
            (Options.Boost?2:Options.UsesReflex?1:0)-offset,
            i=>{ Options=Options with {Reflex=i+offset>0,Boost=i+offset==2}; UpdateLabels(); });
    }
    void PickFrames(object sender,RoutedEventArgs args) =>
        MainWindow.Choose(Generation,[profile?"Original":"Off","2×","3×","4×","5×","6×"],Options.Factor-1,
            i=>{ Options=Options with {Factor=i+1}; UpdateLabels(); });
    void Start(object sender,RoutedEventArgs args) => DialogResult=true;
}
