using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FrameAtTime;

public partial class Library : UserControl
{
    internal event Action? GameChanged;
    public Library() => InitializeComponent();
    internal SavedGame? Selected {get; private set;}
    internal GameRun? SelectedRun {get; private set;}
    internal IReadOnlyList<SavedGame> Games {get; private set;}=Array.Empty<SavedGame>();
    internal int Bytes {get; private set;}
    internal void LoadGames(List<SavedGame> games,int bytes,string? focus=null)
    {
        Games=games;
        Bytes=bytes;
        focus??=Selected?.Path;
        SelectGame(games.Find(g=>g.Path.Equals(focus,StringComparison.OrdinalIgnoreCase))??games.FirstOrDefault());
    }
    internal void SelectGame(SavedGame? game)
    {
        Selected=game;
        SelectedRun=null;
        bool empty=game==null || game.Runs.Count==0;
        Dashboard.Visibility=empty?Visibility.Collapsed:Visibility.Visible;
        Empty.Visibility=empty?Visibility.Visible:Visibility.Collapsed;
        if(!empty) SelectRun(game!.Runs[0]);
        GameChanged?.Invoke();
    }
    internal void Guide(bool auto,bool history,bool global)
    {
        bool first=Selected==null;
        Wave.Visibility=first?Visibility.Collapsed:Visibility.Visible;
        EmptyTitle.Text=first?"¿Qué juego querés limitar?":history?"Todavía no hay sesiones guardadas":
            auto?"Límite automático":"Límite fijo";
        EmptyCopy.Text=first?"Seleccioná una ventana abierta o buscá el archivo .exe.":history?
            "El historial aparecerá cuando termine la medición.":auto?
            "Elegí el máximo de FPS y pulsá Aplicar. El límite baja en escenas exigentes y vuelve a subir cuando hay margen.":
            "Escribí los FPS que querés y pulsá Aplicar. Si el juego está cerrado, el límite se activará cuando lo abras.";
        GetStarted.Visibility=first?Visibility.Visible:Visibility.Collapsed;
        if(first && global)
        {
            EmptyTitle.Text="Abrí un juego compatible";
            EmptyCopy.Text="Auto se activa cuando el juego está en primer plano. Si no lo reconoce, añadilo desde acá.";
        }
    }
    void PickSession(object sender,RoutedEventArgs e)
    {
        if(Selected is not { } game) return;
        var menu=MainWindow.Popup(Sessions);
        foreach(var run in game.Runs)
        {
            string kind=run.Mode switch {"Imported"=>"Importada","Measured"=>"Medición","Paced"=>"Fijo","Auto"=>"Auto","Benchmark"=>"Prueba","Limited"=>"Con límite",_=>"Sesión"};
            var item=MainWindow.Item(menu,$"{run.Started.LocalDateTime:dd MMM HH:mm}    ·    {kind}    ·    {run.Fps:0.#} FPS",
                ()=>SelectRun(run),run==SelectedRun?"CheckIcon":null,run.Duration);
            if(run==SelectedRun) item.Foreground=(Brush)FindResource("ActiveSignal");
        }
        menu.IsOpen=true;
    }
    internal void SelectRun(GameRun r)
    {
        SelectedRun=r;
        string source=r.InGame?"Juego":r.Submitted?"Envíos":"Pantalla";
        ChartTitle.Text=(Selected?.Runs.FirstOrDefault()==r?"Última sesión":"Sesión anterior")+"  ·  "+source;
        Date.Text=$"{r.Started.LocalDateTime:dd MMM HH:mm}   ·   {r.Duration}";
        Average.Text=$"{r.Fps:0.#} FPS";
        P99.Text=r.P99>=1000?"P99 ≥ 1 s":$"P99  {r.P99:0.#} ms";
        AutoValue.Text=r.Mode=="Paced"?(r.FixedLimit>0?$"Fijo {r.FixedLimit} FPS":"Límite fijo"):
            r.Target<=0?"":r.Decisions.Length>0?$"Auto {r.Target} FPS":$"Auto sugiere {r.Target} FPS";
        AutoValue.ToolTip=r.Mode=="Paced"?"Las sesiones limitadas no se usan para recomendar FPS.":r.Decisions.Length>0?"Límites de Auto   "+string.Join(" → ",r.Decisions)+" FPS":
            "Límite sugerido por Auto según esta sesión";
        Chart.Run=r;
        Chart.InvalidateVisual();
        Chart.ToolTip=$"{r.Frames:N0} intervalos   ·   {r.Hertz:0.##} Hz   ·   {r.Events} muestras irregulares";
        Sessions.ToolTip=$"Historial   ·   {Selected?.Runs.Count} de 12 sesiones   ·   {Bytes/1024d:0.#} KiB en total";
    }
}

public class TrendGraph : FrameworkElement
{
    internal GameRun? Run;
    protected override void OnRender(DrawingContext dc)
    {
        if(Run is not {Trend.Length:>0} r || ActualWidth<55 || ActualHeight<24) return;
        var line=new SolidColorBrush(Color.FromRgb(76,225,180));
        var grid=new Pen(new SolidColorBrush(Color.FromArgb(34,255,255,255)),1);
        double high=Math.Max(10,Math.Ceiling(r.Trend.Max()*1.08/10)*10);
        double w=ActualWidth-42,h=ActualHeight-16;
        for(int i=0;i<=2;i++)
        {
            double y=8+i*h/2;
            dc.DrawLine(grid,new(39,y),new(ActualWidth,y));
            var text=new FormattedText((high*(2-i)/2).ToString("0"),CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,new Typeface("Segoe UI"),11,Brushes.Silver,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text,new(30-text.Width,y-8));
        }
        int count=Math.Max(2,r.Trend.Length);
        var curve=new StreamGeometry();
        var fill=new StreamGeometry();
        using(var c=curve.Open())
        using(var f=fill.Open())
        {
            f.BeginFigure(new(39,8+h),true,true);
            for(int i=0;i<count;i++)
            {
                var point=new Point(39+w*i/(count-1),8+h*(1-r.Trend[Math.Min(i,r.Trend.Length-1)]/high));
                if(i==0) c.BeginFigure(point,false,false);
                else c.LineTo(point,true,false);
                f.LineTo(point,false,false);
            }
            f.LineTo(new(39+w,8+h),false,false);
        }
        dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb(58,61,220,170),Color.FromArgb(5,61,220,170),90),null,fill);
        dc.DrawGeometry(null,new Pen(line,2){LineJoin=PenLineJoin.Round},curve);
    }
}
