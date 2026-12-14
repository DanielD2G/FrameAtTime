using System.Runtime.InteropServices;
using System.Text;

namespace FrameAtTime;

// Read-only NVAPI display timing for the standalone panel test.
internal static unsafe class NvidiaDisplay
{
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface")]
    static extern nint Query(uint id);
    static nint Api(uint id)
    {
        var result = Query(id);
        return result != 0 ? result : throw new NotSupportedException($"NVAPI 0x{id:X} unavailable");
    }
    static uint V<T>() where T : unmanaged => 0x10000u | (uint)sizeof(T);
    static void Check(int code)
    {
        if (code == 0) return;
        byte* msg = stackalloc byte[64];
        var ok = ((delegate* unmanaged<int, byte*, int>)Api(0x6c2d048c))(code, msg);
        throw new InvalidOperationException($"NVIDIA ({code}) " + (ok == 0 ? Marshal.PtrToStringAnsi((nint)msg) : "NVAPI error"));
    }
    static readonly Lazy<bool> Initialized = new(() =>
    {
        Check(((delegate* unmanaged<int>)Api(0x0150e828))());
        return true;
    });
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
}
