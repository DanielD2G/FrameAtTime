using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace FrameAtTime;
internal static class ExecutablePath
{
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref int length);

    public static string ForPid(int pid)
    {
        const uint QueryLimitedInformation = 0x1000;
        using var process = OpenProcess(QueryLimitedInformation, false, pid);
        int length = 32768;
        var path = new StringBuilder(length);
        if (process.IsInvalid || !QueryFullProcessImageName(process,0,path,ref length))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not resolve the path. Choose the executable from disk.");
        return path.ToString();
    }
}
