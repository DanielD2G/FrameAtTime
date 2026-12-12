using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Threading.Tasks;

namespace FrameAtTime;

public partial class FilePicker : Window
{
    internal record Entry(string Name,string FullName,bool Folder);
    readonly string extension;
    readonly bool multiple;
    string folder="";
    int request;
    Entry[] contents=[];
    internal string[] Files {get;private set;}=[];
    static string? lastGame,lastCsv;
    internal static string[] Pick(Window owner,string extension,bool multiple=false)
    {
        var dialog=new FilePicker(extension,multiple){ Owner=owner };
        return dialog.ShowDialog()==true ? dialog.Files : [];
    }
    internal FilePicker(string ext,bool multi=false,string? initial=null)
    {
        InitializeComponent();
        extension=ext;
        multiple=multi;
        Title=ext==".exe"?"Choose a game":"Open PresentMon CSV";
        Entries.SelectionMode=multi?SelectionMode.Extended:SelectionMode.Single;
        string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string captures=Path.Combine(Path.GetDirectoryName(GameHistory.DefaultPath)!,"Captures");
        void Place(string name,string path)
        {
            var button=new Button { Content=name,ToolTip=path,Style=(Style)FindResource("Nav") };
            button.Click+=(_,_)=>Navigate(path);
            Places.Children.Add(button);
        }
        Place("Home",home);
        Place("Desktop",Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        Place("Downloads",Path.Combine(home,"Downloads"));
        Place("Documents",Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        if(Directory.Exists(captures)) Place("Captures",captures);
        foreach(var drive in Directory.GetLogicalDrives()) Place(drive,drive);
        Filter.GotKeyboardFocus+=(_,_)=>Filter.SelectAll();
        Loaded+=(_,_)=>Navigate(initial??(ext==".exe"?lastGame:lastCsv)??(ext==".csv" && Directory.Exists(captures)?captures:home));
        Closed+=(_,_)=>request++;
    }
    bool Valid(string path)=>Path.GetExtension(path).Equals(extension,StringComparison.OrdinalIgnoreCase);
    async void Navigate(string path)
    {
        int version=++request;
        try
        {
            path=Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')),folder==""?AppContext.BaseDirectory:folder);
            Note.Text="Opening…";
            Accept.IsEnabled=false;
            var entries=await Task.Run(()=>{
                if(File.Exists(path)) return null;
                return new DirectoryInfo(path).EnumerateFileSystemInfos()
                    .Where(f=>f is DirectoryInfo || Valid(f.Name))
                    .Select(f=>new Entry(f.Name,f.FullName,f is DirectoryInfo))
                    .OrderByDescending(f=>f.Folder).ThenBy(f=>f.Name,StringComparer.OrdinalIgnoreCase).ToArray();
            });
            if(version!=request) return;
            if(entries==null) { SelectFiles([path]); return; }
            Location.Text=folder=path;
            Location.CaretIndex=path.Length;
            Location.ScrollToEnd();
            Up.IsEnabled=Directory.GetParent(path)!=null;
            contents=entries;
            Filter.Clear();
            UpdateList();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            if(version==request) Note.Text=ex.Message;
        }
    }
    void UpdateList()
    {
        Entries.ItemsSource=string.IsNullOrEmpty(Filter.Text)?contents:contents.Where(f=>f.Name.Contains(Filter.Text,StringComparison.OrdinalIgnoreCase)).ToArray();
        Selected(this,null);
    }
    void FilterChanged(object sender,TextChangedEventArgs e) { if(IsLoaded) UpdateList(); }
    void Selected(object sender,SelectionChangedEventArgs? e)
    {
        Accept.IsEnabled=Entries.SelectedItems.Count>0;
        Note.Text=Accept.IsEnabled?$"{Entries.SelectedItems.Count} selected":multiple?"Ctrl or Shift to select multiple CSV files.":extension==".exe"?"Choose a game executable or paste its path above.":"Choose a CSV file or paste its path above.";
    }
    void SelectFiles(string[] files)
    {
        if(files.Length==0 || (!multiple && files.Length>1) || !files.All(f=>Valid(f)&&File.Exists(f)))
        {
            Note.Text=$"Choose {(multiple?"only":"one")} {extension} file{(multiple?"s":"")}.";
            return;
        }
        if(extension==".exe") lastGame=Path.GetDirectoryName(files[0]); else lastCsv=Path.GetDirectoryName(files[0]);
        Files=files;
        DialogResult=true;
    }
    void OpenSelection(object sender,RoutedEventArgs args)
    {
        if(args is MouseButtonEventArgs && ItemsControl.ContainerFromElement(Entries,(DependencyObject)args.OriginalSource)==null) return;
        var items=Entries.SelectedItems.Cast<Entry>().ToArray();
        if(items is [{ Folder:true } dir]) Navigate(dir.FullName);
        else SelectFiles(items.Select(i=>i.FullName).ToArray());
    }
    void FileDrop(object sender,DragEventArgs e)
    {
        if(e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            if(files is [var path]) Navigate(path); else SelectFiles(files);
        }
    }
    void ParentFolder(object sender,RoutedEventArgs e) { if(folder!="" && Directory.GetParent(folder) is { } dir) Navigate(dir.FullName); }
    void Go(object sender,RoutedEventArgs e)=>Navigate(Location.Text);
    void LocationKey(object sender,KeyEventArgs e) { if(e.Key==Key.Enter) {e.Handled=true; Go(sender,e);} }
    void EntryKey(object sender,KeyEventArgs e) { if(e.Key==Key.Enter) {e.Handled=true; OpenSelection(sender,e);} }
    void Keys(object sender,KeyEventArgs e)
    {
        if(e.SystemKey==Key.Up) {e.Handled=true; ParentFolder(sender,e);}
        if(e.Key==Key.L && Keyboard.Modifiers==ModifierKeys.Control) { e.Handled=true; Location.Focus(); Location.SelectAll(); }
    }
}
