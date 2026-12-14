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

## Auto global

Activá **Auto global** abajo a la derecha o desde la bandeja y abrí un juego offline sin anticheat. Frame At Time espera a que su ventana quede en primer plano y aplica **Auto** aunque el HUD esté apagado. El interruptor empieza desactivado y se guarda entre reinicios. El máximo inicial es el refresco de la pantalla del juego, salvo que hayas elegido un máximo de Auto para ese juego durante la sesión.

Funciona con juegos x64 de Direct3D 11 y 12. Reconoce la integración de Frame At Time, juegos identificados por Windows, algunas ventanas de Unity y Unreal y los ejecutables de tu biblioteca. Si no reconoce uno, usá **Añadir juego**. En juegos sin integración puede cargar `FrameAtTime.Pacer.dll`, igual que **Aplicar**. Se omiten los juegos con señales conocidas de anticheat y los que no se pueden verificar. **La detección es parcial. Desactivá Auto global antes de abrir un juego protegido o en línea.**

Solo se limita un juego a la vez. Al pasar a otro juego compatible, el anterior queda libre. Una sesión manual tiene prioridad. **Detener** o **Ctrl + Alt + L** pausa la activación automática para esa ejecución. Al cerrar el juego, Frame At Time queda atento al siguiente. Apagar el interruptor libera el límite que inició Auto global.

## Auto e historial

Auto descuenta su propia espera y estima cuánto tiempo necesitan los cuadros más lentos que se repiten. Usa el percentil 95 de los tiempos de trabajo después de filtrar picos aislados. Un cuadro lento por sí solo no baja el límite. El medidor y el historial conservan los picos originales.

Auto evalúa ventanas de unos 500 ms. Una caída moderada necesita dos ventanas seguidas y una sobrecarga fuerte puede activar una bajada en una sola. Para recuperar FPS necesita cuatro ventanas con margen. Una pausa de más de medio segundo descarta la medición incompleta y conserva el límite aprendido. El máximo se conserva al cambiar a Fijo y volver a Auto. Otros límites del juego o del controlador pueden afectar la estimación. Ver [criterios, ejemplos y pruebas de Auto](docs/auto.md).

| Auto baja a 80 FPS | Auto recupera los 90 FPS |
| --- | --- |
| ![Carga alta](docs/auto-low.png) | ![Recuperación](docs/auto-high.png) |

El historial distingue los límites fijos y los cambios de Auto. Podés seguir consultando las mediciones guardadas con versiones anteriores. El archivo `%LOCALAPPDATA%\FrameAtTime\history.json` guarda hasta 64 juegos, 12 sesiones por juego y 64 puntos por curva, con un máximo de 512 KiB. La app procesa los datos en memoria y no crea un CSV por sesión.

## Baja latencia

En **Menú y ajustes**, activá **Baja latencia** con un solo interruptor. Funciona con Fijo y Auto. Al activarlo aparece **Avanzado…** para personalizar la espera antes del próximo cuadro, la espera adaptativa, la compensación experimental y la espera final en ensamblador. La primera vez se activan las cuatro. Al apagar el interruptor se desactivan todas y la app recuerda tu selección durante la sesión.

El efecto depende de cuándo lea los controles el juego. La DLL no genera pulsaciones ni cambia la frecuencia de simulación de juegos externos. Ver [pruebas y límites del método](docs/latencia.md).

## Ritmo de presentación y comparación del HUD

En **Menú y ajustes → Ritmo de presentación**, la opción inicial es **FPS exactos**. Al cambiar el perfil se ajusta el límite activo y se conservan los FPS pendientes de aplicar. Pasá el puntero sobre las estadísticas para ver la duración p99 de las llamadas a Present y el margen de espera.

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

`output` y `output12` miden las llamadas a `Present` en el proceso de prueba, de forma independiente del HUD. Comprueban 60 → 30 → 40 FPS, el error absoluto p99 y el rechazo de sesiones duplicadas. La prueba Direct3D 12 también verifica la vuelta a 120 FPS al detener el límite. `auto` y `auto12` comprueban 90 → 80 → 90 y el paso por Fijo a 30 en Direct3D 11 y 12. `games-sim` simula el foco y los botones del mando. `ui-shared` admite que otra instancia tenga el atajo.

`timing` y `timing12` comparan las opciones a 60 FPS con una cola normal y una [cola DXGI con espera](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_3/nf-dxgi1_3-idxgiswapchain2-getframelatencywaitableobject) de un cuadro. Solo la escena propia crea y espera esa cola antes de renderizar. Estas pruebas miden llamadas a Present y tiempo de CPU. `hud-compare` prueba el informe de PresentMon en la escena Direct3D 12.

`auto-global` usa foco simulado, una biblioteca temporal y escenas Direct3D reales para comprobar el cambio de juego, la bandeja, el HUD apagado, la pausa manual y el rechazo ante una señal de anticheat simulada.

Para probar a mano, ejecutá `.\out\FrameAtTime.exe`, activá **Auto global** y en otra terminal ejecutá `.\out\FrameAtTime.Probe.exe --source12 120`. Dejá la ventana de prueba en primer plano hasta que el indicador se ponga verde. Escribí 0 en la terminal de la escena para cerrarla.

Para comparar los controles, usá `.\out\FrameAtTime.Probe.exe --mouse12 240` y aplicá **Fijo → 30 FPS**. Volvé a la ventana de la escena. La barra sigue al mouse y cambia de color con cada clic izquierdo detectado. Probá activar y desactivar **Baja latencia**. Solo la escena de prueba lee el mouse a 240 Hz y solo dentro de su ventana activa. Usá `--mouse` para Direct3D 11.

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

Para procesar controles independientemente del renderizado, [InputSampler.hpp](Native/InputSampler.hpp) ofrece `sampleInput240(Session::OfflineOptIn, poll)` en C++20. Conservá el `std::jthread` devuelto mientras el juego esté activo. El motor provee una función breve y segura para otro hilo, controla el foco y sincroniza los datos. La escena conserva las pulsaciones entre cuadros y usa la última posición disponible al actualizar. La frecuencia física del dispositivo y los pasos de simulación siguen siendo independientes.

## Distribución

[GitHub Actions](.github/workflows/windows.yml) compila, ejecuta las pruebas deterministas y verifica los paquetes. La publicación se activa al subir una etiqueta `vX.Y.Z`. Las etiquetas con sufijo `-alpha.1`, `-beta.1` o `-rc.1` generan versiones preliminares. El instalador usa [Velopack](docs/Velopack-LICENSE.txt). El ZIP portátil requiere .NET 8 Desktop Runtime x64 y se actualiza manualmente.

Las [mediciones anteriores](https://github.com/DanielD2G/FrameAtTime/blob/main/docs/mediciones.md) corresponden a versiones previas. La salida por captura de ventana de la versión 0.7.0 se retiró de esta rama.
