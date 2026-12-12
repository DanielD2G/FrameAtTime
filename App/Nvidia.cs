using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FrameAtTime;

// NVAPI DRS V1 ABI, x64. No SDK redistributables or driver imports at startup.
internal sealed unsafe class Nvidia : IDisposable
{
    const uint Frl = 0x10835002;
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
    internal static VrrState? ReadVrr(string device)
    {
        try
        {
            _ = Initialized.Value;
            uint id;
            fixed (byte* input = Encoding.ASCII.GetBytes(device + "\0"))
                if (((delegate* unmanaged<byte*, uint*, int>)Api(0xae457190))(input, &id) != 0) return null;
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
            var setting = new Setting { Version = V<Setting>() };
            code = ((delegate* unmanaged<nint, nint, uint, Setting*, int>)Api(0x73bf8338))(session, p, Frl, &setting);
            if (code == NoSetting) return;
            Check(code);
            Effective = (int)setting.Value;
            if (setting.Location == 0 && setting.IsPredefined == 0) Override = Effective;
        }
        catch { Dispose(); throw; }
    }
    public void Save(int? fps, bool removeCreated = false)
    {
        if ((fps is <20 or >1000) && !(fps == 0 && Exists)) throw new ArgumentOutOfRangeException(nameof(fps));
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
        if (fps != null)
        {
            var setting = new Setting { Version = V<Setting>(), Id = Frl, Value = (uint)fps };
            Check(((delegate* unmanaged<nint, nint, Setting*, int>)Api(0x577dd202))(session, handle, &setting));
        }
        else if (removeCreated && Apps == 1 && Settings == 1 && Name == "Frame At Time - " + exe && Override.HasValue)
            Check(((delegate* unmanaged<nint, nint, int>)Api(0x17093206))(session, handle));
        else if (Override.HasValue)
            Check(((delegate* unmanaged<nint, nint, uint, int>)Api(0xe4a26362))(session, handle, Frl));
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
    record Snapshot(string Name, string Exe, bool Created, int? Original, int? Previous, int Last);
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

    public static void Change(string exe, int fps, string expectedName, uint expectedApps)
    {
        if (fps != 0 && (fps < 20 || fps > 1000)) throw new ArgumentOutOfRangeException(nameof(fps));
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
            if (fps == 0)
            {
                if (state == null) throw new IOException("No limit to restore for this profile.");
                if (p.Override != state.Original) p.Save(state.Original, state.Created);
                using var restored = new Nvidia(exe);
                if (restored.Override != state.Original) throw new IOException("Could not verify the original limit.");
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
            Write(state with { Previous = p.Override, Last = fps });
            p.Save(fps);
            using var verify = new Nvidia(exe);
            if (verify.Name != p.Name || verify.Override != fps) throw new IOException("Could not verify the saved FPS limit.");
            Write(state with { Previous = fps, Last = fps });
        }
        finally { guard.ReleaseMutex(); }
    }
}
