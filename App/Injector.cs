using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace FrameAtTime;

// Loads only FrameAtTime.Pacer.dll for a game selected manually or by Auto global.
// No caller can pass a DLL path, a function or a payload: only a process and its window.
// Games with anticheat, protected or elevated processes and non-game processes are refused.
internal static class Injector
{
    internal sealed class ProtectedGameException() : IOException("Juego protegido por anticheat. Frame At Time no se aplica.");
    internal const string Library = "FrameAtTime.Pacer.dll";
    const string Entry = "FrameAtTimeAttach";

    // Keep in sync with Native/Shield.hpp.
    static readonly string[] AntiCheatModules = ["easyanticheat","eac_","eosac","beclient","bedaisy","battleye",
        "vgc","vgk","xigncode","x3.xem","npggnt","gameguard","ace-","acebase","sguard","equ8","faceit","esea",
        "pbcl","punkbuster","mhyprot","atvi-","randgrid","nprotect","hackshield","ahnhs","wellbia","ricochet",
        "theia","anticheat"];
    static readonly string[] AntiCheatFiles = ["EasyAntiCheat","BattlEye","start_protected_game.exe",
        "EAC.exe","BEService","xigncode","GameGuard","nProtect","EQU8","mhyprot"];
    static readonly string[] NotGames = ["explorer","dwm","csrss","winlogon","lsass","services","svchost",
        "taskmgr","chrome","msedge","firefox","opera","brave","vivaldi","iexplore","discord","steam",
        "steamwebhelper","epicgameslauncher","eadesktop","battle.net","galaxyclient","obs64","obs32",
        "devenv","code","powershell","pwsh","cmd","conhost","windowsterminal","frameattime"];

    static readonly object gate = new();

    internal static void Attach(int pid,nint window)
    {
        lock (gate) Run(pid,window);
    }

