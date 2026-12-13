<p align="center">
  <img src="docs/FrameAtTime.svg" width="82" alt="">
</p>
<h1 align="center">Frame At Time</h1>
<p align="center">
  Frame pacing, adaptive output and a live frametime graph for Windows.
</p>
<p align="center">
  <a href="https://github.com/DanielD2G/FrameAtTime/releases/latest/download/FrameAtTime-Setup.exe"><strong>Download Windows installer (.exe)</strong></a> ·
  <a href="README.es.md"><strong>Español</strong></a> ·
  <a href="#build-and-run">Build and run</a> ·
  <a href="#auto-fps">Auto FPS</a> ·
  <a href="docs/mediciones.md">Benchmarks</a> ·
  <a href="LICENSE">MIT license</a>
</p>

[![Windows CI and releases](https://github.com/DanielD2G/FrameAtTime/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/DanielD2G/FrameAtTime/actions/workflows/windows.yml)

Two runs can average 60 FPS and feel different. At 60 FPS, each frame should last about **16.67 ms**. Frame At Time shows how far individual frames stray from that target and lets you try different ways of pacing them.

| 60 FPS · Uneven frame delivery | 60 FPS · Steady frame delivery |
| :---: | :---: |
| ![Gray graph with varying frame intervals](docs/gray.png) | ![Green graph with consistent frame intervals](docs/green.png) |

These graphs replay two Assetto Corsa runs on a 120 Hz display. The steadier run also had a longer median delay from Present to display, **64.42 ms** versus **0.81 ms**. Several settings changed between runs. See the [test setup and data](docs/mediciones.md#resultado-a-60-fps) before choosing a preset.

## Game library and system tray

| Assetto Corsa history | Live limit in the Direct3D 11 test |
| :---: | :---: |
| ![Latest Assetto Corsa run](docs/home.png) | ![Live meter with the limit applied](docs/session.png) |

1. Choose **Añadir juego** and select an open window or the game's .exe. Click the game name to add or switch games later.
2. Choose **Auto** for an adaptive ceiling or **Fijo** for a fixed target. Enter the FPS and press **Aplicar** or **Enter**. If the game is closed, the app waits for it to open.
3. **Aplicado** confirms the active limit. Edit the number and press **Aplicar** again to change it, or **Detener** to stop.
4. The pin keeps the window on top. **HUD** toggles the in-game meter. Both buttons turn green when enabled. **Historial** and **Ver en vivo** switch between saved sessions and live data while pacing continues.

When a registered game comes to the foreground, the meter uses Windows Graphics Capture timestamps, even from the tray or while a driver profile is selected. It saves no images or history in preview mode. Windows may show a capture border. Use **HUD** before applying a limit to turn preview on or off. Only the primary instance watches for games.

| Shortcut | With a registered game in focus |
| --- | --- |
| **Ctrl + Alt + L** | Toggle the selected limit. Auto is the initial mode. |
| **Ctrl + Alt + F** | Show or hide the HUD. |
| **L3 + R3 + X** | Click both sticks and Xbox X together on an XInput controller to open or close HUD settings. |
| **D-pad** | Up/down selects mode, FPS or visibility. Left/right edits the value. |
| **LB / RB** | Adjust by 5 FPS. |
| **A / B** | Apply or cancel. Changing focus discards pending changes. |

![Controller settings](docs/controller.png)

The game can also receive the same buttons. **☰ → Cómo funciona** shows keyboard shortcut conflicts. **☰ → Medir FPS sin limitar** starts a PresentMon session. Windows may ask for permission. The HUD and library show which effects the app requested. DLSS, Frame Generation, Reflex and Warp start off. Existing NVIDIA profiles and in-game settings are preserved.

Choose a session from **Historial** to see its FPS trend, average and 99th percentile frame time. **Auto** shows the final target. Hover to see up to eight decisions. **Auto sugiere** replays up to 120 seconds of source rates. Existing caps, incomplete capture data and different displays can change the estimate. **☰ → Importar historial CSV** imports v1 captures matching the executable name.

**Minimize** and **X** keep active sessions running in the system tray. Click the tray icon to restore the window. Right-click to stop a session or **Salir de Frame At Time** and apply a pending update. Launching the app again restores the existing window. Use `--new-window` for an independent session.

Local history is limited to **512 KiB**, 64 games and 12 sessions per game. Only compact summaries and up to 64 graph points per session are kept in `%LOCALAPPDATA%\FrameAtTime\history.json`. Full CSV exports are off by default. **☰ → Guardar CSV en sesiones nuevas** enables separate files until you turn it off or exit. Explicit benchmarks always save a CSV. Exports are outside the history cap.

## Choose a mode

| Goal | Control | What changes |
| --- | --- | --- |
| Try it without a game | **☰ → Pruebas y herramientas → Prueba de Direct3D 11** | Runs a local moving scene. Change the target while it runs. |
| Adjust automatically | **Auto → Aplicar** | Paces a visible copy of a selected window. The game keeps rendering independently. |
| Set a persistent game limit | **☰ → Perfil NVIDIA → Guardar** | Saves an NVIDIA driver profile. Restart the game to pick up the setting. |
| Inspect frame delivery | **☰ → Medir FPS sin limitar** or **☰ → Pruebas y herramientas → Reproducir CSV** | Measures a selected process with PresentMon or replays a capture. |
| Pace a game you develop | [C++ integration](#engine-integration) | Controls the render loop directly before Present. |

## Install on Windows

Download and run **[FrameAtTime-Setup.exe](https://github.com/DanielD2G/FrameAtTime/releases/latest/download/FrameAtTime-Setup.exe)**. Setup checks for the [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0). The installer is unsigned. Windows may display a publisher warning. [Releases](https://github.com/DanielD2G/FrameAtTime/releases) include SHA-256 checksums.

**Automatic updates** start with the installer. If you use the original 0.1.0 ZIP, close it and run Setup once. Your profiles and captures stay in place. The installed app checks the latest stable GitHub release at launch and every four hours while running normally. It verifies the update package and applies it when you exit from the tray. Use **☰ → Buscar actualizaciones** to check manually. Preview versions are skipped. The JSON and NUPKG assets are for the updater.

The [portable ZIP](https://github.com/DanielD2G/FrameAtTime/releases/latest/download/FrameAtTime-win-x64.zip) uses manual updates. Extract the entire archive and run `FrameAtTime.exe`.

Both editions include PresentMon. For optional RTX Studio, run `& "$env:LOCALAPPDATA\FrameAtTimeDesktop\current\Get-Streamline.ps1"` in PowerShell after installation. The NVIDIA runtime is kept outside the update folder. For the portable ZIP, run `.\Get-Streamline.ps1 -Destination .` from the extracted folder.

## Build and run

Use **Windows x64**, the **.NET 8 SDK**, and **Visual Studio 2022 Build Tools** with Desktop development with C++, MSVC x64 and Windows SDK 10.0.26100 with C++/WinRT. Run these commands in PowerShell.

```powershell
git clone https://github.com/DanielD2G/FrameAtTime.git
cd FrameAtTime
.\build.cmd
.\out\FrameAtTime.exe
```

The build runs the deterministic tests. Keep the files in `out` together. A second PC needs the .NET 8 Desktop Runtime x64. Select **☰ → Pruebas y herramientas → Prueba del reloj local** to try the local CPU clock. Open **Prueba de Direct3D 11** to see the graph respond to a change from 120 to 60 FPS.

<p align="center">
  <img src="docs/overlay-change.png" alt="Overlay showing a change from 120 to 60 FPS, with the transition marked in yellow">
</p>

Press **Ctrl + Alt + F** to toggle the overlay. Gray indicates irregular timing or insufficient data. Green requires at least 30 consecutive intervals within both 1.5% and 0.25 ms of the target. After a fault, the graph needs 180 clean samples to turn green again.

## Auto FPS

1. Select the game, choose **Auto**, enter a ceiling and press **Aplicar**. You can arm it before opening a game. Choose **Fijo** for a fixed target.
2. Use windowed or borderless SDR. The app paces a captured copy of the window. The game keeps rendering independently. Capture can increase GPU load and latency.
3. The desktop graph shows the paced output. In the screenshot, **Pantalla 60 FPS** means one frame every 16.67 ms on average, while **Captura 120 FPS** is the input. The HUD highlights the input rate. With PresentMon connected, **Juego** shows presentations from the game. Use **☰ → Medir FPS del juego** to request permission if needed. Otherwise **Captura** measures Windows capture arrivals. **Pantalla** shows consecutive display timestamps. When those are missing the gray graph uses measured **Envíos** (submissions). History labels the same fallback if fewer than two valid display intervals or under 10% coverage are available.

| Lower load capacity | Recovery |
| --- | --- |
| ![Auto at 80 FPS](docs/auto-low.png) | ![Auto back at 90 FPS](docs/auto-high.png) |

Auto lowers the target after two slow one-second windows and raises it after four good windows. A failed increase triggers a cooldown. The included D3D11 scene exercised **90 → 80 → 90** with the HUD visible. Targets range from 20 FPS to the smaller of the requested ceiling and the display rate. The compositor uses one to four refreshes per output where possible and a high-resolution timer for intermediate rates. Fixed-refresh displays can still show uneven intervals, for example at 80 FPS on a 120 Hz display.

## Profiles, tracking and compatibility

- **NVIDIA profiles** persist after the utility closes. Check whether a profile covers multiple executables. Use **Restaurar límite NVIDIA anterior** to undo the change. **G-SYNC / VRR** shows the detected display state and suggests a cap.
- **PresentMon** is optional. Run `.\Tests\Get-PresentMon.ps1` to download and verify it. Live process tracking may request elevation. Open **☰ → Abrir carpeta de capturas** to find the CSV files in `%LOCALAPPDATA%\FrameAtTime\Captures`.
- **RTX Studio** runs DLSS, Reflex and Frame Generation in the included D3D12 scene on supported hardware. Run `.\Tests\Get-Streamline.ps1` before building to include it. Driver overrides require support from the game. [RTX integration and limitations](docs/rtx.md)
- **Game compatibility** varies. Frame At Time does not inject DLLs into games. Check the game's rules before using capture, overlays or monitoring. Anti-cheat compatibility is unverified.

## Engine integration

Include [FramePacer.hpp](Native/FramePacer.hpp) and keep one pacer per presentation thread. The host explicitly opts in for authorized offline sessions. Unknown and protected sessions disable pacing.

```cpp
frame_at_time::Pacer pacer;
while (running) {
    render();
    pacer.wait(60, sessionReportedByEngine());
    swapChain->Present(0, flags);
}
```

For adaptive rendering, [AutoPacer.hpp](Native/AutoPacer.hpp) uses work time measured separately from limiter and V-Sync waits. The [integration guide](README.es.md#integración-en-un-motor-propio) includes an example.

## Automated builds and releases

[GitHub Actions](.github/workflows/windows.yml) builds Windows x64, runs the CPU and parser tests and verifies the ZIP on pull requests, pushes to `main` and manual runs. GPU and game benchmarks run separately on physical hardware.

To publish, tag a tested commit on `main` and push that tag. Replace the example version with a new one.

```powershell
git tag v0.6.0
git push origin v0.6.0
```

Tags like `v0.6.0-rc.1` create prereleases. The workflow also accepts `-alpha.1` and `-beta.1`. Only a tag push publishes the installer, portable ZIP, checksums, update manifest and full package. Keep the manifest and package together in the release so installed clients can update.

## Testing and license

Run `.\out\tests\Tests.exe games` to test foreground detection, the tray, overlay and limiter shortcuts with a D3D11 window. Run `.\out\tests\Tests.exe auto` to drive Auto with real intervals reported by the D3D11 test renderer. `auto-capture` exercises the Windows capture path without feeding renderer intervals. `games-sim` simulates controller buttons and window focus over a live D3D11 window. The [test guide](README.es.md#compilación-y-pruebas) covers additional GPU tests and offline analysis. Please include the display refresh rate, pacing mode and steps to reproduce when [reporting a problem](https://github.com/DanielD2G/FrameAtTime/issues).

Frame At Time is distributed under the [MIT License](LICENSE). [Velopack](docs/Velopack-LICENSE.txt), [PresentMon](docs/PresentMon-LICENSE.txt) and the optional NVIDIA Streamline components retain their respective licenses.
