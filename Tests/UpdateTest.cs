using System.IO;
using FrameAtTime;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

internal static class UpdateTest
{
    internal static void Policy()
    {
        var current = SemanticVersion.Parse("0.2.0");
        VelopackAsset Asset(string version) => new() {
            Version = SemanticVersion.Parse(version), FileName = $"{Updates.Id}-{version}-full.nupkg",
            PackageId = Updates.Id, Type = VelopackAssetType.Full, SHA256 = new string('a',64), Size = 512
        };
        var next = Asset("0.3.0");
        if (!Updates.Accept(next,current) || Updates.Accept(Asset("0.2.0"),current) ||
            Updates.Accept(Asset("0.1.0"),current) || Updates.Accept(Asset("0.4.0-rc.1"),current))
            throw new Exception("Update version policy");
        next.FileName = "../package.nupkg";
        if (Updates.Accept(next,current)) throw new Exception("Invalid update path");
        next = Asset("0.3.0");
        next.SHA256 = "";
        if (Updates.Accept(next,current)) throw new Exception("Missing update hash");
        next = Asset("0.3.0");
        next.PackageId = "Other";
        if (Updates.Accept(next,current)) throw new Exception("Wrong app");
        Console.WriteLine("Stable updates, downgrade protection, package names and hashes passed.");
    }

    // Exercise the same HTTP source and verification code without installing anything.
    sealed class Files(string dir, bool corrupt) : IFileDownloader
    {
        string Local(string url)
        {
            if (!url.StartsWith(Updates.Feed,StringComparison.Ordinal)) throw new Exception(url);
            return Path.Combine(dir,Path.GetFileName(new Uri(url).AbsolutePath));
        }
        public Task DownloadFile(string url,string targetFile,Action<int>? progress,
            IDictionary<string,string>? headers,double timeout,CancellationToken cancelToken)
        {
            File.Copy(Local(url),targetFile,true);
            if (corrupt)
            {
                using var file = File.OpenWrite(targetFile);
                file.WriteByte(0);
            }
            return Task.CompletedTask;
        }
        public Task<byte[]> DownloadBytes(string url,IDictionary<string,string>? headers,double timeout) =>
            File.ReadAllBytesAsync(Local(url));
        public Task<string> DownloadString(string url,IDictionary<string,string>? headers,double timeout) =>
            File.ReadAllTextAsync(Local(url));
    }

    internal static async Task<int> Run(string dir,string version)
    {
        var release = SemanticVersion.Parse(version);
        foreach (bool corrupt in dir == "github" ? new[] {false} : new[] {false,true})
        {
            var cache = Directory.CreateTempSubdirectory("FrameAtTimeTests-");
            try
            {
                var locator = new TestVelopackLocator(Updates.Id,"0.0.0",cache.FullName);
                var source = new SimpleWebSource(Updates.Feed,dir == "github" ? null : new Files(dir,corrupt));
                var manager = new UpdateManager(source,locator:locator);
                var info = await manager.CheckForUpdatesAsync();
                if (info?.TargetFullRelease.Version.CompareTo(release) != 0)
                    throw new Exception("Unexpected version in release feed");
                var updater = new Updates(manager,locator);
                var result = await updater.Check();
                Console.WriteLine(result);
                bool expected = !corrupt && !release.IsPrerelease;
                if (result.Contains("is ready") != expected ||
                    (manager.UpdatePendingRestart != null) != expected)
                    throw new Exception("Updater download or verification failed");
            }
            finally { cache.Delete(true); }
        }
        return 0;
    }
}
