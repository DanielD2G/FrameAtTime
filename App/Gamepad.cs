using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace FrameAtTime;

internal enum LimitKind { Off, Adaptive, Fixed }
internal enum PadAction { None, Toggle, Up, Down, Left, Right, Less, More, Apply, Cancel }

// Standard XInput button bits. Read only, so the game retains its own input.
internal sealed class PadInput
{
    [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint index,out State state);
    [StructLayout(LayoutKind.Sequential)]
    struct State { public uint Packet; public ushort Buttons; public byte LT,RT; public short LX,LY,RX,RY; }
    readonly long[] retry=new long[4];
    readonly ushort[] previous=new ushort[4];
    int owner=-1;
    long repeatAt;
    public void Release() => owner=-1;
    public PadAction Poll(bool open)
    {
        long now=Environment.TickCount64;
        for(int index=0;index<4;++index)
        {
            if(retry[index]>now || (open && owner>=0 && index!=owner)) continue;
            if(XInputGetState((uint)index,out var state)!=0)
            {
                retry[index]=now+1500;
                previous[index]=0;
                if(owner==index) { Release(); return PadAction.Cancel; }
                continue;
            }
            var action=Read(index,state.Buttons,now,open);
            if(action!=PadAction.None) return action;
        }
        return PadAction.None;
    }
    internal PadAction Read(int slot,ushort buttons,long now,bool open)
    {
        if(open && owner>=0 && owner!=slot) return PadAction.None;
        int old=previous[slot];
        previous[slot]=buttons;
        int pressed=buttons & ~old;
        const int chord=0x4030;
        if((buttons&chord)==chord && (old&chord)!=chord)
        {
            owner=slot;
            return PadAction.Toggle;
        }
        if(!open) return PadAction.None;
        if((pressed&0x2000)!=0) return PadAction.Cancel;
        if((pressed&0x1000)!=0) return PadAction.Apply;
        if((pressed&1)!=0) return PadAction.Up;
        if((pressed&2)!=0) return PadAction.Down;
        int adjust=buttons&0x30C;
        if(adjust==0 || (pressed&adjust)==0 && now<repeatAt) return PadAction.None;
        repeatAt=now+((pressed&adjust)!=0?400:105);
        return adjust switch {4=>PadAction.Left,8=>PadAction.Right,256=>PadAction.Less,512=>PadAction.More,_=>PadAction.None};
    }
}

public partial class MainWindow
{
    readonly PadInput gamepad=new();
    readonly DispatcherTimer padTimer=new() { Interval=TimeSpan.FromMilliseconds(40) };
    nint padWindow;
    int padPid, padRow, padCap, padMax, padAutoCap, padFixedCap;
    bool padHud, wasVisible;
    LimitKind padKind;
    internal bool PadOpen => padWindow!=0;

    void PollPad()
    {
        if(exiting || !IsEnabled || GetForegroundWindow()!=padWindow && PadOpen)
        {
            DismissPad();
            return;
        }
        var action=gamepad.Poll(PadOpen);
        if(action!=PadAction.None) HandlePad(action);
    }

    void DismissPad()
    {
        if(!PadOpen) return;
        Hud.Controls.Visibility=Visibility.Collapsed;
        Hud.Height=Overlay.CompactHeight;
        if(!wasVisible || GetForegroundWindow()!=padWindow) Hud.Hide();
        gamepad.Release();
        padWindow=0;
    }

