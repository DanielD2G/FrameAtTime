using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FrameAtTime;

internal sealed class Prompt : Window
{
    readonly StackPanel body=new();
    internal Prompt(Window owner,string title)
    {
        Owner=owner;
        Title=title;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Style=(Style)owner.FindResource("Dialog");
        Content=body;
    }

    internal static void Info(Window owner,string title,string message) =>
        new Prompt(owner,title).ShowMessage(message,null);
    internal static bool Confirm(Window owner,string title,string message,string accept) =>
        new Prompt(owner,title).ShowMessage(message,accept);

    internal bool ShowMessage(string message,string? accept)
    {
        var text=new TextBlock {Text=message,TextWrapping=TextWrapping.Wrap,LineHeight=21,
            Foreground=new SolidColorBrush(Color.FromRgb(218,218,218))};
        body.Children.Add(new ScrollViewer {MaxHeight=340,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=text});
        var actions=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,20,0,0)};
        if(accept!=null)
        {
            var cancel=new Button { Content="Cancel",Width=90,IsCancel=true,Margin=new Thickness(0,0,8,0) };
            actions.Children.Add(cancel);
            Loaded+=(_,_)=>cancel.Focus();
        }
        var ok=new Button {Content=accept??"Done",MinWidth=100,Padding=new Thickness(12,0,12,0),
            Style=(Style)FindResource("Primary"),IsDefault=accept==null};
        if(accept=="Remove") ok.Background=(Brush)FindResource("Danger");
        ok.Click+=(_,_)=>DialogResult=true;
        actions.Children.Add(ok);
        body.Children.Add(actions);
        return ShowDialog()==true;
    }
}
