using System.IO;
using System.Security.Cryptography;

namespace FrameAtTime;

internal static class Capture
{
    public static readonly string Intel = Path.Combine(AppContext.BaseDirectory, "PresentMon-2.3.0-x64.exe");
    const string Digest = "690533CF5C2591EF571A3037AA4C205C8E75860EF3F56927BF3A98ACF7198485";
    internal static FileStream Verified()
    {
        var file = File.OpenRead(Intel);
        if (Convert.ToHexString(SHA256.HashData(file)) == Digest) return file;
        file.Dispose();
        throw new IOException("Unexpected PresentMon binary.");
    }
}
