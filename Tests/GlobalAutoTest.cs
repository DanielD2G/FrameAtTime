using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using FrameAtTime;

internal static class GlobalAutoTest
{
    internal static void Policy()
    {
        string folder=AppContext.BaseDirectory;
        string pacer=Path.Combine(folder,Injector.Library);
        if(File.Exists(pacer))
        {
            var expected=typeof(Injector).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .Single(a=>a.Key=="PacerSha256").Value;
            if(expected!=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(pacer))))
                throw new Exception("Stale Pacer hash after rebuilding the native limiter");
        }
        if(GameDetection.Recognized(Path.Combine(folder,"SomeLauncher.exe"),0,0,true) ||
           GameDetection.Recognized(Path.Combine(folder,"CrashReportClient.exe"),0,0,true) ||
           GameDetection.Recognized(Path.Combine(folder,"Fake.exe.bak"),0,0,true) ||
           GameDetection.Recognized(Path.Combine(folder,"Unknown.exe"),0,0,false) ||
           !GameDetection.Recognized(Path.Combine(folder,"Registered.exe"),0,0,true))
            throw new Exception("Global game recognition policy");
        Console.WriteLine("Auto global rejects unknown applications and launchers.");
    }

    internal static async Task Run(MainWindow win,GameHistory history,string settings,Action<nint> focus,
        Action<ButtonBase> click,Action<string> capture)
    {
        void Assert(bool ok,string label)
        {
            if(!ok) throw new Exception($"{label}: {win.Status.Text} / {win.StateLabel.Text} / {win.Notice.Text}");
            Console.WriteLine(label);
        }
        async Task Wait(Func<bool> condition,string label)
        {
            for(int i=0;i<90 && !condition();i++) await Task.Delay(100);
            Assert(condition(),label);
        }
        async Task Play(string path,string args,Func<Process,Task> test)
        {
            using var game=Process.Start(new ProcessStartInfo(path,args) {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true })!;
            var drain=game.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
            try
            {
                await Wait(()=>{game.Refresh(); return game.MainWindowHandle!=0;},args+" ready");
                focus(game.MainWindowHandle);
                await test(game);
            }
            finally
            {
                focus(0);
                game.StandardInput.Close();
                await game.WaitForExitAsync();
                await drain;
            }
        }

        Directory.CreateDirectory(settings);
        string probe=Path.Combine(settings,"FrameAtTime.Probe.exe");
        string dll=Path.Combine(settings,Injector.Library);
        string marker=Path.Combine(settings,"EasyAntiCheat");
        File.Copy(Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Probe.exe"),probe);
        File.Copy(Path.Combine(AppContext.BaseDirectory,Injector.Library),dll);
        win.CreateTray();
        win.StartWatcher();
        Assert(win.GlobalAuto.IsVisible && win.GlobalAuto.IsChecked==false && win.Home.Selected==null,"Default off, empty library");
        capture("global-off");
        click(win.HudButton);
        await Play(probe,"--source 90",async game=>{
            await Task.Delay(2600);
            Assert(win.Idle && history.Read().Count==0,"Off leaves new game untouched");
            click(win.GlobalAuto);
            capture("global-on");
            var restored=new MainWindow(history,()=>0,settings);
            restored.StartWatcher();
            Assert(restored.GlobalAuto.IsChecked==true,"Persisted in new window");
            restored.Quit();
            win.ToTray();
            await Wait(()=>win.Plot.Limiting && win.StateLabel.Text.StartsWith("Auto"),"New game automatically paced");
            Assert(!win.Hud.IsVisible && !win.IsVisible && win.Target.Text==Displays.ForWindow(game.MainWindowHandle).Maximum.ToString(),
                "Tray, HUD off, game display maximum");
            win.Restore(false);
            capture("global-live");
            win.ToTray();
            focus(0);
            await Task.Delay(900);
            Assert(win.Plot.Limiting,"Alt+Tab keeps the limit");
            focus(game.MainWindowHandle);
            win.LimitShortcut();
            await Task.Delay(2700);
            Assert(win.Idle && history.Read().Single().Runs.Any(r=>r.Mode=="Auto"),"Shortcut stop respected and Auto history saved");
        });
        await Play(probe,"--plain12 90",async game=>{
            await Wait(()=>win.Plot.Limiting && win.StateLabel.Text.StartsWith("Auto"),"Reopened game, D3D12 without built-in integration");
            var tray=win.OpenTrayMenu();
            var item=tray.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"Auto global"));
            Assert(item.IsChecked,"Tray matches main switch");
            tray.IsOpen=false;
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert(win.Idle && win.GlobalAuto.IsChecked==false && !File.Exists(Path.Combine(settings,"auto-global.on")),
                "Disabling from tray releases global limit");
            win.StartOutput(probe,game.Id,30);
            click(win.GlobalAuto);
            await Task.Delay(2600);
            click(win.GlobalAuto);
            Assert(win.Plot.Limiting && win.StateLabel.Text.Contains("Fijo") && win.Plot.Target==30,
                "Manual session keeps priority");
            click(win.ApplyButton);
        });
        click(win.HudButton);
        click(win.GlobalAuto);
        File.WriteAllText(marker,"");
        await Play(probe,"--source 90",async game=>{
            await Wait(()=>win.Notice.Text.Contains("anticheat",StringComparison.OrdinalIgnoreCase) &&
                win.Notice.Text.Contains("protegido"),"Protection marker detected even for integrated game");
            Assert(win.Idle && !win.Plot.Limiting && !win.Hud.IsVisible && !win.Watching,"Protected game skipped");
            File.Delete(marker);
            focus(0);
            await Task.Delay(850);
            focus(game.MainWindowHandle);
            await Task.Delay(2700);
            Assert(win.Idle && !win.Plot.Limiting,"Protected launch stays excluded after a focus change");
        });
        await Play(probe,"--source 90",async game=>{
            await Wait(()=>win.Plot.Limiting && win.StateLabel.Text.StartsWith("Auto"),"Global Auto overrides old fixed preset");
            File.WriteAllText(marker,"");
            await Wait(()=>win.Idle && !win.Plot.Limiting,"Late protection marker stops global session");
        });
        File.Delete(marker);
        await Play(probe,"--source 90",async game=>{
            await Wait(()=>win.Plot.Limiting && win.Hud.IsVisible,"Watcher ready for next launch with HUD");
            string other=Path.Combine(AppContext.BaseDirectory,"FrameAtTime.Probe.exe");
            bool Pacing(string file) => win.Plot.Limiting && win.Status.ToolTip?.ToString()==file;
            await Play(other,"--source12 90",async second=>{
                await Wait(()=>Pacing(other),"Foreground changes to second game");
                using var previous=new PresentStream(game.Id,game.MainWindowHandle);
                bool released=false;
                await Wait(()=>{previous.Read((rate,_)=>released=rate==0); return released;},"First game released");
                focus(game.MainWindowHandle);
                await Wait(()=>Pacing(probe),"Focus returns to first game");
                Assert(Equals(win.ApplyButton.Content,"Detener"),"Single button in stop mode");
                click(win.ApplyButton);
                await Task.Delay(2700);
                Assert(win.Idle && !win.Plot.Limiting,"Main button stops Auto for this launch");
                focus(second.MainWindowHandle);
                await Wait(()=>Pacing(other),"Stop leaves second game eligible");
            });
        });
        await Wait(()=>win.Idle && win.GlobalAuto.IsChecked==true,"Game exit returns to watch");
        click(win.GlobalAuto);
        File.Delete(dll);
        File.Delete(probe);
        File.Delete(Path.Combine(settings,"history.json"));
        File.Delete(Path.Combine(settings,"meter.off"));
        Directory.Delete(settings);
    }
}