    internal void HandlePad(PadAction action)
    {
        var window=GetForegroundWindow();
        GetWindowThreadProcessId(window,out int pid);
        if(PadOpen && (window!=padWindow || pid!=padPid || action is PadAction.Cancel or PadAction.Toggle))
        {
            DismissPad();
            return;
        }
        if(!PadOpen)
        {
            if(action!=PadAction.Toggle || !CanControl(pid) || !MatchGame(window,pid,out string game)) return;
            CancelComparison();
            try { padMax=Displays.ForWindow(window).Maximum; }
            catch(Exception ex) { Notice.Text=ex.Message; return; }
            if(padMax<20) return;
            padWindow=window;
            padPid=pid;
            padRow=0;
            padKind=mode!=Mode.Output?LimitKind.Off:automatic?LimitKind.Adaptive:LimitKind.Fixed;
            var preset=SelectedLimit(game);
            padAutoCap=Math.Min(padMax,autoCaps.TryGetValue(game,out var remembered)?remembered:padMax);
            padFixedCap=padMax;
            if(preset.cap>0)
            {
                if(preset.auto) padAutoCap=Math.Min(preset.cap,padMax);
                else padFixedCap=Math.Min(preset.cap,padMax);
            }
            padCap=padKind==LimitKind.Fixed?padFixedCap:padAutoCap;
            wasVisible=padHud=Hud.IsVisible;
            if(!Watching && PreviewAvailable)
            {
                Hud.Reset("Controles de juego",0,false);
                Hud.Clear("Activá el medidor para ver los FPS");
            }
            Hud.Height=410;
            Hud.Controls.Visibility=Visibility.Visible;
            PlaceHud(window);
            Hud.Show();
        }
        else if(action==PadAction.Apply)
        {
            DismissPad();
            if(!MatchGame(window,pid,out string path) || !CanControl(pid)) return;
            try
            {
                if(padKind==LimitKind.Off)
                {
                    if(mode==Mode.Output) EndOutput("Límite desactivado");
                    if(PreviewAvailable)
                    {
                        lastWindow=window; lastPid=pid;
                        muted=padHud?0:window;
                        if(padHud) WatchGame(manual:true); else StopMeter();
                        return;
                    }
                }
                else
                {
                    if(mode==Mode.Output) ChangeLimit(padCap,padKind==LimitKind.Adaptive);
                    else StartOutput(path,pid,padCap,auto:padKind==LimitKind.Adaptive,preferred:window);
                    quickWindow=window;
                    quickHidden=!padHud;
                    RefreshControls();
                }
                if(padHud) { PlaceHud(window); Hud.Show(); } else Hud.Hide();
            }
            catch(Exception ex) { Notice.Text=ex.Message; }
            return;
        }
        else if(action==PadAction.Up) padRow=(padRow+2)%3;
        else if(action==PadAction.Down) padRow=(padRow+1)%3;
        else if(action is PadAction.Left or PadAction.Right or PadAction.Less or PadAction.More)
        {
            int direction=action is PadAction.Right or PadAction.More?1:-1;
            if(action is PadAction.Less or PadAction.More) padRow=1;
            if(padRow==0)
            {
                if(padKind==LimitKind.Fixed) padFixedCap=padCap;
                if(padKind==LimitKind.Adaptive) padAutoCap=padCap;
                padKind=(LimitKind)(((int)padKind+direction+3)%3);
                padCap=padKind==LimitKind.Fixed?padFixedCap:padAutoCap;
            }
            if(padRow==1)
            {
                if(padKind==LimitKind.Off) padKind=LimitKind.Adaptive;
                int step=action is PadAction.Less or PadAction.More?5:1;
                padCap=Math.Clamp(padCap+direction*step,20,padMax);
            }
            if(padRow==2) padHud=!padHud;
        }
        Hud.ModeValue.Text=padKind switch {LimitKind.Adaptive=>"Automático",LimitKind.Fixed=>"Fijo",_=>"Desactivado"};
        Hud.CapValue.Text=padKind==LimitKind.Off?"—":$"{padCap} FPS";
        Hud.CapName.Text=padKind==LimitKind.Fixed?"FPS fijos":"Máximo automático";
        Hud.HudValue.Text=padHud?"Sí":"No";
        var rows=new[]{Hud.ModeRow,Hud.CapRow,Hud.HudRow};
        for(int i=0;i<rows.Length;i++)
        {
            rows[i].Background=i==padRow?(Brush)FindResource("Tint"):Brushes.Transparent;
            System.Windows.Documents.TextElement.SetForeground(rows[i],(Brush)FindResource(i==padRow?"ActiveSignal":"Ink"));
        }
    }
}
