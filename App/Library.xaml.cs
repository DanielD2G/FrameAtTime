using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FrameAtTime;

public partial class Library : UserControl
{
    internal bool Adaptive=true;
    internal event Action? GameChanged;
    public Library() => InitializeComponent();
    internal SavedGame? Selected => (Games.SelectedItem as ListBoxItem)?.Tag as SavedGame;
    internal GameRun? SelectedRun => (Runs.SelectedItem as ListBoxItem)?.Tag as GameRun;
    static readonly Brush Muted=new SolidColorBrush(Color.FromRgb(167,178,174));
    static TextBlock Text(string text,double size,Brush? brush=null) => new() {
        Text=text,FontSize=size,Foreground=brush??Brushes.WhiteSmoke,TextTrimming=TextTrimming.CharacterEllipsis,
        VerticalAlignment=VerticalAlignment.Center
    };
    internal void LoadGames(List<SavedGame> games,int bytes,string? focus=null)
    {
        focus ??= Selected?.Path;
        Games.Items.Clear();
        foreach(var game in games)
        {
            var stack=new StackPanel();
            var title=Text(game.Name,14);
            title.FontWeight=FontWeights.SemiBold;
            stack.Children.Add(title);
            var latest=game.Runs.FirstOrDefault();
            var caption=Text(latest==null ? "Sin sesiones" :
                $"{latest.Fps:0.#} FPS   ·   {game.Runs.Count} {(game.Runs.Count==1?"sesión":"sesiones")}",12,Muted);
            caption.Margin=new Thickness(0,3,0,0);
            stack.Children.Add(caption);
            var entry=new DockPanel();
            entry.Children.Add(new System.Windows.Shapes.Path {
                Data=(Geometry)FindResource("Game"), Style=(Style)FindResource("Symbol"),
                Stroke=(Brush)FindResource("ActiveSignal"), Margin=new Thickness(0,0,10,0)
            });
            entry.Children.Add(stack);
            Games.Items.Add(new ListBoxItem {Content=entry,Tag=game,ToolTip=game.Path,Padding=new Thickness(10,10,10,10)});
        }
        Storage.Text=$"Historial    {bytes/1024d:0.#} KiB";
        Storage.ToolTip="Hasta 64 juegos y 12 sesiones por juego. No incluye los CSV exportados.";
        if(games.Count>0) Games.SelectedIndex=Math.Max(0,games.FindIndex(g=>g.Path.Equals(focus,StringComparison.OrdinalIgnoreCase)));
        else ShowGame();
    }

    void SelectGame(object sender,SelectionChangedEventArgs e) => ShowGame();
    void ShowGame()
    {
        var game=Selected;
        LimitBar.Visibility=game==null?Visibility.Collapsed:Visibility.Visible;
        GameChanged?.Invoke();
        bool noData=game==null || game.Runs.Count==0;
        GameHeading.Visibility=game==null ? Visibility.Collapsed : Visibility.Visible;
        Dashboard.Visibility=noData ? Visibility.Collapsed : Visibility.Visible;
        Empty.Visibility=noData ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text=game==null ? "Tu biblioteca" : "Todavía no hay sesiones";
        EmptyCopy.Text=game==null ? "Añadí el ejecutable del juego para ver los FPS en el HUD y guardar el historial en esta PC." :
            "Abrí el juego y elegí «Medir FPS» para ver el rendimiento sin limitarlo. Activá el límite para registrar cómo se ajusta.";
        GetStarted.Content=game==null ? "Añadir juego" : "Importar CSV…";
        Runs.Items.Clear();
        if(game==null) return;
        GameTitle.Text=game.Name;
        GameTitle.ToolTip=game.Name;
        RunCount.Text=$"{game.Runs.Count} de 12 guardadas";
        GamePath.Text=Path.GetFileName(game.Path);
        GamePath.ToolTip=game.Path;
        foreach(var session in game.Runs)
        {
            var row=new Grid();
            foreach(double w in new[]{1.15,.9,.8,1.12})
                row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(w,GridUnitType.Star)});
            void Cell(int index,string line,Brush? color=null)
            {
                var label=Text(line,13,color);
                Grid.SetColumn(label,index);
                row.Children.Add(label);
            }
            Cell(0,session.Started.LocalDateTime.ToString("dd MMM  HH:mm"));
            Cell(1,session.Mode switch {"Imported"=>"Importada","Measured"=>"Medición","Paced"=>"Fijo",_=>session.Mode},Muted);
            Cell(2,$"{session.Fps:0.#} FPS");
            Cell(3,session.Target<=0?"—":$"{(session.Decisions.Length>0?"Auto":"Est.")}  {session.Target} FPS",
                session.Decisions.Length>0?(Brush)FindResource("ActiveSignal"):Muted);
            Runs.Items.Add(new ListBoxItem {Content=row,Tag=session,ToolTip=$"{session.Started.LocalDateTime:g}   ·   {session.Duration}"});
        }
        if(!noData) Runs.SelectedIndex=0;
    }

    void SelectRun(object sender,SelectionChangedEventArgs e)
    {
        if(SelectedRun is not { } r) return;
        ChartTitle.Text=r.Submitted?"FPS enviados · sin datos de pantalla":"FPS en pantalla";
        Average.Text=r.Fps.ToString("0.00");
        P99.Text=r.P99>=1000?"≥1,000 ms":$"{r.P99:0.##} ms";
        AutoTitle.Text=r.Decisions.Length>0?"Último límite Auto":r.Target>0?"Auto sugerido":"Sin estimación";
        AutoValue.Text=r.Target>0?$"{r.Target} FPS":"—";
        TimelineLabel.Text=$"{r.Frames:N0} intervalos   ·   {r.Hertz:0.##} Hz   ·   {r.Duration}";
        Decision.Text=r.Decisions.Length>0 ? "Auto   "+string.Join("  →  ",r.Decisions)+" FPS" :
            r.Target<=0 ? "La estimación requiere dos segundos de datos y conocer la frecuencia del monitor." :
            "Estimación de esta sesión. Los límites de FPS activos pueden afectar el resultado.";
        AutoInfo.ToolTip=Decision.ToolTip=r.Decisions.Length>0 ? "Últimos ocho límites elegidos por Auto." :
            "Estimación a partir de hasta 120 segundos de datos de entrada.";
        Chart.Run=r;
        Chart.InvalidateVisual();
        Chart.ToolTip=$"{r.Events} muestras omitidas o irregulares. Cada punto resume un intervalo.";
    }
}

public class TrendGraph : FrameworkElement
{
    internal GameRun? Run;
    protected override void OnRender(DrawingContext dc)
    {
        if(Run is not {Trend.Length:>0} r || ActualWidth<55 || ActualHeight<24) return;
        var line=new SolidColorBrush(Color.FromRgb(76,225,180));
        var grid=new Pen(new SolidColorBrush(Color.FromRgb(45,54,61)),1);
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