    static void CheckWindow(int pid,nint window,string exe,bool strict)
    {
        if (pid == Environment.ProcessId) throw new IOException("Elegí la ventana de un juego.");
        using var process = Process.GetProcessById(pid);
        using var current = Process.GetCurrentProcess();
        if (process.SessionId != current.SessionId)
            throw new IOException("El juego corre en otra sesión de Windows.");
        var name = Path.GetFileNameWithoutExtension(exe);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (NotGames.Contains(name,StringComparer.OrdinalIgnoreCase) ||
            exe.StartsWith(windows+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new IOException($"{name} no es un juego compatible.");
        GetWindowThreadProcessId(window,out int owner);
        if (owner != pid || !IsWindowVisible(window) || GetAncestor(window,GA_ROOT) != window)
            throw new IOException("Elegí la ventana visible del juego.");
        if (AntiCheatNear(exe,strict)) throw new ProtectedGameException();
    }

    // Check even an existing game stream before enabling automatic control.
    // If the window or its protection status cannot be checked, skip this game.
    internal static void CheckGlobalGame(int pid,nint window,string exe)
    {
        CheckWindow(pid,window,exe,strict:true);
        using var target=OpenProcess(QueryInformation|VmRead,false,pid);
        CheckCompatibility(target,strict:true);
    }

    static List<(nint Base,string Path)> CheckCompatibility(SafeProcessHandle target,bool strict)
    {
        if (target.IsInvalid)
            throw new IOException("El juego está protegido o corre como administrador. Frame At Time no se aplica.");
        if (!IsWow64Process2(target,out ushort emulated,out _) || emulated != 0)
            throw new IOException("Solo se admiten juegos de 64 bits.");

        var modules = Modules(target,strict);
        if (modules.Any(m=>AntiCheatModules.Any(p=>Path.GetFileName(m.Path).StartsWith(p,StringComparison.OrdinalIgnoreCase)) ||
            Path.GetFileName(m.Path).Contains("anticheat",StringComparison.OrdinalIgnoreCase)))
            throw new ProtectedGameException();
        bool Has(string file) => modules.Any(m=>Path.GetFileName(m.Path).Equals(file,StringComparison.OrdinalIgnoreCase));
        if (!Has("dxgi.dll") || !(Has("d3d11.dll") || Has("d3d12.dll")))
            // Not ready yet: callers waiting for a launching game retry on FileNotFoundException.
            throw new FileNotFoundException("El juego no usa Direct3D 11 ni 12, o todavía no abrió su ventana 3D.");
        return modules;
    }

    static void Run(int pid,nint window)
    {
        CheckWindow(pid,window,ExecutablePath.ForPid(pid),strict:false);

        // Deny writes and deletes until the game has loaded the verified file.
        var dll = Path.Combine(AppContext.BaseDirectory,Library);
        using var pinned = new FileStream(dll,FileMode.Open,FileAccess.Read,FileShare.Read);
        var expected = typeof(Injector).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a=>a.Key=="PacerSha256")?.Value;
        var actual = Convert.ToHexString(SHA256.HashData(pinned));
        if (string.IsNullOrEmpty(expected) || !string.Equals(expected,actual,StringComparison.OrdinalIgnoreCase))
            throw new IOException("La DLL de Frame At Time no coincide con esta versión. Reinstalá la aplicación.");

        using var target = OpenProcess(CreateThread|VmOperation|VmWrite|VmRead|QueryInformation,false,pid);
        var modules = CheckCompatibility(target,strict:false);

        using var grant = new EventWaitHandle(false,EventResetMode.ManualReset,$@"Local\FrameAtTime_Grant_{pid}");
        nint remote = modules.FirstOrDefault(m=>string.Equals(m.Path,dll,StringComparison.OrdinalIgnoreCase)).Base;
        if (remote == 0)
        {
            var loader = GetProcAddress(GetModuleHandle("kernel32.dll"),"LoadLibraryW");
            var bytes = Encoding.Unicode.GetBytes(dll+"\0");
            var memory = VirtualAllocEx(target,0,(nuint)bytes.Length,MemCommit|MemReserve,PageReadWrite);
            if (memory == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            bool finished = false;
            try
            {
                if (!WriteProcessMemory(target,memory,bytes,(nuint)bytes.Length,out _))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                finished = Call(target,loader,memory,10000,out _);
            }
            finally { if (finished) VirtualFreeEx(target,memory,0,MemRelease); }
            if (!finished) throw new IOException("El juego no respondió al cargar Frame At Time.");
            remote = Modules(target).FirstOrDefault(m=>string.Equals(m.Path,dll,StringComparison.OrdinalIgnoreCase)).Base;
            if (remote == 0) throw new IOException("El juego rechazó la DLL de Frame At Time.");
        }
        if (!Call(target,remote+EntryOffset(dll),window,10000,out uint code))
            throw new IOException("El juego no respondió al conectar Frame At Time.");
        if (code == 13) throw new ProtectedGameException();
        if (code != 0) throw new IOException(code switch {
            12 => "El juego no usa Direct3D 11 ni 12.",
            14 => "No se pudo conectar con el Present de este juego.",
            10 => "Elegí la ventana visible del juego.",
            _ => $"El juego rechazó la sesión ({code})."
        });
    }

    static bool AntiCheatNear(string exe,bool strict)
    {
        var folder = Path.GetDirectoryName(exe);
        // A packaged Unreal game often lives three directories below its install root.
        int depth=strict && folder?.EndsWith(@"\Binaries\Win64",StringComparison.OrdinalIgnoreCase)==true?4:3;
        for (int up=0; folder != null && up<depth; up++, folder=Path.GetDirectoryName(folder))
        {
            try
            {
                if (Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName)
                    .Any(n=>n != null && (AntiCheatFiles.Any(a=>n.StartsWith(a,StringComparison.OrdinalIgnoreCase)) ||
                        strict && n.Contains("anticheat",StringComparison.OrdinalIgnoreCase))))
                    return true;
            }
            catch (Exception e) when (!strict && (e is IOException or UnauthorizedAccessException)) { }
        }
        return false;
    }

    static nint offset;
    static nint EntryOffset(string dll)
    {
        if (offset != 0) return offset;
        var local = NativeLibrary.Load(dll);
        offset = NativeLibrary.GetExport(local,Entry) - local;
        return offset;
    }

    static bool Call(SafeProcessHandle target,nint start,nint argument,int timeout,out uint code)
    {
        code = 0;
        using var thread = CreateRemoteThread(target,0,0,start,argument,0,out _);
        if (thread.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (WaitForSingleObject(thread,(uint)timeout) != 0) return false;
        return GetExitCodeThread(thread,out code);
    }

    static List<(nint Base,string Path)> Modules(SafeProcessHandle target,bool strict=false)
    {
        var handles = new nint[2048];
        if (!EnumProcessModulesEx(target,handles,handles.Length*nint.Size,out int needed,ListModules64))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        var result = new List<(nint,string)>();
        var name = new StringBuilder(32768);
        for (int i=0; i<Math.Min(needed/nint.Size,handles.Length); i++)
            if (GetModuleFileNameEx(target,handles[i],name,name.Capacity) > 0) result.Add((handles[i],name.ToString()));
        if(strict && (needed<=0 || needed!=result.Count*nint.Size))
            throw new IOException("No se pudo verificar la protección del juego.");
        return result;
    }

    const uint CreateThread=0x2, VmOperation=0x8, VmRead=0x10, VmWrite=0x20, QueryInformation=0x400;
    const uint MemCommit=0x1000, MemReserve=0x2000, MemRelease=0x8000, PageReadWrite=0x4, ListModules64=0x2, GA_ROOT=2;

    [DllImport("kernel32.dll",SetLastError=true)] static extern SafeProcessHandle OpenProcess(uint access,bool inherit,int pid);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool IsWow64Process2(SafeProcessHandle process,out ushort processMachine,out ushort nativeMachine);
    [DllImport("kernel32.dll",SetLastError=true)] static extern nint VirtualAllocEx(SafeProcessHandle process,nint address,nuint size,uint type,uint protect);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool VirtualFreeEx(SafeProcessHandle process,nint address,nuint size,uint type);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool WriteProcessMemory(SafeProcessHandle process,nint address,byte[] buffer,nuint size,out nuint written);
    [DllImport("kernel32.dll",SetLastError=true)] static extern SafeWaitHandle CreateRemoteThread(SafeProcessHandle process,nint attributes,nuint stack,nint start,nint parameter,uint flags,out uint id);
    [DllImport("kernel32.dll",SetLastError=true)] static extern uint WaitForSingleObject(SafeWaitHandle handle,uint milliseconds);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetExitCodeThread(SafeWaitHandle thread,out uint code);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern nint GetModuleHandle(string name);
    [DllImport("kernel32.dll",CharSet=CharSet.Ansi)] static extern nint GetProcAddress(nint module,string name);
    [DllImport("kernel32.dll",EntryPoint="K32EnumProcessModulesEx",SetLastError=true)]
    static extern bool EnumProcessModulesEx(SafeProcessHandle process,[Out] nint[] modules,int size,out int needed,uint filter);
    [DllImport("kernel32.dll",EntryPoint="K32GetModuleFileNameExW",CharSet=CharSet.Unicode)]
    static extern int GetModuleFileNameEx(SafeProcessHandle process,nint module,StringBuilder name,int size);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(nint window,out int pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint window,uint flags);
}
