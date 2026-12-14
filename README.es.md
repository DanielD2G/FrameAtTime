# <img src="docs/FrameAtTime.svg" alt="" width="40" align="absmiddle"> Frame At Time

[English](README.md) · [Guía de la versión publicada 0.7.0](https://github.com/DanielD2G/FrameAtTime/blob/v0.7.0/README.es.md) · [Licencia MIT](LICENSE)

## Límite directo en desarrollo

Esta rama prueba un limitador de FPS para Windows x64. El objetivo es cambiar los FPS de un juego en marcha desde una sola ventana y ver el tiempo real entre cuadros.

**Estado actual**. Si el juego no integra `FrameAtTime.Pacer.dll`, al pulsar **Aplicar** la aplicación carga esa misma DLL, y ninguna otra, en el juego elegido y regula su `Present` de Direct3D 11 o 12. Solo se aplica a juegos de 64 bits abiertos por el mismo usuario, sin anticheat. Los juegos con anticheat, los procesos protegidos o elevados y los programas que no son juegos se rechazan con su motivo. Al detener o cerrar Frame At Time, el juego sigue sin límite. La [prueba en Dragon Sword](INYECTOR.md) confirmó el límite a 30 FPS en una sesión existente. Falta probar el arranque limpio. No se genera una copia de la ventana del juego.

| Fijo a 60 FPS | Cambio en vivo a 30 FPS |
| --- | --- |
| ![Medidor con límite confirmado](docs/session.png) | ![HUD con el cambio marcado en amarillo](docs/output30.png) |

## Uso en una aplicación compatible

1. Abrí Frame At Time y seleccioná la ventana en **Añadir juego**.
2. Elegí **Fijo** para mantener un valor o **Auto** para fijar un máximo. Escribí los FPS y pulsá **Aplicar**. Podés cambiar el valor mientras jugás.
3. **Aplicado** y el indicador verde aparecen cuando llegan intervalos del juego con el límite activo. Si tu equipo no alcanza el objetivo, el medidor muestra los FPS reales. Los picos se conservan en la curva. Los intervalos de presentación pueden diferir del tiempo que cada cuadro permanece en pantalla.
4. **Detener** desactiva el límite. Cerrar la ventana deja la app en la bandeja. Para salir por completo, usá el menú de la bandeja.

| Atajo | Acción en el juego registrado |
| --- | --- |
| **Ctrl + Alt + L** | Activar o desactivar el límite |
| **Ctrl + Alt + F** | Mostrar u ocultar el HUD |
| **L3 + R3 + X** | Abrir o cerrar los ajustes con un mando XInput |
| **Cruceta**, **LB / RB** | Cambiar la opción o ajustar de a 5 FPS |
| **A / B** | Aplicar o cancelar |

El juego sigue recibiendo los botones. La pantalla completa exclusiva puede ocultar el HUD.

## Auto e historial

Auto descuenta su propia espera para estimar el rendimiento disponible. Baja el límite tras dos ventanas de un segundo con rendimiento insuficiente y espera cuatro para recuperarlo. El máximo se conserva al cambiar a Fijo y volver a Auto. Otros límites del juego o del controlador pueden afectar la estimación.

| Auto baja a 80 FPS | Auto recupera los 90 FPS |
| --- | --- |
| ![Carga alta](docs/auto-low.png) | ![Recuperación](docs/auto-high.png) |

El historial distingue los límites fijos, los cambios de Auto y las mediciones. Las sesiones limitadas por la app y los archivos importados quedan fuera de las sugerencias. El archivo `%LOCALAPPDATA%\FrameAtTime\history.json` guarda hasta 64 juegos, 12 sesiones por juego y 64 puntos por curva, con un máximo de 512 KiB. La app procesa los datos en memoria y no crea un CSV por sesión.

## Ritmo de presentación

En **Menú y ajustes → Ritmo de presentación**, las opciones se aplican durante la sesión de la app. **Restablecer valores iniciales** vuelve al temporizador C++ con margen de 0,8 ms y FPS exactos. Los ajustes experimentales empiezan desactivados. Pasá el puntero sobre las estadísticas del juego para ver la duración p99 de las llamadas a Present, el margen de espera activa y los adelantos recientes. Con una DLL anterior solo se aplica el límite básico hasta que se reinicia el juego.

| Opción | Efecto |
| --- | --- |
| Refresco fijo | Ajusta los objetivos próximos a un divisor del refresco real, con tolerancia de 0,2 %. Por ejemplo, 60 pasa a 59,94 FPS en 119,88 Hz. No cambia V-Sync. |
| VRR | Reserva 3 FPS por debajo del máximo redondeado. Requiere que ya tengas activado el refresco variable. No cambia ajustes del controlador. |
| Espera adaptativa | Ajusta el margen entre 0,25 y 1,5 ms según las demoras al despertar el hilo. |
| Compensación experimental | Busca demoras periódicas de Present. Adelanta hasta el menor valor entre 0,2 ms y el 1 % del intervalo. Suspende la predicción durante dos segundos de cuadros si falla. |
| Espera final en ensamblador | Ejecuta solo la espera activa en x64. Conserva el reloj QPC y el resto del algoritmo en C++. |

Con un límite **Fijo** confirmado, elegí **Comparar HUD y latencia**. Mantené una escena comparable durante 30 segundos. La prueba alterna la visibilidad del HUD dos veces y descarta medio segundo a cada lado de cada cambio. Al terminar, abrí **Última comparación del HUD**. Cambiar el límite o cancelar la prueba restaura la visibilidad original. Los datos se procesan en memoria.

El informe separa los intervalos mostrados, el tiempo dentro de Present y la espera desde Present hasta pantalla. Para estimar la latencia de entrada suma `msSinceInput` y `msUntilDisplayed` de [PresentMon](https://github.com/GameTechDev/PresentMon/blob/v2.3.0/PresentMon/OutputThread.cpp) en cuadros mostrados con entrada registrada. No incluye el retardo físico del dispositivo ni del panel. Una sola comparación no aísla el efecto del HUD si cambia la escena.

## Compilación y pruebas

Se necesitan Windows x64, .NET 8 SDK, Visual Studio 2022 con herramientas C++ x64 y Windows SDK. El primer comando descarga y verifica [PresentMon](docs/PresentMon-LICENSE.txt) para mediciones externas. Windows puede pedir permisos para esas mediciones. Las pruebas gráficas requieren una GPU y un escritorio activo.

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

`output` y `output12` miden las llamadas a `Present` en el proceso de prueba, de forma independiente del HUD. Comprueban 60 → 30 → 40 FPS, el error absoluto p99 y el rechazo de sesiones duplicadas. La prueba Direct3D 12 también verifica la vuelta a 120 FPS al detener el límite. `auto` comprueba 90 → 80 → 90 y el paso por Fijo a 30. `games-sim` simula el foco y los botones del mando. `ui-shared` admite que otra instancia tenga el atajo.

`timing` y `timing12` comparan las opciones a 60 FPS con una cola normal y una [cola DXGI con espera](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_3/nf-dxgi1_3-idxgiswapchain2-getframelatencywaitableobject) de un cuadro. Solo la escena propia crea y espera esa cola antes de renderizar. Estas pruebas miden llamadas a Present y tiempo de CPU. `hud-compare` prueba el informe de PresentMon en la escena Direct3D 12.

Para probar a mano, ejecutá `.\out\FrameAtTime.exe` y en otra terminal `.\out\FrameAtTime.Probe.exe --source12 120`. Elegí la ventana de prueba. Escribí 0 en la terminal de la escena para cerrarla.

## Integración en un motor propio

Incluí [PacerClient.hpp](Native/PacerClient.hpp) y [FramePacer.hpp](Native/FramePacer.hpp). Colocá la DLL de la compilación junto al ejecutable de tu motor. Usá una instancia por ventana en el hilo que presenta los cuadros. La sesión tiene que ser offline y autorizar expresamente la integración. Con una sesión desconocida o protegida, `connect` devuelve falso.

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

La aplicación de escritorio envía el objetivo por una región de memoria compartida exclusiva de la ventana. La DLL libera el límite si deja de recibir señales durante dos segundos. El ejemplo completo está en [Probe.cpp](Native/Probe.cpp).

## Distribución

[GitHub Actions](.github/workflows/windows.yml) compila, ejecuta las pruebas deterministas y verifica los paquetes. La publicación se activa al subir una etiqueta `vX.Y.Z`. Las etiquetas con sufijo `-alpha.1`, `-beta.1` o `-rc.1` generan versiones preliminares. El instalador usa [Velopack](docs/Velopack-LICENSE.txt). El ZIP portátil requiere .NET 8 Desktop Runtime x64 y se actualiza manualmente.

Las [mediciones anteriores](docs/mediciones.md) corresponden a versiones previas. La salida por captura de ventana de la versión 0.7.0 se retiró de esta rama.
