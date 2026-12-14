# <img src="docs/FrameAtTime.svg" alt="" width="40" align="absmiddle"> Frame At Time

[Español](README.es.md) · [Released version 0.7.0 guide](https://github.com/DanielD2G/FrameAtTime/blob/v0.7.0/README.md) · [MIT license](LICENSE)

## Direct frame pacing in development

Frame At Time is an open-source frame limiter for Windows x64. The goal is to change the frame rate of a running game from a single window and see the effect on individual frame times.

**Current scope**. When a game lacks the `FrameAtTime.Pacer.dll` integration, **Aplicar** loads that same DLL, and no other, into the chosen game and paces its Direct3D 11 or 12 `Present`. It only applies to 64-bit games run by the same user without anticheat. Games with anticheat, protected or elevated processes and non-game programs are refused with the reason. Stopping or closing Frame At Time leaves the game running unlimited. A [Dragon Sword test](INYECTOR.md) confirmed the 30 FPS cap in an existing session. A fresh launch still needs testing. This branch removes the captured-window output used by version 0.7.0.

| Fixed at 60 FPS | Live switch to 30 FPS |
| --- | --- |
| ![Confirmed limit](docs/session.png) | ![Yellow line marking the change](docs/output30.png) |

## Using a compatible application

1. Open Frame At Time and choose the running window with **Añadir juego**.
2. Select **Fijo** for a fixed rate or **Auto** for an adaptive ceiling. Enter a target and press **Aplicar**. You can change the target while playing.
3. The green indicator and **Aplicado** appear when the renderer reports frames with the limit active. The graph preserves spikes and shows the measured intervals. Time between calls to Present can differ from time on screen.
4. **Detener** removes the limit. Closing the window keeps Frame At Time in the tray. Use the tray menu to exit.

| Shortcut | Action for the active registered game |
| --- | --- |
| **Ctrl + Alt + L** | Toggle the limiter |
| **Ctrl + Alt + F** | Toggle the HUD |
| **L3 + R3 + X** | Open or close controls with an Xbox-compatible controller |
| **D-pad**, **LB / RB** | Navigate or adjust by 5 FPS |
| **A / B** | Apply or cancel |

The game also receives controller input. Exclusive fullscreen can hide the HUD.

## Auto FPS and history

Auto estimates capacity by excluding the time spent in its own wait. It lowers the target after two slow one-second windows and waits for four recovery windows before increasing it. Switching to a fixed rate and back preserves the Auto ceiling. Other active limiters can still affect this estimate.

| Auto drops to 80 FPS | Auto recovers to 90 FPS |
| --- | --- |
| ![Heavier scene](docs/auto-low.png) | ![Recovery](docs/auto-high.png) |

History separates manual caps, Auto decisions and measurements. App-limited sessions and imports are excluded from recommendations. The app keeps up to 64 games, 12 sessions per game and 64 points per curve in `%LOCALAPPDATA%\FrameAtTime\history.json` with a 512 KiB size limit. Live data stays in memory without writing per-session CSV files.

## Presentation timing

Open **Menú y ajustes → Ritmo de presentación**. Settings last until app exit. The defaults are exact FPS, C++ and a 0.8 ms spin margin. Hover over the game statistics to inspect the p99 duration of Present calls, spin margin and number of recent advances. Games still running an older Pacer DLL retain basic limiting until restarted.

- **Refresco fijo** matches divisors of the current refresh rate within 0.2%, such as 59.94 FPS for a 60 FPS target at 119.88 Hz. It leaves V-Sync unchanged.
- **VRR** reserves 3 FPS below the rounded display maximum. Enable variable refresh separately.
- **Espera adaptativa** varies the spin margin from 0.25 to 1.5 ms based on wake-up delays.
- **Compensación experimental** advances recurring slow Present calls by at most 0.2 ms or 1% of a frame, whichever is smaller. A failed prediction suspends it for two seconds' worth of frames.
- **Espera final en ensamblador** uses x64 assembly only for the final spin. All timing still uses QPC.

With **Fijo** active, choose **Comparar HUD y latencia** and keep the same scene for 30 seconds. The HUD changes visibility twice and returns to its original state. Half a second on each side of the transitions is excluded. Open **Última comparación del HUD** for the results. Display intervals, Present call duration and time from Present to display are reported separately. The input estimate sums [PresentMon](https://github.com/GameTechDev/PresentMon/blob/v2.3.0/PresentMon/OutputThread.cpp) v1 `msSinceInput` and `msUntilDisplayed` for displayed frames with input. Physical input device and display delays are outside this estimate.

## Build and test

Use Windows x64, .NET 8 SDK, Visual Studio 2022 with x64 C++ tools and the Windows SDK. The first command downloads and verifies [PresentMon](docs/PresentMon-LICENSE.txt) for optional external measurements. Windows may request permission to collect these. Graphics tests require a GPU and an interactive desktop.

```powershell
.\Tests\Get-PresentMon.ps1
.\build.cmd
.\out\tests\Tests.exe timing
.\out\tests\Tests.exe timing12
.\out\tests\Tests.exe hud-compare
.\out\tests\Tests.exe output
.\out\tests\Tests.exe output12
.\out\tests\Tests.exe inject
.\out\tests\Tests.exe inject12
.\out\tests\Tests.exe auto
.\out\tests\Tests.exe games-sim
.\out\tests\Tests.exe home
.\out\tests\Tests.exe ui-shared
```

`output` and `output12` measure the test renderer's Present calls independently of the HUD. They verify 60 → 30 → 40 FPS, p99 absolute timing error and duplicate session rejection. The Direct3D 12 test also checks recovery to 120 FPS after disabling the limiter. `auto` checks a 90 → 80 → 90 transition and a manual 30 FPS limit. `games-sim` simulates focus and controller input. `ui-shared` allows the HUD shortcut to be owned by another instance.

For a manual test, launch `.\out\FrameAtTime.exe` and then `.\out\FrameAtTime.Probe.exe --source12 120` in a separate terminal. Select the test window in Frame At Time. Enter 0 in the test terminal to exit the scene.

`timing` and `timing12` compare timing modes and process CPU time at 60 FPS using both regular and [waitable DXGI swap chains](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_3/nf-dxgi1_3-idxgiswapchain2-getframelatencywaitableobject). Only the probe creates and waits on the one-frame queue before rendering. `hud-compare` checks the PresentMon report using the D3D12 probe.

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

## Automated builds and releases

[GitHub Actions](.github/workflows/windows.yml) builds Windows x64, runs deterministic tests and verifies the packages. Pushing a `vX.Y.Z` tag publishes the installer, portable ZIP, checksums, manifest and full update package. Tags ending in `-alpha.1`, `-beta.1` or `-rc.1` create prereleases. Installed builds use [Velopack](docs/Velopack-LICENSE.txt). The portable ZIP requires .NET 8 Desktop Runtime x64 and manual updates.

[Historical measurements](docs/mediciones.md) describe earlier releases and do not establish performance of this branch.
