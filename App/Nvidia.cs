using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FrameAtTime;

// NVAPI DRS values from NvApiDriverSettings.h. Null means inherit.
internal record SyncOverrides(uint? Vsync, uint? Vrr)
{
    internal static SyncOverrides Fixed(int divisor) => new(divisor switch
    {
        1 => 0x47814940u, 2 => 0x32610244u, 3 => 0x71271021u, 4 => 0x13245256u,
        _ => throw new ArgumentOutOfRangeException(nameof(divisor))
    }, 4);
}

// NVAPI DRS V1 ABI, x64. No SDK redistributables or driver imports at startup.
internal sealed unsafe class Nvidia : IDisposable
{
    const uint Frl = 0x10835002, Vsync = 0x00A879CF, Vrr = 0x10A879CF;
    const int NoSetting = -160, NoApplication = -166;
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface")]
    static extern nint Query(uint id);
    static nint Api(uint id)
    {
        var result = Query(id);
        return result != 0 ? result : throw new NotSupportedException($"NVAPI 0x{id:X} unavailable");
    }
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct Setting
    {
        public uint Version;
        public fixed char Name[2048];
        public uint Id, Type, Location, IsPredefined, HasDefault;
        public fixed byte DefaultValue[4100];
        public uint Value;
        public fixed byte Padding[4096];
    }
    struct Profile
    {
        public uint Version;
        public fixed char Name[2048];
        public uint Support, Predefined, Apps, Settings;
    }
    struct ApplicationInfo
    {
        public uint Version, Predefined;
        public fixed char Name[2048];
        public fixed char Friendly[2048];
        public fixed char Launcher[2048];
    }
    static uint V<T>() where T : unmanaged => 0x10000u | (uint)sizeof(T);
    static void Check(int code)
    {
        if (code == 0) return;
        byte* msg = stackalloc byte[64];
        var ok = ((delegate* unmanaged<int, byte*, int>)Api(0x6c2d048c))(code, msg);
        throw new InvalidOperationException($"NVIDIA ({code}) " + (ok == 0 ? Marshal.PtrToStringAnsi((nint)msg) : "DRS error"));
    }
    static readonly Lazy<bool> Initialized = new(() =>
    {
        Check(((delegate* unmanaged<int>)Api(0x0150e828))());
        return true;
    });
    [StructLayout(LayoutKind.Sequential, Size = 24)]
    struct VrrInfo { public uint Version, Flags; }
    [StructLayout(LayoutKind.Sequential, Size = 40)]
    struct AdaptiveInfo
    {
        public uint Version, MaxFrameInterval, Flags, RefreshCount;
        public ulong LastFlip;
        public uint Token;
    }
    static uint DisplayId(string device)
    {
        _ = Initialized.Value;
        uint id;
        fixed (byte* input = Encoding.ASCII.GetBytes(device + "\0"))
            Check(((delegate* unmanaged<byte*, uint*, int>)Api(0xae457190))(input, &id));
        return id;
    }
    // NV_GET_ADAPTIVE_SYNC_DATA_V1 reports output flips, not individual applications.
    internal static Func<PanelFlip> FlipReader(string device)
    {
        uint id = DisplayId(device);
        nint api = Api(0xb73d1ee9);
        return () =>
        {
            var info = new AdaptiveInfo { Version = V<AdaptiveInfo>() };
            int status = ((delegate* unmanaged<uint,AdaptiveInfo*,int>)api)(id,&info);
            // A mode switch can leave the output with no current flip.
            if (status == -121) return default;
            Check(status);
            return new PanelFlip(info.Token,info.LastFlip,info.RefreshCount);
        };
    }
    internal static VrrState? ReadVrr(string device)
    {
        try
        {
            uint id = DisplayId(device);
            var info = new VrrInfo { Version = V<VrrInfo>() };
            return ((delegate* unmanaged<uint, VrrInfo*, int>)Api(0xdf8fda57))(id, &info) == 0
                ? new VrrState(info.Flags) : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException
            or NotSupportedException or InvalidOperationException) { return null; }
    }
    nint session, handle;
    readonly string exe;
    public string Name { get; private set; }
    public uint Apps { get; private set; }
    public uint Settings { get; private set; }
    public int? Override { get; private set; }
    public SyncOverrides Sync { get; private set; } = new(null,null);
    public int Effective { get; private set; }
    public bool Exists => handle != 0;
    public Nvidia(string filename)
    {
        string leaf = Path.GetFileName(filename);
        if ((leaf != filename && !Path.IsPathFullyQualified(filename)) || !leaf.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            || leaf.Length > 255 || filename.Length >= 2048 || leaf.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("Select an executable name.");
        exe = leaf.ToLowerInvariant();
        Name = "Frame At Time - " + exe;
        _ = Initialized.Value;
        nint s;
        Check(((delegate* unmanaged<nint*, int>)Api(0x0694d52e))(&s));
        session = s;
        try
        {
            Check(((delegate* unmanaged<nint, int>)Api(0x375dbd6b))(session));
            var app = new ApplicationInfo { Version = V<ApplicationInfo>() };
            nint p;
            int code;
            // The same basename can belong to several NVIDIA profiles.
            fixed (char* file = filename.ToLowerInvariant())
                code = ((delegate* unmanaged<nint, char*, nint*, ApplicationInfo*, int>)Api(0xeee566b2))(session, file, &p, &app);
            if (code == NoApplication) return;
            Check(code);
            var info = new Profile { Version = V<Profile>() };
            Check(((delegate* unmanaged<nint, nint, Profile*, int>)Api(0x61cd6fd6))(session, p, &info));
            if (info.Apps == 0) throw new InvalidOperationException("Not an application profile.");
            handle = p;
            Name = new string(info.Name);
            Apps = info.Apps;
            Settings = info.Settings;
            Override = (int?)Read(Frl,out var effective);
            Effective = (int)effective;
            Sync = new(Read(Vsync,out _), Read(Vrr,out _));
        }
        catch { Dispose(); throw; }
    }
    uint? Read(uint id,out uint effective)
    {
        var setting = new Setting { Version = V<Setting>() };
        int code = ((delegate* unmanaged<nint,nint,uint,Setting*,int>)Api(0x73bf8338))(session,handle,id,&setting);
        effective = setting.Value;
        if (code == NoSetting) return null;
        Check(code);
        return setting.Location == 0 && setting.IsPredefined == 0 ? setting.Value : null;
    }
    void Write(uint id,uint? value,uint? current)
    {
        if (value == current) return;
        if (!value.HasValue)
            Check(((delegate* unmanaged<nint,nint,uint,int>)Api(0xe4a26362))(session,handle,id));
        else
        {
            var setting = new Setting { Version = V<Setting>(), Id = id, Value = value.Value };
            Check(((delegate* unmanaged<nint,nint,Setting*,int>)Api(0x577dd202))(session,handle,&setting));
        }
    }
    // Application-only NGX overrides from Nvidia's NvApiDriverSettings.h.
    const uint SrEnable=0x10E41E01, SrMode=0x10AFB768, FgEnable=0x10E41E03,
               FgMode=0x10308298, FgCount=0x104D6667;
    internal DlssValues ReadDlss()
    {
        if(!Exists) throw new IOException("Select an existing NVIDIA game profile.");
        return new(Read(SrEnable,out _),Read(SrMode,out _),Read(FgEnable,out _),Read(FgMode,out _),Read(FgCount,out _));
    }
    internal void SaveDlss(DlssValues next)
    {
        var current=ReadDlss();
        Write(SrEnable,next.Sr,current.Sr);
        Write(SrMode,next.Quality,current.Quality);
        Write(FgEnable,next.Fg,current.Fg);
        Write(FgMode,next.Mode,current.Mode);
        Write(FgCount,next.Count,current.Count);
        Check(((delegate* unmanaged<nint,int>)Api(0xfcbc7e14))(session));
    }
    public void Save(int? fps, bool removeCreated = false, SyncOverrides? sync = null)
    {
        if ((fps is <20 or >1000) && !(fps == 0 && (Exists || sync != null))) throw new ArgumentOutOfRangeException(nameof(fps));
        if (!Exists)
        {
            if (fps == null) return;
            var profile = new Profile { Version = V<Profile>() };
            Name.AsSpan().CopyTo(new Span<char>(profile.Name, 2048));
            nint p;
            Check(((delegate* unmanaged<nint, Profile*, nint*, int>)Api(0xcc176068))(session, &profile, &p));
            var app = new ApplicationInfo { Version = V<ApplicationInfo>() };
            exe.AsSpan().CopyTo(new Span<char>(app.Name, 2048));
            Check(((delegate* unmanaged<nint, nint, ApplicationInfo*, int>)Api(0x4347a9de))(session, p, &app));
            handle = p;
        }
        int owned = (Override.HasValue ? 1 : 0) + (sync != null && Sync.Vsync.HasValue ? 1 : 0)
            + (sync != null && Sync.Vrr.HasValue ? 1 : 0);
        if (removeCreated && fps == null && (sync is null or { Vsync:null, Vrr:null }) && Apps == 1 && Settings == owned &&
            Name == "Frame At Time - " + exe && Override.HasValue)
            Check(((delegate* unmanaged<nint, nint, int>)Api(0x17093206))(session, handle));
        else
        {
            Write(Frl,(uint?)fps,(uint?)Override);
            if (sync != null)
            {
                Write(Vsync,sync.Vsync,Sync.Vsync);
                Write(Vrr,sync.Vrr,Sync.Vrr);
            }
        }
        Check(((delegate* unmanaged<nint, int>)Api(0xfcbc7e14))(session));
    }
    public void Dispose()
    {
        if (session != 0) ((delegate* unmanaged<nint, int>)Api(0xdad9cff8))(session);
        session = 0;
    }
}

internal static class Profiles
{
    record SyncBackup(SyncOverrides Original, SyncOverrides Previous, SyncOverrides Last, int Divisor, int Target);
    record Snapshot(string Name, string Exe, bool Created, int? Original, int? Previous, int Last, SyncBackup? Sync = null);
    public static (int divisor, int target)? FixedRate(Nvidia p)
    {
        string file = Backup(p.Name);
        if (!File.Exists(file)) return null;
        var s = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(file))?.Sync;
        return s is { Divisor: > 0 } && p.Override == 0 && s.Last == p.Sync ? (s.Divisor,s.Target) : null;
    }
    static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrameAtTime", "Profiles");
    static string Backup(string name) => Path.Combine(Folder,
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name))) + ".json");
    public static bool Managed(Nvidia profile) => File.Exists(Backup(profile.Name));
    public static string[] SavedGames()
    {
        if (!Directory.Exists(Folder)) return [];
        var names = new System.Collections.Generic.List<string>();
        foreach (string path in Directory.GetFiles(Folder, "*.json"))
        {
            try
            {
                var state = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path));
                if (state is { Name: not null, Exe: not null } && Backup(state.Name) == path)
                    names.Add(state.Exe);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { }
        }
        return names.Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray();
    }

    public static void Change(string exe, int fps, string expectedName, uint expectedApps, int divisor = 0)
    {
        if (fps != 0 && (fps < 20 || fps > 1000)) throw new ArgumentOutOfRangeException(nameof(fps));
        if (divisor is < 0 or > 4 || (fps == 0 && divisor != 0)) throw new ArgumentOutOfRangeException(nameof(divisor));
        using var guard = new Mutex(false, @"Local\FrameAtTime.Profiles");
        try { if (!guard.WaitOne(3000)) throw new IOException("Driver is busy."); }
        catch (AbandonedMutexException) { }
        try
        {
            using var p = new Nvidia(exe);
            if (expectedName != p.Name || expectedApps != p.Apps) throw new IOException("Profile changed. Select the game again.");
            string file = Backup(p.Name);
            Snapshot? state = File.Exists(file) ? JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(file))
                ?? throw new IOException("Invalid backup.") : null;
            if (state != null && (state.Name != p.Name ||
                (p.Override != state.Last && p.Override != state.Previous && !(fps == 0 && p.Override == state.Original))))
                throw new IOException("The NVIDIA profile changed externally. No changes made. Backup: " + file);
            if (state?.Sync is { } tracked && p.Sync != tracked.Last && p.Sync != tracked.Previous &&
                !(fps == 0 && p.Sync == tracked.Original))
                throw new IOException("External change to V-Sync or VRR. No changes made. Backup: " + file);
            if (fps == 0)
            {
                if (state == null) throw new IOException("No limit to restore for this profile.");
                if(state.Created && DlssProfiles.Managed(p.Name)) throw new IOException("Restore DLSS settings before removing this profile.");
                if (p.Override != state.Original || (state.Sync != null && p.Sync != state.Sync.Original))
                    p.Save(state.Original, state.Created, state.Sync?.Original);
                using var restored = new Nvidia(exe);
                if (restored.Override != state.Original || (state.Sync != null && restored.Sync != state.Sync.Original)) throw new IOException("Could not verify the original limit.");
                File.Delete(file);
                return;
            }
            state ??= new Snapshot(p.Name, exe, !p.Exists, p.Override, p.Override, fps);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            void Write(Snapshot s)
            {
                File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(s));
                File.Move(file + ".tmp", file, true);
            }
            // Do not stack an asynchronous FPS timer on top of hardware sync.
            int limit = divisor == 0 ? fps : 0;
            SyncOverrides? sync = divisor == 0 ? state.Sync?.Original : SyncOverrides.Fixed(divisor);
            var journal = sync == null ? null : new SyncBackup(state.Sync?.Original ?? p.Sync,p.Sync,sync,divisor,fps);
            Write(state with { Previous = p.Override, Last = limit, Sync = journal });
            p.Save(limit,sync:sync);
            using var verify = new Nvidia(exe);
            if (verify.Name != p.Name || verify.Override != limit || (sync != null && verify.Sync != sync))
                throw new IOException("Could not verify all NVIDIA settings. Use Restore before retrying.");
            Write(state with { Previous = limit, Last = limit,
                Sync = divisor == 0 ? null : journal! with { Previous = sync! } });
        }
        finally { guard.ReleaseMutex(); }
    }
}
