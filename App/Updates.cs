using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Velopack;
using Velopack.Locators;

namespace FrameAtTime;

internal sealed class Updates
{
    internal const string Id = "FrameAtTimeDesktop";
    internal const string Feed = "https://github.com/DanielD2G/FrameAtTime/releases/latest/download/";
    readonly UpdateManager manager;
    readonly IVelopackLocator locator;
    readonly CancellationTokenSource closing = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromHours(4) };
    VelopackAsset? ready;
    Task<string>? checking;
    internal bool Pending => ready != null;

    internal string Label => ready != null ? $"Update ready · v{ready.Version}" :
        checking is { IsCompleted: false } ? "Checking for updates…" : $"Check for updates · v{manager.CurrentVersion}";

    internal Updates(UpdateManager manager, IVelopackLocator locator)
    {
        this.manager = manager;
        this.locator = locator;
        timer.Tick += async (_,_) => await Check();
    }

    internal static Updates? Start()
    {
        try
        {
            using var user = WindowsIdentity.GetCurrent();
            if (new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator)) return null;
            var manager = new UpdateManager(Feed);
            if (!manager.IsInstalled || manager.IsPortable || manager.AppId != Id) return null;
            var updates = new Updates(manager, VelopackLocator.Current);
            updates.timer.Start();
            _ = updates.Check();
            return updates;
        }
        catch (Exception ex) { Trace.WriteLine(ex); return null; }
    }

    internal static bool Accept(VelopackAsset asset, SemanticVersion current) =>
        asset.PackageId == Id && asset.Type == VelopackAssetType.Full &&
        asset.Version is { IsPrerelease: false, HasMetadata: false } && asset.Version.CompareTo(current) > 0 &&
        asset.FileName == $"{Id}-{asset.Version}-full.nupkg" && asset.Size is > 0 and <= 128 * 1024 * 1024 &&
        asset.SHA256 is { Length: 64 } && asset.SHA256.All(Uri.IsHexDigit);

    internal Task<string> Check()
    {
        if (checking is { IsCompleted: false }) return checking;
        return checking = CheckCore();
    }

    async Task<string> CheckCore()
    {
        if (ready != null) return ReadyMessage();
        try
        {
            var update = await manager.CheckForUpdatesAsync();
            if (update == null) return $"Frame At Time v{manager.CurrentVersion} is up to date.";
            var target = update.TargetFullRelease;
            if (update.IsDowngrade || !Accept(target, manager.CurrentVersion!) || update.DeltasToTarget.Length > 0)
                throw new InvalidDataException("Unexpected update metadata.");
            closing.Token.ThrowIfCancellationRequested();
            await manager.DownloadUpdatesAsync(update, cancelToken: closing.Token);
            closing.Token.ThrowIfCancellationRequested();
            Verify(target);
            ready = target;
            return ReadyMessage();
        }
        catch (Exception ex)
        {
            Trace.WriteLine(ex);
            return "Could not verify a new version. Your current installation is unchanged. Frame At Time will retry automatically.";
        }
    }

    string ReadyMessage() => $"Version {ready!.Version} is ready. Choose Exit and update from the tray menu to install it.";

    void Verify(VelopackAsset asset)
    {
        using var file = File.OpenRead(Path.Combine(locator.PackagesDir!, asset.FileName));
        if (file.Length != asset.Size ||
            !string.Equals(Convert.ToHexString(SHA256.HashData(file)),asset.SHA256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Update checksum mismatch.");
    }

    static bool AnotherInstance()
    {
        foreach (var other in Process.GetProcessesByName("FrameAtTime"))
        {
            using (other)
            {
                if (other.Id == Environment.ProcessId) continue;
                try
                {
                    if (string.Equals(ExecutablePath.ForPid(other.Id),Environment.ProcessPath,
                        StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch (Win32Exception) { if (!other.HasExited) return true; }
            }
        }
        return false;
    }

    internal void OnExit()
    {
        timer.Stop();
        closing.Cancel();
        if (ready == null) return;
        try
        {
            if (AnotherInstance()) return;
            Verify(ready);
            manager.WaitExitThenApplyUpdates(ready, silent:true, restart:false);
        }
        catch (Exception ex) { Trace.WriteLine(ex); }
    }
}

public partial class MainWindow
{
    Updates? updates;
    internal void StartUpdates()
    {
        updates = Updates.Start();
        Closed += (_,_) => updates?.OnExit();
    }

    async void CheckUpdates()
    {
        if (updates == null) return;
        var message = await updates.Check();
        if (IsLoaded) MessageBox.Show(this,message,"Frame At Time updates",MessageBoxButton.OK,MessageBoxImage.Information);
    }
}
