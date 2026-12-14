# <img src="docs/FrameAtTime.svg" alt="" width="40" align="absmiddle"> Frame At Time

[Español](README.es.md) · [Released version 0.7.0 guide](https://github.com/DanielD2G/FrameAtTime/blob/v0.7.0/README.md) · [MIT license](LICENSE)

## Direct frame pacing in development

Frame At Time is an open-source frame limiter for Windows x64. The goal is to change the frame rate of a running game from a single window and see the effect on individual frame times.

**Current scope**. When a game lacks the `FrameAtTime.Pacer.dll` integration, **Aplicar** loads that same DLL, and no other, into the chosen game and paces its Direct3D 11 or 12 `Present`. It only applies to 64-bit games run by the same user without anticheat. Games with anticheat, protected or elevated processes and non-game programs are refused with the reason. Stopping a session or exiting Frame At Time releases the app’s limit. A [Dragon Sword test](INYECTOR.md) confirmed the 30 FPS cap in an existing session. A fresh launch still needs testing. This branch removes the captured-window output used by version 0.7.0.

| Fixed at 60 FPS | Live switch to 30 FPS |
| --- | --- |
| ![Confirmed limit](docs/session.png) | ![Yellow line marking the change](docs/output30.png) |

Limits saved to the graphics driver by earlier versions remain active until you change them in the driver settings.

## Using a compatible application

1. Open Frame At Time and choose the running window with **Añadir juego**.
2. Select **Fijo** for a fixed rate or **Auto** for an adaptive ceiling. Enter a target and press **Aplicar**. You can change the target while playing.
3. The button changes to **Detener**. If the game is closed, the button shows **Cancelar** while waiting for it to open. The indicator turns green when the renderer confirms the limit. The graph preserves spikes and shows the measured intervals. Time between calls to Present can differ from time on screen.
4. Editing the rate or switching modes brings back **Aplicar** on the same button. Press it to confirm the change or press **Esc** to discard it. Press **Detener** to stop limiting. Closing the window keeps Frame At Time in the tray. Use the tray menu to exit.

| Shortcut | Action for the active registered game |
| --- | --- |
| **Ctrl + Alt + L** | Toggle the limiter |
| **Ctrl + Alt + F** | Toggle the HUD |
| **L3 + R3 + X** | Open or close controls with an Xbox-compatible controller |
| **D-pad**, **LB / RB** | Navigate or adjust by 5 FPS |
| **A / B** | Apply or cancel |

The window and menus are opaque. Only the HUD is translucent. The game also receives controller input. Exclusive fullscreen can hide the HUD.

## Global Auto

Turn on **Auto global** in the bottom right of the window or in the tray menu, then open an offline game without anticheat. Frame At Time waits for the game to stay in the foreground and applies **Auto** even with the HUD off. The switch is off by default and persists across restarts. The ceiling defaults to the game display's refresh rate unless you chose an Auto ceiling for that game during this app session.

This works with x64 Direct3D 11 and 12 games. It recognizes the Frame At Time integration, games identified by Windows, some Unity and Unreal windows and executables in your library. Use **Añadir juego** if a game goes unrecognized. Like **Aplicar**, it can load `FrameAtTime.Pacer.dll` into games without integration. It skips games with known signs of anticheat and games it cannot verify. **Detection is incomplete. Turn off Auto global before opening protected or online games.**

Only one game is paced at a time. Switching to another compatible game releases the previous limit. Manual sessions take priority. **Detener** or **Ctrl + Alt + L** pauses automatic activation for that launch. Closing the game leaves Frame At Time ready for the next one. Turning the switch off releases a limit started by Global Auto.

## Auto FPS and history

Auto subtracts its own wait and estimates the 95th percentile of work times after filtering isolated spikes. One slow frame alone cannot lower the cap. The graphs and history still include those spikes.

Auto evaluates roughly 500 ms of frames at a time. It lowers the cap after two slow windows, or one under severe load. Recovery takes four windows with sustained headroom. Pauses longer than half a second clear incomplete measurements while preserving the learned cap. Switching to a fixed rate and back preserves the Auto ceiling. Other active limiters can still affect the estimate. See [decision rules, examples and tests (Spanish)](docs/auto.md).

| Auto drops to 80 FPS | Auto recovers to 90 FPS |
| --- | --- |
| ![Heavier scene](docs/auto-low.png) | ![Recovery](docs/auto-high.png) |

History separates manual caps and Auto decisions. Measurements saved by earlier versions remain available. The app keeps up to 64 games, 12 sessions per game and 64 points per curve in `%LOCALAPPDATA%\FrameAtTime\history.json` with a 512 KiB size limit. Live data stays in memory without writing per-session CSV files.

## Low latency

In **Menú y ajustes**, turn on **Baja latencia** for fixed or automatic limits. This single switch enables all four options by default. **Avanzado…** then lets you customize the wait before the next frame, adaptive waiting, experimental compensation and the final assembly spin. Turning the switch off disables all four and keeps your selection for the rest of the app session.

The benefit depends on when the game reads input. The DLL leaves the game's simulation rate unchanged and sends no input events. See the [test notes in Spanish](docs/latencia.md).

## Display refresh and HUD comparison

In **Menú y ajustes → Ritmo de presentación**, **FPS exactos** is the default. Changing the profile affects the active limit immediately and keeps pending FPS edits separate. Hover over the statistics to see p99 Present duration and the current wait margin.

- **Refresco fijo** matches divisors of the current refresh rate within 0.2%, such as 59.94 FPS for a 60 FPS target at 119.88 Hz. It leaves V-Sync unchanged.
- **VRR** reserves 3 FPS below the rounded display maximum. Enable variable refresh separately.

With **Fijo** active, choose **Comparar HUD y latencia** and keep the same scene for 30 seconds. The HUD changes visibility twice and returns to its original state. Half a second on each side of the transitions is excluded. Open **Última comparación del HUD** for the results. Display intervals, Present call duration and time from Present to display are reported separately. The input estimate sums [PresentMon](https://github.com/GameTechDev/PresentMon/blob/v2.3.0/PresentMon/OutputThread.cpp) v1 `msSinceInput` and `msUntilDisplayed` for displayed frames with input. Physical input device and display delays are outside this estimate.

## Build and test

Use Windows x64, .NET 8 SDK, Visual Studio 2022 with x64 C++ tools and the Windows SDK. The first command downloads and verifies [PresentMon](docs/PresentMon-LICENSE.txt) for optional external measurements. Windows may request permission to collect these. Graphics tests require a GPU and an interactive desktop.

```powershell
.\Tests\Get-PresentMon.ps1
.\build.cmd
.\out\tests\Tests.exe timing
.\out\tests\Tests.exe timing12
.\out\tests\Tests.exe hud-compare
.\out\tests\Tests.exe input
.\out\tests\Tests.exe input12
.\out\tests\Tests.exe output
.\out\tests\Tests.exe output12
.\out\tests\Tests.exe inject
.\out\tests\Tests.exe inject12
.\out\tests\Tests.exe auto
.\out\tests\Tests.exe auto12
.\out\tests\Tests.exe auto-global
.\out\tests\Tests.exe games-sim
.\out\tests\Tests.exe home
.\out\tests\Tests.exe ui-shared
```

`output` and `output12` measure the test renderer's Present calls independently of the HUD. They verify 60 → 30 → 40 FPS, p99 absolute timing error and duplicate session rejection. The Direct3D 12 test also checks recovery to 120 FPS after disabling the limiter. `auto` and `auto12` check a 90 → 80 → 90 transition and a manual 30 FPS limit on Direct3D 11 and 12. `games-sim` simulates focus and controller input. `ui-shared` allows the HUD shortcut to be owned by another instance.

`timing` and `timing12` compare timing modes and process CPU time at 60 FPS using both regular and [waitable DXGI swap chains](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_3/nf-dxgi1_3-idxgiswapchain2-getframelatencywaitableobject). Only the probe creates and waits on the one-frame queue before rendering. `hud-compare` checks the PresentMon report using the D3D12 probe.

`auto-global` uses simulated focus, a temporary library and real Direct3D scenes to check game switching, operation in the tray with the HUD off, manual stops and rejection of a simulated anticheat marker.

For a manual test, launch `.\out\FrameAtTime.exe`, turn on **Auto global** and launch `.\out\FrameAtTime.Probe.exe --source12 120` in a separate terminal. Keep the test scene in the foreground until the indicator turns green. Enter 0 in the test terminal to exit the scene.

For an interactive test use `.\out\FrameAtTime.Probe.exe --mouse12 240` and apply **Fijo → 30 FPS**. Focus the test window and compare **Baja latencia** on and off. The bar tracks the mouse and changes color on each detected left click. Only this probe polls the mouse at 240 Hz inside its focused window. Use `--mouse` for Direct3D 11. Automated `input` and `input12` tests use synthetic short presses and measure time from press detection to Present.

## Engine integration

Include [PacerClient.hpp](Native/PacerClient.hpp) and [FramePacer.hpp](Native/FramePacer.hpp). Place the compiled DLL next to your engine executable. Keep one client per window on its presentation thread. The host must explicitly opt in for an offline session. An unknown or protected session causes `connect` to return false.

```cpp
#include "PacerClient.hpp"

frame_at_time::PacerClient client;
client.connect(hwnd, frame_at_time::Session::OfflineOptIn);
while (running) {
    render();
    client.beforePresent();
    const HRESULT result = swapChain->Present(0, flags);
    client.afterPresent(result);
}
```

The desktop controller sends the requested rate over a per-window shared memory channel. If the controller stops renewing the command, the DLL releases the limit after two seconds. See [Probe.cpp](Native/Probe.cpp) for a complete example.

For independent input processing, [InputSampler.hpp](Native/InputSampler.hpp) provides `sampleInput240(Session::OfflineOptIn, poll)` for C++20. Keep the returned `std::jthread` alive while playing. The host supplies a short, thread-safe callback, handles focus and synchronizes state. The demo retains button presses between frames and uses the latest position at each update. Device report rates and simulation ticks remain independent.

## Automated builds and releases

[GitHub Actions](.github/workflows/windows.yml) builds Windows x64, runs deterministic tests and verifies the packages. Pushing a `vX.Y.Z` tag publishes the installer, portable ZIP, checksums, manifest and full update package. Tags ending in `-alpha.1`, `-beta.1` or `-rc.1` create prereleases. Installed builds use [Velopack](docs/Velopack-LICENSE.txt). The portable ZIP requires .NET 8 Desktop Runtime x64 and manual updates.

[Historical measurements](https://github.com/DanielD2G/FrameAtTime/blob/main/docs/mediciones.md) describe earlier releases and do not establish performance of this branch.
