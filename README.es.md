# <img src="docs/FrameAtTime.svg" alt="" width="40" align="absmiddle"> Frame At Time

[English](README.md) · [Guía de la versión publicada 0.7.0](https://github.com/DanielD2G/FrameAtTime/blob/v0.7.0/README.es.md) · [Licencia MIT](LICENSE)

## Límite directo en desarrollo

Esta rama prueba un limitador de FPS para Windows x64. El objetivo es cambiar los FPS de un juego en marcha desde una sola ventana y ver el tiempo real entre cuadros.

**Estado actual**. Si el juego no integra `FrameAtTime.Pacer.dll`, al pulsar **Aplicar** la aplicación carga esa misma DLL, y ninguna otra, en el juego elegido y regula su `Present` de Direct3D 11 o 12. Solo se aplica a juegos de 64 bits abiertos por el mismo usuario, sin anticheat. Los juegos con anticheat, los procesos protegidos o elevados y los programas que no son juegos se rechazan con su motivo. Al detener la sesión o salir de Frame At Time, se desactiva el límite de la app. La [prueba en Dragon Sword](INYECTOR.md) confirmó el límite a 30 FPS en una sesión existente. Falta probar el arranque limpio. No se genera una copia de la ventana del juego.

| Fijo a 60 FPS | Cambio en vivo a 30 FPS |
| --- | --- |
| ![Medidor con límite confirmado](docs/session.png) | ![HUD con el cambio marcado en amarillo](docs/output30.png) |

Los límites guardados en el controlador por versiones anteriores siguen vigentes hasta que los cambies en los ajustes del controlador.

## Uso en una aplicación compatible

1. Abrí Frame At Time y seleccioná la ventana en **Añadir juego**.
2. Elegí **Fijo** para mantener un valor o **Auto** para fijar un máximo. Escribí los FPS y pulsá **Aplicar**. Podés cambiar el valor mientras jugás.
3. El botón cambia a **Detener**. Si el juego todavía está cerrado, muestra **Cancelar** durante la espera. El indicador se pone verde cuando el juego confirma el límite. Si tu equipo no alcanza el objetivo, el medidor muestra los FPS reales. Los picos se conservan en la curva. Los intervalos de presentación pueden diferir del tiempo que cada cuadro permanece en pantalla.
4. Si editás los FPS o cambiás de modo, el mismo botón muestra **Aplicar** para confirmar el cambio. **Esc** lo descarta. Pulsá **Detener** para desactivar el límite. Cerrar la ventana deja la app en la bandeja. Para salir por completo, usá el menú de la bandeja.

| Atajo | Acción en el juego registrado |
| --- | --- |
| **Ctrl + Alt + L** | Activar o desactivar el límite |
| **Ctrl + Alt + F** | Mostrar u ocultar el HUD |
| **L3 + R3 + X** | Abrir o cerrar los ajustes con un mando XInput |
| **Cruceta**, **LB / RB** | Cambiar la opción o ajustar de a 5 FPS |
| **A / B** | Aplicar o cancelar |

La ventana y los menús son opacos. Solo el HUD es translúcido. El juego sigue recibiendo los botones del mando. La pantalla completa exclusiva puede ocultar el HUD.

## Auto e historial

Auto descuenta su propia espera y estima cuánto tiempo necesitan los cuadros más lentos que se repiten. Usa el percentil 95 de los tiempos de trabajo después de filtrar picos aislados. Un cuadro lento por sí solo no baja el límite. El medidor y el historial conservan los picos originales.

Auto evalúa ventanas de unos 500 ms. Una caída moderada necesita dos ventanas seguidas y una sobrecarga fuerte puede activar una bajada en una sola. Para recuperar FPS necesita cuatro ventanas con margen. Una pausa de más de medio segundo descarta la medición incompleta y conserva el límite aprendido. El máximo se conserva al cambiar a Fijo y volver a Auto. Otros límites del juego o del controlador pueden afectar la estimación. Ver [criterios, ejemplos y pruebas de Auto](docs/auto.md).

| Auto baja a 80 FPS | Auto recupera los 90 FPS |
| --- | --- |
| ![Carga alta](docs/auto-low.png) | ![Recuperación](docs/auto-high.png) |

El historial distingue los límites fijos y los cambios de Auto. Podés seguir consultando las mediciones guardadas con versiones anteriores. El archivo `%LOCALAPPDATA%\FrameAtTime\history.json` guarda hasta 64 juegos, 12 sesiones por juego y 64 puntos por curva, con un máximo de 512 KiB. La app procesa los datos en memoria y no crea un CSV por sesión.

## Compilación y pruebas

Se necesitan Windows x64, .NET 8 SDK, Visual Studio 2022 con herramientas C++ x64 y Windows SDK. Las pruebas gráficas requieren una GPU y un escritorio activo.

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

`output` y `output12` miden las llamadas a `Present` en el proceso de prueba, de forma independiente del HUD. Comprueban 60 → 30 → 40 FPS, el error absoluto p99 y el rechazo de sesiones duplicadas. La prueba Direct3D 12 también verifica la vuelta a 120 FPS al detener el límite. `auto` y `auto12` comprueban 90 → 80 → 90 y el paso por Fijo a 30 en Direct3D 11 y 12. `games-sim` simula el foco y los botones del mando. `ui-shared` admite que otra instancia tenga el atajo.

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
    swapChain->Present(0, flags);
}
```

La aplicación de escritorio envía el objetivo por una región de memoria compartida exclusiva de la ventana. La DLL libera el límite si deja de recibir señales durante dos segundos. El ejemplo completo está en [Probe.cpp](Native/Probe.cpp).

## Distribución

[GitHub Actions](.github/workflows/windows.yml) compila, ejecuta las pruebas deterministas y verifica los paquetes. La publicación se activa al subir una etiqueta `vX.Y.Z`. Las etiquetas con sufijo `-alpha.1`, `-beta.1` o `-rc.1` generan versiones preliminares. El instalador usa [Velopack](docs/Velopack-LICENSE.txt). El ZIP portátil requiere .NET 8 Desktop Runtime x64 y se actualiza manualmente.

Las [mediciones anteriores](https://github.com/DanielD2G/FrameAtTime/blob/main/docs/mediciones.md) corresponden a versiones previas. La salida por captura de ventana de la versión 0.7.0 se retiró de esta rama.
