using System.Windows;

namespace FrameAtTime;
internal record WarpOptions(int Fov,int Counts,int Delay,bool Cursor=false)
{
    public string Args => $" {Fov} {Counts} {Delay}"+(Cursor?" cursor":"");
}
public partial class WarpWindow : Window
{
    internal WarpOptions? Options {get;private set;}
    bool cursor;
    void SwitchInput(object sender,RoutedEventArgs args)
    {
        cursor=!cursor;
        MouseMode.Content=cursor?"Cursor in window   ›":"Relative mouse   ›";
        Units.Text=cursor?"Cursor pixels per full turn":"Mouse counts per full turn";
    }
    internal WarpWindow(string title)
    {
        InitializeComponent();
        SourceName.Text=title;
    }
    void Start(object sender,RoutedEventArgs args)
    {
        if(int.TryParse(Fov.Text,out int fov) && fov is >=50 and <=140 &&
            int.TryParse(Counts.Text,out int counts) && counts is >=720 and <=360000 &&
            int.TryParse(Latency.Text,out int delay) && delay is >=0 and <=60)
        {
            Options=new(fov,counts,delay,cursor);
            DialogResult=true;
        }
        else Help.Text="Enter 50–140 degrees, 720–360000 counts and 0–60 ms.";
    }
}
