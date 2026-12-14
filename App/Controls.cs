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
        bool enabled=Watching?Hud.IsVisible:PreviewAvailable || mode==Mode.Waiting ? meterEnabled :
            quickWindow!=0?!quickHidden:Hud.IsVisible;
        MarkTool(HudButton,enabled);
        string action=enabled?"Ocultar":"Mostrar";
        HudButton.ToolTip=action+" los FPS durante el juego"+(HasShortcut?"   ·   Ctrl + Alt + F":"");
    }
    void RefreshApply()
    {
        bool applied=mode==Mode.Output && draftAuto==automatic &&
            int.TryParse(Target.Text,out int rate) && rate==limitCeiling;
        ApplyButton.IsEnabled=!applied && mode is not (Mode.Replay or Mode.Waiting) && (!Idle || Home.Selected!=null);
        ApplyButton.Content=applied?(confirmed?"Aplicado":"Iniciando"):mode==Mode.Profile?"Guardar":mode==Mode.Waiting?"En espera":"Aplicar";
        ApplyButton.Style=(Style)FindResource(applied && confirmed?"Applied":"Primary");
        ApplyButton.ToolTip=mode==Mode.Profile?"Guardar el perfil y reiniciar el juego para aplicarlo":
            applied?"Editá los FPS o cambiá de modo para aplicar otro límite":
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
        bool profile=mode==Mode.Profile;
        bool canSetMode=Idle || waiting || mode==Mode.Tracking || output;
        ReturnHome.Visibility=VisibleIf(HistoryAvailable || profile && trace==null && panel==null);
        ReturnHome.Content=HistoryAvailable?(history?"Ver en vivo":"Historial"):"‹  Volver";
        ReturnHome.ToolTip=HistoryAvailable?"Alternar entre el historial y el gráfico en vivo":"Cerrar esta vista y volver al inicio";
        GamePicker.Visibility=VisibleIf(Idle && !first);
        Status.Visibility=VisibleIf(!Idle || first);
        if(first) { Status.Text="Sin juego seleccionado"; Status.ToolTip=null; }
        AutoButton.Visibility=VisibleIf(!Idle && (!profile || trace!=null || panel!=null));
        SessionState.Visibility=VisibleIf(Idle || output || waiting || mode==Mode.Tracking);
        Indicator.Fill=StateLabel.Foreground=(Brush)FindResource(output && confirmed?"ActiveSignal":"Muted");
        StateLabel.ToolTip=null;
        StateLabel.Text=output?$"Fijo · {fps} FPS":waiting?"Esperando juego":mode==Mode.Tracking?"Midiendo":"Sin límite";
        if(output && !confirmed) StateLabel.Text="Conectando";
        else if(output && automatic) ShowAuto();
        HudButton.IsEnabled=!waiting;
        RefreshHud();
        RateControls.Visibility=VisibleIf(mode!=Mode.Replay);
        Modes.Visibility=VisibleIf(canSetMode);
        Modes.IsEnabled=Target.IsEnabled=!waiting && !first;
        MarkTool(AutoMode,draftAuto);
        MarkTool(FixedMode,!draftAuto);
        Target.ToolTip=draftAuto && canSetMode?"Máximo de FPS para Auto":"FPS objetivo";
        RefreshApply();
        InputRate.Text="";
        Home.Guide(draftAuto,history && !Idle);
        Notice.Text=profile?"Reiniciá el juego después de guardar.":
            canSetMode && !waiting?(draftAuto?"Auto ajusta hasta el máximo elegido.":"Fijo mantiene los FPS elegidos."):"";
        if(waiting) Notice.Text="Podés cerrar a la bandeja.";
        if(output) ShowLimitHint();
        if(first) Notice.Text=meterEnabled?"El HUD aparece al abrir el juego.":"Activá HUD para ver los FPS al jugar.";
    }

    void ShowLimitHint()
    {
        Notice.Text=ApplyButton.IsEnabled?"Pulsá Aplicar para confirmar los cambios.":
            renderer is { SupportsTiming:false } && pacing.Settings(outputDisplay!)!=0?
                "Límite básico activo. Reiniciá el juego para usar las mejoras.":
            ActiveLimit!=limitCeiling?$"Margen VRR activo · máximo {ActiveLimit} FPS":
            !automatic && pacing.EffectiveHz(fps,outputDisplay!)!=fps?
                $"Refresco fijo · {pacing.EffectiveHz(fps,outputDisplay!):0.###} FPS":
            automatic?$"Auto · máximo {ActiveLimit} FPS":"Límite fijo dentro del juego";
    }

    void ToggleHudClick(object sender,RoutedEventArgs e)
    {
        CancelComparison();
        if(PreviewAvailable) SetMeter(!meterEnabled);
        else if(quickWindow!=0)
        {
            quickHidden=!quickHidden;
            WatchGame();
        }
        else ToggleOverlay();
        if(PreviewAvailable) RefreshControls(); else RefreshHud();
    }
}
