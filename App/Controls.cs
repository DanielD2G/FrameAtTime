using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FrameAtTime;

public partial class MainWindow
{
    bool draftAuto=true, customCap;
    int defaultCap=60;
    static Visibility VisibleIf(bool visible) => visible?Visibility.Visible:Visibility.Collapsed;

    void SelectControls()
    {
        if(Idle)
        {
            var game=Home.Selected;
            GameName.Text=game?.Name??"Elegir juego";
            GamePicker.ToolTip=game==null?"Elegir una ventana o buscar un archivo .exe":$"Cambiar juego · {game.Path}";
            draftAuto=true;
            if(game!=null && presets.TryGetValue(game.Path,out var preset))
                (defaultCap,draftAuto)=preset;
            else
            {
                try { defaultCap=Displays.ForWindow(hwnd).Maximum; }
                catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                { defaultCap=60; }
            }
            Target.Text=defaultCap.ToString();
            customCap=game!=null && presets.ContainsKey(game.Path);
        }
        RefreshControls();
    }

    // The controller can be on a different screen from the game.
    void FollowDisplay(nint window)
    {
        if(customCap || !draftAuto || !Idle) return;
        try
        {
            defaultCap=Displays.ForWindow(window).Maximum;
            Target.Text=defaultCap.ToString();
            customCap=false;
        }
        catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    void MarkTool(Button button,bool on)
    {
        button.Background=on?(Brush)FindResource("Tint"):(button==HudButton || button==Pin)?(Brush)FindResource("Surface"):Brushes.Transparent;
        button.Foreground=(Brush)FindResource(on?"ActiveSignal":"Muted");
        button.BorderBrush=on?(Brush)FindResource("ActiveSignal"):(button==HudButton || button==Pin)?(Brush)FindResource("BorderBrush"):Brushes.Transparent;
        System.Windows.Automation.AutomationProperties.SetItemStatus(button,on?"Activado":"Desactivado");
    }
    void RefreshHud()
    {
        bool enabled=Watching?Hud.IsVisible:Idle || mode==Mode.Waiting ? meterEnabled :
            quickWindow!=0?!quickHidden:Hud.IsVisible;
        MarkTool(HudButton,enabled);
        string action=enabled?"Ocultar":"Mostrar";
        HudButton.ToolTip=action+" los FPS durante el juego"+(HasShortcut?"   ·   Ctrl + Alt + F":"");
    }
    bool HasLimitChanges => mode==Mode.Output && (draftAuto!=automatic ||
        !TryReadTarget(out int rate) || rate!=limitCeiling);

    void RefreshApply()
    {
        bool stop=mode==Mode.Output && !HasLimitChanges;
        bool waiting=mode==Mode.Waiting;
        ApplyButton.IsEnabled=!Idle || Home.Selected!=null;
        ApplyButton.Content=waiting?"Cancelar":stop?"Detener":"Aplicar";
        ApplyButton.Style=(Style)FindResource(stop || waiting?"StopAction":"Primary");
        ApplyButton.ToolTip=waiting?"Cancelar la espera":stop?"Detener el límite":
            Idle && Home.Selected==null?"Primero elegí un juego":"Aplicar el límite · Enter";
    }
    void PickAuto(object sender,RoutedEventArgs e) => PickMode(true);
    void PickFixed(object sender,RoutedEventArgs e) => PickMode(false);
    void PickMode(bool adaptive)
    {
        if(adaptive && !draftAuto)
        {
            var path=Idle?Home.Selected?.Path:exe;
            int maximum=outputDisplay?.Maximum??defaultCap;
            if(outputDisplay==null)
            {
                try {maximum=Displays.ForWindow(Watching?lastWindow:hwnd).Maximum;}
                catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception) {maximum=60;}
            }
            bool explicitCap=autoCaps.TryGetValue(path??"",out int ceiling);
            Target.Text=(explicitCap?Math.Min(maximum,ceiling):maximum).ToString();
            customCap=explicitCap;
        }
        draftAuto=adaptive;
        RefreshControls();
    }

    void RefreshControls()
    {
        bool output=mode==Mode.Output;
        bool waiting=mode==Mode.Waiting;
        bool first=Idle && Home.Selected==null;
        bool history=Home.Visibility==Visibility.Visible;
        ReturnHome.Visibility=VisibleIf(!Idle);
        ReturnHome.Content=history?"Ver en vivo":"Historial";
        ReturnHome.ToolTip="Alternar entre el historial y el gráfico en vivo";
        GamePicker.Visibility=VisibleIf(Idle && !first);
        Status.Visibility=VisibleIf(!Idle || first);
        if(first) { Status.Text=globalEnabled?"Esperando juego":"Sin juego seleccionado"; Status.ToolTip=null; }
        Indicator.Fill=StateLabel.Foreground=(Brush)FindResource(output && confirmed?"ActiveSignal":"Muted");
        StateLabel.ToolTip=null;
        StateLabel.Text=output?$"Fijo · {fps} FPS":waiting?"Esperando juego":"Sin límite";
        if(output && !confirmed) StateLabel.Text="Conectando";
        else if(output && automatic) ShowAuto();
        HudButton.IsEnabled=!waiting;
        RefreshHud();
        Modes.IsEnabled=Target.IsEnabled=!waiting && !first;
        MarkTool(AutoMode,draftAuto);
        MarkTool(FixedMode,!draftAuto);
        Target.ToolTip=draftAuto?"Máximo de FPS para Auto":"FPS objetivo";
        RefreshApply();
        InputRate.Text="";
        Home.Guide(draftAuto,history && !Idle,globalEnabled);
        Notice.Text=draftAuto?"Auto ajusta hasta el máximo elegido.":"Fijo mantiene los FPS elegidos.";
        if(waiting) Notice.Text="Podés cerrar a la bandeja.";
        if(output) ShowLimitHint();
        if(first) Notice.Text=meterEnabled?"El HUD aparece al abrir el juego.":"Activá HUD para ver los FPS al jugar.";
        if(Idle && globalEnabled) Notice.Text="Auto global · solo juegos offline sin anticheat";
    }

    void ShowLimitHint()
    {
        Notice.Text=HasLimitChanges?"Pulsá Aplicar para confirmar los cambios o Esc para descartarlos.":
            pacing.Enabled && renderer is { SupportsLowLatency:false }?
                "Reiniciá el juego para usar todas las mejoras de baja latencia.":
            renderer is { SupportsTiming:false } && pacing.Mode==RefreshMode.Fixed?
                "Límite básico activo. Reiniciá el juego para usar el refresco fijo.":
            ActiveLimit!=limitCeiling?$"Margen VRR activo · máximo {ActiveLimit} FPS":
            !automatic && pacing.EffectiveHz(fps,outputDisplay!)!=fps?
                $"Refresco fijo · {pacing.EffectiveHz(fps,outputDisplay!):0.###} FPS":
            automatic?$"Auto · máximo {ActiveLimit} FPS"+(pacing.Enabled?" · Baja latencia":""):
            pacing.Enabled?"Baja latencia activada":"Límite fijo dentro del juego";
    }

    void ToggleHudClick(object sender,RoutedEventArgs e)
    {
        CancelComparison();
        if(Idle) SetMeter(!meterEnabled);
        else if(quickWindow!=0)
        {
            quickHidden=!quickHidden;
            WatchGame();
        }
        else ToggleOverlay();
        if(Idle) RefreshControls(); else RefreshHud();
    }
}
