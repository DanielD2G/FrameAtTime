using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FrameAtTime;

internal record DlssValues(uint? Sr,uint? Quality,uint? Fg,uint? Mode,uint? Count)
{
    public DlssValues Apply(int quality,int factor)
    {
        if(quality is <0 or >4 || factor is <1 or >6) throw new ArgumentOutOfRangeException();
        var next=quality==0?this:this with {Sr=1,Quality=quality switch {1=>2u,2=>4u,3=>1u,_=>0u}};
        return factor==1?next:next with {Fg=1,Mode=2,Count=(uint)factor-1};
    }
}

internal static class DlssProfiles
{
    internal const string Disabled="App · DLSS, Frame Gen, Reflex y Warp apagados";
    record Journal(string Name,DlssValues Original,DlssValues Previous,DlssValues Last);
    static string PathFor(string name) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FrameAtTime","DLSS",
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)))+".json");
    public static bool Managed(string name) => File.Exists(PathFor(name));
    internal static string ForGame(string file)
    {
        try
        {
            var directory=Path.GetDirectoryName(PathFor(""))!;
            if(!Directory.Exists(directory) || !Directory.EnumerateFiles(directory,"*.json").Any()) return Disabled;
            using var p=new Nvidia(file);
            return Describe(p.Name);
        }
        catch(Exception) { return "Perfil NVIDIA sin verificar"; }
    }
    internal static string Describe(string name)
    {
        if(!Managed(name)) return Disabled;
        try
        {
            var entry=JsonSerializer.Deserialize<Journal>(File.ReadAllText(PathFor(name)));
            if(entry?.Name!=name) return "Perfil de NVIDIA sin verificar";
            bool sr=entry.Last.Sr!=entry.Original.Sr || entry.Last.Quality!=entry.Original.Quality;
            bool fg=entry.Last.Fg!=entry.Original.Fg || entry.Last.Mode!=entry.Original.Mode || entry.Last.Count!=entry.Original.Count;
            return $"Perfil guardado · DLSS {(sr?"sí":"sin cambio")} · FG {(fg?"sí":"sin cambio")}";
        }
        catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException)
        { return "Perfil de NVIDIA sin verificar"; }
    }
    public static void Change(string exe,string name,uint apps,int quality,int factor)
    {
        bool restore=quality==0 && factor==1;
        using var guard=new Mutex(false,@"Local\FrameAtTime.Profiles");
        try { if(!guard.WaitOne(3000)) throw new IOException("Driver is busy."); }
        catch(AbandonedMutexException) {}
        try
        {
            using var p=new Nvidia(exe);
            if(!p.Exists || p.Name!=name || apps!=p.Apps) throw new IOException("Profile changed. Select the game again.");
            string file=PathFor(name);
            var current=p.ReadDlss();
            var state=new Journal(name,current,current,current);
            if(File.Exists(file))
            {
                state=JsonSerializer.Deserialize<Journal>(File.ReadAllText(file)) ?? throw new IOException("Invalid DLSS backup.");
                if(state.Name!=name || state.Original==null || (current!=state.Last && current!=state.Previous &&
                    !(restore && current==state.Original))) throw new IOException("External change to DLSS settings. Kept backup at "+file);
            }
            else if(restore) throw new IOException("No DLSS settings to restore.");
            var next=state.Original.Apply(quality,factor);
            void Record(DlssValues before)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file+".tmp",JsonSerializer.Serialize(state with {Previous=before,Last=next}));
                File.Move(file+".tmp",file,true);
            }
            if(!restore) Record(current);
            if(current!=next) p.SaveDlss(next);
            using var verify=new Nvidia(exe);
            if(verify.Name!=name || verify.ReadDlss()!=next) throw new IOException("Driver did not confirm DLSS settings. Backup at "+file);
            if(restore) File.Delete(file);
            else Record(next);
        }
        finally { guard.ReleaseMutex(); }
    }
}
