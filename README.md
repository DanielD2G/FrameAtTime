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

## Auto FPS and history

Auto subtracts its own wait and estimates the 95th percentile of work times after filtering isolated spikes. One slow frame alone cannot lower the cap. The graphs and history still include those spikes.

Auto evaluates roughly 500 ms of frames at a time. It lowers the cap after two slow windows, or one under severe load. Recovery takes four windows with sustained headroom. Pauses longer than half a second clear incomplete measurements while preserving the learned cap. Switching to a fixed rate and back preserves the Auto ceiling. Other active limiters can still affect the estimate. See [decision rules, examples and tests (Spanish)](docs/auto.md).

| Auto drops to 80 FPS | Auto recovers to 90 FPS |
| --- | --- |
| ![Heavier scene](docs/auto-low.png) | ![Recovery](docs/auto-high.png) |

History separates manual caps and Auto decisions. Measurements saved by earlier versions remain available. The app keeps up to 64 games, 12 sessions per game and 64 points per curve in `%LOCALAPPDATA%\FrameAtTime\history.json` with a 512 KiB size limit. Live data stays in memory without writing per-session CSV files.

## Build and test

Use Windows x64, .NET 8 SDK, Visual Studio 2022 with x64 C++ tools and the Windows SDK. Graphics tests require a GPU and an interactive desktop.

```powershell
.\build.cmd
.\out\tests\Tests.exe output
.\out\tests\Tests.exe output12
.\out\tests\Tests.exe inject
.\out\tests\Tests.exe inject12
.\out\tests\Tests.exe auto
.\out\tests\Tests.exe auto12
.\out\tests\Tests.exe games-sim
.\out\tests\Tests.exe home
.\out\tests\Tests.exe ui-shared
```

`output` and `output12` measure the test renderer's Present calls independently of the HUD. They verify 60 → 30 → 40 FPS, p99 absolute timing error and duplicate session rejection. The Direct3D 12 test also checks recovery to 120 FPS after disabling the limiter. `auto` and `auto12` check a 90 → 80 → 90 transition and a manual 30 FPS limit on Direct3D 11 and 12. `games-sim` simulates focus and controller input. `ui-shared` allows the HUD shortcut to be owned by another instance.

For a manual test, launch `.\out\FrameAtTime.exe` and then `.\out\FrameAtTime.Probe.exe --source12 120` in a separate terminal. Select the test window in Frame At Time. Enter 0 in the test terminal to exit the scene.

## Engine integration

Include [PacerClient.hpp](Native/PacerClient.hpp) and [FramePacer.hpp](Native/FramePacer.hpp). Place the compiled DLL next to your engine executable. Keep one client per window on its presentation thread. The host must explicitly opt in for an offline session. An unknown or protected session causes `connect` to return false.

```cpp
#include "PacerClient.hpp"

frame_at_time::PacerClient client;
client.connect(hwnd, frame_at_time::Session::OfflineOptIn);
while (running) {
    render();
    client.beforePresent();
    swapChain->Present(0, flags);
}
```

The desktop controller sends the requested rate over a per-window shared memory channel. If the controller stops renewing the command, the DLL releases the limit after two seconds. See [Probe.cpp](Native/Probe.cpp) for a complete example.

## Automated builds and releases

[GitHub Actions](.github/workflows/windows.yml) builds Windows x64, runs deterministic tests and verifies the packages. Pushing a `vX.Y.Z` tag publishes the installer, portable ZIP, checksums, manifest and full update package. Tags ending in `-alpha.1`, `-beta.1` or `-rc.1` create prereleases. Installed builds use [Velopack](docs/Velopack-LICENSE.txt). The portable ZIP requires .NET 8 Desktop Runtime x64 and manual updates.

[Historical measurements](https://github.com/DanielD2G/FrameAtTime/blob/main/docs/mediciones.md) describe earlier releases and do not establish performance of this branch.
