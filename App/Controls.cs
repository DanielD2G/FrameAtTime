using System.Windows;
using System.Windows.Media;

namespace FrameAtTime;

public partial class MainWindow
{
    bool SelectedSession => Home.Selected?.Path.Equals(exe,StringComparison.OrdinalIgnoreCase)==true &&
        mode is Mode.Output or Mode.Waiting or Mode.Tracking;

    string EffectsFor(string path) => mode==Mode.Output && windowWarp && path.Equals(exe,StringComparison.OrdinalIgnoreCase)
        ? "Window Warp activo" : DlssProfiles.ForGame(path);

    void SelectControls()
    {
        if(Home.Selected is not { } game) return;
        bool live=SelectedSession && mode!=Mode.Tracking;
        bool remembered=presets.TryGetValue(game.Path,out var preset);
        Home.Adaptive=live?automatic:!remembered || preset.auto;
        int maximum=live?limitCeiling:preset.cap;
        if(maximum<20)
        {
            try { maximum=Displays.ForWindow(hwnd).Maximum; }
            catch(InvalidOperationException) { maximum=60; }
        }
        Home.Cap.Text=maximum.ToString();
        Home.EffectsLabel.Text=EffectsFor(game.Path);
        RefreshControls();
    }

    void RefreshControls()
    {
        bool output=mode==Mode.Output;
        bool editable=output && !windowWarp;
        AutoButton.Visibility=Meter.Visibility==Visibility.Visible && (mode!=Mode.Profile || trace!=null || panel!=null)
            ? Visibility.Visible:Visibility.Collapsed;
        LimitType.Content=editable?(automatic?"Auto · máximo  ▾":"Fijo  ▾"):mode==Mode.Profile?"Perfil NVIDIA":mode==Mode.Waiting?"Al abrir el juego":"Objetivo";
        LimitType.IsEnabled=editable;
        ApplyButton.Content=mode==Mode.Profile?"Guardar perfil":automatic?"Aplicar máximo":"Aplicar límite";
        HudButton.Content=Hud.IsVisible?"Ocultar HUD":"Mostrar HUD";
        HudButton.IsEnabled=mode!=Mode.Waiting;
        if(quickWindow!=0) HudButton.Content=quickHidden?"Activar HUD":"Desactivar HUD";
        if(PreviewAvailable && mode==Mode.Profile) HudButton.Content="Medir FPS";
        RateControls.Visibility=mode is Mode.Tracking or Mode.Replay ? Visibility.Collapsed:Visibility.Visible;
        GameMeasure.Visibility=output?Visibility.Visible:Visibility.Collapsed;
        GameMeasure.Content=trace==null?"Medir FPS del juego":"PresentMon activo";
        GameMeasure.IsEnabled=trace==null;
        EffectStatus.Text=mode switch {
            Mode.Rtx=>$"Estudio RTX · {rtx.Label}   ·   Reflex {rtx.ReflexLabel}   ·   FG {(rtx.Factor>1?rtx.Factor+"×":"off")}",
            Mode.Warp=>"Late Warp activo · prueba local",
            Mode.Output=>Hud.Effects.Text+"   ·   Salida en ventana",
            Mode.Profile=>ProfileEffects()+"   ·   Requiere reinicio del juego",
            _=>DlssProfiles.Disabled
        };
        if(Home.Selected==null) return;
        bool active=SelectedSession && output;
        bool waiting=SelectedSession && mode==Mode.Waiting;
        bool busy=!SelectedSession && mode is Mode.Output or Mode.Waiting or Mode.Tracking or Mode.Rtx;
        Home.StateLabel.Text=active?$"{(automatic?"Auto":"Fijo")} activo   ·   {fps} FPS":
            waiting?"Esperando el juego":SelectedSession?"Midiendo sin límite":"Límite de salida apagado";
        Home.StateLabel.Foreground=(Brush)FindResource(active?"ActiveSignal":"Ink");
        Home.Enable.Content=active?"Aplicar cambios":waiting?"Cancelar espera":"Activar límite";
        Home.Enable.IsEnabled=!busy && !(active && windowWarp);
        Home.StopLimit.Visibility=active?Visibility.Visible:Visibility.Collapsed;
        Home.Kind.IsEnabled=Home.Cap.IsEnabled=!busy && !waiting && !(active && windowWarp);
        Home.Kind.Content=Home.Adaptive?"Automático   ▾":"Fijo   ▾";
        Home.CapCaption.Text=Home.Adaptive?"Máximo":"Objetivo";
        Home.LimitHelp.Text=busy?"Para cambiar de juego, primero detené la sesión activa.":
            Home.Adaptive?"Auto ajusta la salida de la ventana según el rendimiento, hasta el máximo elegido.":
            "Mantiene la salida de la ventana en el objetivo. El motor del juego sigue a su ritmo.";
        Home.MeasureButton.Content=active?"Medir juego":"Medir FPS";
        Home.MeasureButton.IsEnabled=!busy && !waiting && !(SelectedSession && trace!=null);
    }

    void ToggleHudClick(object sender,RoutedEventArgs e)
    {
        if(quickWindow!=0)
        {
            quickHidden=!quickHidden;
            WatchGame();
            RefreshControls();
            return;
        }
        if(PreviewAvailable && mode==Mode.Profile)
        {
            int id=Running(exe).FirstOrDefault();
            if(id==0) { Status.Text="Abrí el juego antes de medir."; return; }
            processId=id;
            MonitorGame(false);
            return;
        }
        ToggleOverlay();
    }
    void MeasureClick(object sender,RoutedEventArgs e) { LinkGameTelemetry(true); RefreshControls(); }
    void LimitTypeClick(object sender,RoutedEventArgs e)
    {
        if(mode!=Mode.Output || windowWarp) return;
        Choose(LimitType,["Automático","Fijo"],automatic?0:1,i=>{
            try { ChangeLimit(limitCeiling,i==0); }
            catch(Exception ex) { Error(ex); }
        });
    }
}
