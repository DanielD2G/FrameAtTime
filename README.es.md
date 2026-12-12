# <img src="docs/FrameAtTime.svg" alt="" width="40" align="absmiddle"> Frame At Time

[Descargar instalador para Windows x64](https://github.com/DanielD2G/FrameAtTime/releases/latest/download/FrameAtTime-Setup.exe) · [English](README.md) · [Compilación](#compilación-y-pruebas) · [Auto FPS](#auto-fps) · [Mediciones](docs/mediciones.md) · [Licencia MIT](LICENSE)

Frame At Time mide el tiempo entre cuadros, permite guardar límites por juego en perfiles NVIDIA y ajusta automáticamente la salida de una ventana. También incluye un módulo C++ para motores que controlan el renderizado directamente.

![Inicio con cinco sesiones de Assetto Corsa](docs/home.png)

## Uso

Ejecutá **[FrameAtTime-Setup.exe](https://github.com/DanielD2G/FrameAtTime/releases/latest/download/FrameAtTime-Setup.exe)**. Si usabas el ZIP 0.1.0, cerrá esa copia e instalá la nueva una vez. Se conservan los perfiles y las capturas. El instalador comprueba si tenés [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/es-es/download/dotnet/8.0). Windows puede advertir que el instalador no tiene firma digital. Podés verificar la suma SHA-256 en [Releases](https://github.com/DanielD2G/FrameAtTime/releases).

**Actualizaciones automáticas.** La versión instalada consulta la última publicación estable al abrir y cada cuatro horas en una sesión normal. Descarga el paquete en segundo plano, verifica su integridad y lo instala cuando elegís salir desde la bandeja. También podés usar **Menú → Check for updates**. Las versiones preliminares quedan excluidas. El [ZIP portátil](https://github.com/DanielD2G/FrameAtTime/releases/latest/download/FrameAtTime-win-x64.zip) se actualiza manualmente.

Para que la aplicación elija los FPS por vos, pulsá **Auto FPS** y seleccioná una ventana o el ejecutable antes de abrir el juego. [Cómo funciona el ajuste automático](#auto-fps).

1. Abrí `FrameAtTime.exe`. Aparece tu biblioteca de juegos. El reloj de prueba está en **Menu → Tests and tools → Local timing test**.
2. Usá **+** para elegir el ejecutable que renderiza el juego. Evitá seleccionar el launcher. Elegí el juego y pulsá **Game profile** para abrir su perfil de NVIDIA.
3. Escribí un límite entre 20 y 1000 FPS y pulsá **Apply** o Enter. Reiniciá el juego para que lea la configuración. El perfil persiste al cerrar la utilidad y puede afectar a otros programas con el mismo nombre de archivo. Si el controlador agrupa varios ejecutables se pide confirmación.
4. Para deshacer el cambio, elegí el juego guardado y usá **Restore previous NVIDIA limit** en el menú o aplicá 0. El respaldo se guarda en `%LOCALAPPDATA%\FrameAtTime\Profiles`. Evitá editar el perfil desde otra herramienta al mismo tiempo.

El alfiler mantiene la ventana visible. El menú **Menu → Tests and tools → Direct3D 11 test** abre una prueba con movimiento propia. Permite cambiar FPS mientras corre. **Local timing test** vuelve a medir sólo el reloj. La escala vertical de la curva abarca ±50 % del intervalo objetivo con un mínimo de ±2 ms. Los extremos fuera de rango se recortan. Cada punto representa una muestra, el texto promedia hasta 120 intervalos. En un perfil sin datos se muestra un aviso.

### Biblioteca e historial

Cuando la app está libre, el medidor aparece automáticamente al poner en primer plano la ventana principal de un juego registrado, incluso desde la bandeja. Usa las marcas de tiempo de Windows Graphics Capture. Los FPS de captura pueden diferir de los FPS renderizados o mostrados. La vista previa no guarda imágenes ni historial. Windows puede mostrar un borde de captura. Podés desactivarla en **Menu → Show meter in games** o desde la bandeja. Tu preferencia se conserva.

| Atajo | Con un juego registrado en primer plano |
| --- | --- |
| **Ctrl + Alt + L** | Activa o desactiva Auto. Ajusta la salida de una copia capturada sin cambiar el renderizado del juego ni su perfil. |
| **Ctrl + Alt + F** | Muestra u oculta el medidor. |

Usá una ventana SDR con V-Sync. La captura puede agregar latencia y carga de GPU. Para guardar una sesión, usá **Measure** para medir los cuadros mostrados con PresentMon, o **Use Auto** para ajustar la salida. Windows puede pedir permisos para medir. Sólo la instancia principal activa la detección automática. Si otra aplicación ocupa un atajo, vas a ver un aviso en la biblioteca.

Seleccioná una sesión para consultar la curva de FPS, la media y el p99 del tiempo de cuadro. **Auto applied** muestra el último objetivo real y hasta ocho decisiones recientes. **Auto estimate** usa el mismo algoritmo con hasta 120 segundos de tasas de entrada. Si ya tenías otro límite, si la captura pierde cuadros o si cambiás de pantalla, el resultado puede variar. Desde **•••** podés importar archivos PresentMon v1 que coincidan con el ejecutable. La estimación usa la frecuencia de la pantalla donde está la biblioteca.

Minimizar o pulsar la **X** mantiene la sesión activa en la bandeja del sistema. Hacé clic en el icono para volver. Con clic derecho podés detener la sesión o elegir **Exit Frame At Time** para salir y aplicar una actualización pendiente. Si abrís la app de nuevo, vuelve la biblioteca. Usá `--new-window` para otra sesión independiente.

El historial guarda hasta 64 juegos, 12 sesiones por juego y 64 puntos por curva en `%LOCALAPPDATA%\FrameAtTime\history.json`, con un máximo de **512 KiB**. Se conservan las sesiones más recientes. Los CSV completos son opcionales y quedan fuera del límite. Activá **Menu → Detailed CSV for new sessions** antes de medir si querés guardar el detalle. Al salir se desactiva. Los benchmarks de 30 segundos siempre guardan un CSV.

### Cadencia fija para juegos NVIDIA

En una pantalla de 120 Hz, elegí 120, 60, 40 o 30 FPS para pedir uno, dos, tres o cuatro refrescos por imagen. En modos fraccionarios se usa la frecuencia real dividida por el número de refrescos. La confirmación indica el valor solicitado.

1. Seleccioná el ejecutable del juego y escribí los FPS. Abrí el menú y elegí **Sync to fixed refresh…**. Si hay varias pantallas, elegí la que va a usar el juego. La pantalla determina el cálculo del intervalo. El cambio afecta al perfil completo.
2. Confirmá y reiniciá el juego en pantalla completa con V-Sync activado dentro del juego y su propio limitador apagado. El perfil solicita [V-Sync y frecuencia fija](https://github.com/NVIDIA/nvapi/blob/51e5aae4bc40c3ccd3fb7d4dfd94256e7bfc496e/NvApiDriverSettings.h), dejando inactivo el temporizador de FPS. Puede aumentar bastante la latencia. El juego o el controlador pueden ignorar la solicitud.
3. **Ctrl + Alt + F** abre el seguimiento de pantalla para un perfil fijo. El menú **Track whole display · NVIDIA** también permite iniciarlo con otros perfiles. **Apply** vuelve al límite convencional y restablece las preferencias de V-Sync y VRR anteriores. Aplicar 0 restaura también el límite original.

En Assetto Corsa a 60 FPS, el error p99 de los intervalos mostrados pasó de 3,819 a 0,043 ms. La mediana de espera desde Present hasta la visualización pasó de 0,81 a 64,42 ms. A 30 FPS hubo una pasada con cuatro refrescos por imagen en todo el tramo y otra con 16 intervalos irregulares. Ver [mediciones y método](docs/mediciones.md). No se comprobó variación nula en milisegundos.

| Intervalos irregulares | Intervalos estables |
| --- | --- |
| ![Gris](docs/gray.png) | ![Verde](docs/green.png) |

El gráfico empieza **gris**. Pasa a **verde** con al menos 30 intervalos seguidos dentro de ±1,5 % del período objetivo y ±0,25 ms a la vez. Un intervalo fuera de tolerancia, un descarte o un salto detectado deja el gráfico gris hasta que entren 180 muestras válidas. Sin objetivo conocido permanece gris. Es un criterio visual elegido para la aplicación. Los cálculos y los CSV usan las mediciones originales.

### Auto FPS

1. Pulsá **Auto FPS** en la barra superior. Elegí una ventana abierta o usá **Choose game executable…** y seleccioná el archivo que renderiza el juego. Confirmá la captura en ventana SDR y usá V-Sync dentro del juego.
2. Si elegiste un archivo, podés minimizar Frame At Time y abrir el juego como siempre. La espera busca la ruta exacta hasta que detecta la misma ventana en dos consultas consecutivas. Si hay varias instancias, elegí el PID desde **Auto FPS**. **Cancel** anula la espera.
3. El overlay aparece al empezar. La flecha muestra los FPS de captura y el objetivo de salida. Los números grandes miden la salida con DXGI. **Ctrl + Alt + F** permite ocultarlo. Para fijar un valor, escribilo y pulsá **Apply**. **Auto FPS** retoma el control sobre esa misma salida. **Stop Auto** termina la captura. La selección dura una sesión.

El ajuste controla la copia visible de la ventana. El juego sigue renderizando de forma independiente y conserva su perfil NVIDIA. La captura puede sumar latencia y carga de GPU. Si cambiás el tamaño de la ventana o de monitor, volvé a seleccionarla. Usalo sólo donde esté permitida la captura. Evitá HDR y pantalla completa exclusiva.

El controlador arranca a la frecuencia de la pantalla y elige entre uno y cuatro refrescos por imagen, con un mínimo de 20 FPS nominales. A 120 Hz tiene disponibles 120, 60, 40 y 30 FPS. Cuenta las capturas con marca temporal nueva, incluso las que no se muestran. Baja después de dos períodos de un segundo con menos del 97 % de la tasa pedida o más de un 6 % de salidas repetidas o fuera de cadencia. Para subir exige cinco períodos de recuperación y aumenta la espera si acaba de fallar una subida. Minimizar el juego reinicia el historial de decisión.

**Below … FPS floor** avisa que la fuente quedó por debajo del mínimo disponible. Si llegan 45 FPS y se muestran 40, el tiempo entre presentaciones puede ser regular y el movimiento de la fuente seguir siendo desigual. El gráfico conserva esas irregularidades. El CSV registra `captured` por presentación y `auto_input_fps` por período (0 durante la medición inicial y −1 en manual).

| Fuente limitada a 45 FPS | Recuperación a 120 FPS |
| --- | --- |
| ![Salida automática a 40 FPS](docs/auto-low.png) | ![Salida recuperada](docs/auto-high.png) |

En la prueba `Tests.exe auto` con la escena D3D11 propia y el monitor a 120 Hz, la fuente pasó de 120 a 45 FPS y volvió a 120. Con el overlay visible, Auto cambió de 120 a 40 a los 4,07 s, a 60 a los 13,22 s y a 120 a los 18,26 s. Después se probó **Apply** a 30 y se reactivó Auto. Los siguientes tramos de la misma captura excluyen las transiciones. Durante la caída inicial se repitieron cuadros mientras se confirmaba la menor capacidad. Estos datos corresponden a la copia presentada en este equipo.

| Tramo del CSV (s) | Objetivo | Intervalos DXGI consecutivos | Media (ms) | Mínimo a máximo (ms) |
| --- | ---: | ---: | ---: | ---: |
| 5–8 | 40 FPS | 119 | 25,0006 | 24,9999 a 25,0014 |
| 14–18 | 60 FPS | 239 | 16,6671 | 16,6665 a 16,6677 |
| 19–20,9 | 120 FPS | 227 | 8,3336 | 8,3332 a 8,3340 |

### Salida en ventana con cambio de FPS en vivo

**Pace window live · Experimental** permite cambiar la frecuencia de una copia visible del juego sin reiniciarlo. El juego sigue renderizando a su propio ritmo. Esta modalidad puede sumar latencia y carga gráfica. El perfil de NVIDIA queda intacto.

1. Usá un juego en ventana SDR, con V-Sync activado y capacidad para renderizar al ritmo de la pantalla. Desactivá otros límites. El prototipo se probó a 120 Hz en Windows con la RTX 5080. Evitá HDR, pantallas clonadas, pantalla completa exclusiva y ventanas siempre visibles.
2. Elegí el proceso abierto desde el menú del mando. Escribí el objetivo y abrí **Pace window live · Experimental** desde el menú. Confirmá la ventana que se va a capturar. Windows puede mostrar un borde de captura.
3. Cambiá los FPS con **Apply** mientras se ejecuta. En la pantalla de 120 Hz se puede elegir 120, 60, 40 o 30. **Ctrl + Alt + F** alterna el overlay. Elegí **Stop paced output** para cerrar la copia. Si cambiás el tamaño o la pantalla, volvé a abrir la salida.

![Cambio de 60 a 30 FPS en la prueba local](docs/output30.png)

Una segunda sesión de Frame At Time no puede tomar la misma ventana. Los primeros dos pasos tras un cambio pueden conservar el intervalo anterior. El CSV guarda la solicitud en `refreshes` y el paso esperado en `expected_step`. Ver [pruebas en Assetto Corsa y diferencias entre mediciones](docs/mediciones.md#salida-independiente-en-ventana).

Se usa [Windows Graphics Capture](https://learn.microsoft.com/windows/win32/api/windows.graphics.capture.interop/nf-windows-graphics-capture-interop-igraphicscaptureiteminterop-createforwindow) para la ventana seleccionada y [una cola DXGI de un cuadro](https://learn.microsoft.com/windows/win32/api/dxgi1_3/nf-dxgi1_3-idxgiswapchain2-getframelatencywaitableobject) para la salida. Las imágenes se procesan en memoria. Con el registro detallado activado se guarda telemetría en `Captures\output-*.csv`. El gráfico usa marcas de sincronización consecutivas de [DXGI](https://learn.microsoft.com/windows/win32/api/dxgi/ns-dxgi-dxgi_frame_statistics) cuando coinciden con los refrescos de presentación.

La ventana principal muestra **Δ**, la diferencia entre el mayor y el menor intervalo válido de DXGI desde que empezó la tasa actual. Incluye los saltos medibles del arranque. Excluye pares sin marcas válidas y pasos pendientes de la tasa anterior. Una línea visualmente plana puede tener una Δ positiva.

El overlay cuenta reutilizaciones de la última captura (`reused`), saltos temporales de la fuente superiores a medio refresco respecto del objetivo (`uneven`), intervalos de salida con un número incorrecto de refrescos (`off`) y mediciones incompletas (`gaps`). Los contadores se reinician al cambiar la tasa. Una captura nueva puede contener los mismos píxeles. En modo compuesto Windows puede descartar cuadros o devolver estadísticas incompletas.

### Juegos y anti-cheat

Frame At Time no inyecta DLL, no modifica archivos del juego y no clasifica la protección inspeccionando procesos. Los títulos externos, incluidos los de estado desconocido, sólo reciben el límite por [NVAPI DRS](https://docs.nvidia.com/nvapi/group__drsapi.html). No hay certificación de compatibilidad con anti-cheat. Revisá las reglas del juego. El control externo para Intel y AMD queda pendiente.

### Overlay y seguimiento

![Overlay de Frame At Time](docs/overlay.png)

- Seleccioná la **ventana abierta** del juego desde el menú del mando. Si cambiaste el límite y reiniciaste el juego, elegí el nuevo proceso. Un perfil guardado por sí solo no aporta datos en vivo.
- **Ctrl + Alt + F** muestra u oculta el overlay externo. Al mostrarlo por primera vez con un proceso seleccionado se inicia la captura. También podés elegir **Track live**. Aceptá el aviso de Windows sólo si querés medir ese título. Si otra aplicación usa el atajo, usá el menú.
- **Benchmark 30 seconds** deja cinco segundos para volver al juego y mide treinta. El overlay queda visible con el resultado. Las pruebas gráficas locales también lo muestran. **Stop tracking** cierra la sesión en vivo. Ocultar el overlay mantiene la captura. Los CSV opcionales crecen con la duración de las sesiones. **Open captures folder** abre `%LOCALAPPDATA%\FrameAtTime\Captures`.
- En el seguimiento por proceso, ambos gráficos muestran los intervalos entre cambios de imagen según PresentMon. Los FPS del overlay promedian las últimas 30 muestras y el p99 es el percentil de los últimos 180 tiempos de cuadro. El error p99 final mide la desviación absoluta respecto del límite. Los descartes se cuentan por separado. [Definiciones de PresentMon](https://github.com/GameTechDev/PresentMon/blob/main/README-ConsoleApplication.md).
- El seguimiento de pantalla consulta [NVAPI](https://github.com/NVIDIA/nvapi/blob/51e5aae4bc40c3ccd3fb7d4dfd94256e7bfc496e/nvapi.h) sin UAC. Incluye el escritorio y otras aplicaciones. El HUD indica el peor error desde el inicio o el último cambio de objetivo, los recuentos de refrescos incorrectos (`off`) en modo fijo y las discontinuidades de muestreo (`gaps`). Sin objetivo muestra el máximo reciente. Se conserva el CSV al cambiar el perfil desde la misma pantalla. Se convierten las marcas de tiempo usando la frecuencia de QPC, verificada en este equipo a 10 MHz. El encabezado de NVIDIA no especifica la unidad para todos los controladores.
- Es una ventana externa transparente. El modo de pantalla completa exclusiva puede ocultarla y el compositor puede cambiar el modo de presentación. Las pruebas locales miden llamadas de CPU. El seguimiento externo necesita [permisos ETW](https://learn.microsoft.com/windows/win32/api/evntrace/nf-evntrace-starttracew). El auxiliar de captura solicita UAC cuando el usuario no tiene permisos para controlar sesiones ETW y ejecuta la versión verificada de Intel PresentMon con el PID elegido. Se usa la primera cadena con datos válidos.

**Replay CSV** reproduce el primer flujo del archivo respetando sus tiempos originales. Escribí los FPS en el campo antes de abrir el menú para usarlos como referencia de color. La reproducción no aplica límites. Volvé a una prueba o seleccioná un juego para salir. Una línea amarilla marca el cambio de objetivo mientras quedan datos anteriores a la vista.

![Cambio de 120 a 60 FPS](docs/overlay-change.png)

### G-SYNC y reproyección

![Estado de VRR](docs/sync.png)

**G-SYNC / VRR** consulta cada segundo las pantallas activas y la [información VRR de NVIDIA](https://github.com/NVIDIA/nvapi/blob/51e5aae4bc40c3ccd3fb7d4dfd94256e7bfc496e/nvapi.h). Pulsá el nombre para cambiar de pantalla. Que el panel esté en modo VRR no prueba que el juego lo esté usando. El botón VRR sugiere 3 FPS debajo de la frecuencia redondeada. Es un margen práctico editable. **Half** sugiere la mitad de la frecuencia. Usá **Apply** para guardar el límite. La utilidad no cambia la configuración global de G-SYNC. [Activación desde NVIDIA](https://www.nvidia.com/content/Control-Panel-Help/vLatest/en-us/mergedProjects/Display/To_use_variable_refresh_rates.htm).

### DLSS y generación de cuadros en juegos compatibles

Elegí el ejecutable con el menú del mando. Si el controlador ya tiene un perfil para ese juego, abrí **DLSS driver settings…**. Elegí Quality, DLAA, Balanced o Performance y un multiplicador de 2× a 6× si el título y la GPU lo admiten. Guardá y reiniciá el juego con la función correspondiente habilitada dentro del juego. La lectura posterior verifica los valores del perfil. El juego o el controlador pueden ignorarlos. Consultá la [lista de compatibilidad de NVIDIA](https://www.nvidia.com/en-eu/geforce/news/nvidia-rtx-games-engines-apps/).

![Configuración por juego](docs/dlss-profile.png)

**Original** restaura cada grupo a los valores anteriores al primer cambio. Elegí Original en las dos filas y pulsá **Restore original DLSS settings** para deshacer todo. Los ajustes afectan a todos los ejecutables del perfil. El respaldo se guarda por separado en `%LOCALAPPDATA%\FrameAtTime\DLSS`. Si Frame At Time creó el perfil al aplicar un límite de FPS, restaurá primero DLSS y luego el límite. El programa nunca instala DLL en la carpeta del juego.

### RTX studio y Reflex

Escribí los FPS de **renderizado** y elegí **RTX studio · DLSS + Reflex…**. La escena propia usa D3D12 y Streamline. Ofrece resolución nativa, DLSS Quality, DLAA, Reflex con Boost opcional y generación de cuadros. El número pedido es el objetivo base. En una pantalla de 120 Hz con RTX 5080 podés probar 30 FPS y 4×. Mantené la escena enfocada. **Apply** cambia el límite en vivo. La gráfica mide las llamadas a Present de la escena. El multiplicador del overlay es la media de hasta 60 recuentos informados por Streamline. Una pérdida de foco puede suspender la generación. El CSV `Captures\rtx-*.csv` registra cada intervalo y la resolución interna.

![Panel RTX](docs/rtx.png)

El código de integración para motores propios está en [RtxHost.hpp](Native/RtxHost.hpp). Reflex controla la cola del proceso que crea el dispositivo. El modo externo no controla el bucle de simulación de otro proceso. Consultá [pruebas y límites](docs/rtx.md).

### Reproyección de cámara

**Late warp experiment** compara dos vistas de la misma escena D3D11. La derecha corrige giro horizontal y vertical al final de la espera con una rotación máxima de 0,065 radianes. El retículo se dibuja después.

**Window warp · Mouse look…** está disponible al elegir una ventana abierta. Usa la última captura SDR y presenta por defecto a la frecuencia del monitor. Configurá el campo horizontal de visión, las cuentas del mouse necesarias para girar 360° y una estimación del tiempo entre entrada y captura. Con **Use window cursor** se usan píxeles de desplazamiento del cursor dentro del área cliente. El seguimiento sólo funciona con la ventana seleccionada en primer plano. La pantalla pierde un 4 % por borde para dar margen al giro. El HUD del juego se desplaza con la escena. Si ves oscilaciones, revisá la sensibilidad y el retraso o elegí **Stop paced output**.

![Controles de reproyección externa](docs/window-warp.png)

El contador `warped` indica cuántas salidas recibieron corrección angular. `reused` cuenta cuántas usaron una captura previa. A 30 FPS de origen y 120 Hz de salida se espera reutilización y el gráfico puede permanecer gris. El archivo registra tiempos y un indicador de corrección por cuadro. No guarda coordenadas ni imágenes. Esta reproyección estima la rotación, no conoce la profundidad, traslación, objetos dinámicos ni oclusiones. Es independiente de [NVIDIA Reflex 2 Frame Warp](https://www.nvidia.com/en-us/geforce/news/reflex-2-frame-warp-available-now-in-the-finals/). Usá estas funciones sólo donde el juego permita capturas y superposiciones.

## Integración en un motor propio

Incluí [FramePacer.hpp](Native/FramePacer.hpp) y conservá una instancia por hilo de presentación. El anfitrión declara el estado de la sesión en cada cuadro. Sólo debe elegir `OfflineOptIn` en una integración explícita y autorizada sin protección activa. El valor por defecto `Unknown` y el estado `Protected` cancelan la espera y reinician la cadencia. El módulo no escribe perfiles por su cuenta.

```cpp
frame_at_time::Pacer pacer;
while (running) {
    render();
    pacer.wait(targetFps, sessionReportedByEngine());
    swapChain->Present(0, flags);
}
```

La aplicación de ejemplo [Probe.cpp](Native/Probe.cpp) usa un temporizador de alta resolución y QPC. Acumula fracciones de tick sin redondear el período a milisegundos enteros. Tras un retraso mayor que un cuarto del período, reinicia la referencia para evitar ráfagas. El tramo final de espera activa de hasta 0,8 ms consume CPU. Ningún temporizador puede asegurar que la GPU termine un cuadro a tiempo.

Para ajustar el límite de renderizado en un motor que proporciona tiempos de trabajo, incluí [AutoPacer.hpp](Native/AutoPacer.hpp). Pasá la frecuencia racional de la pantalla y, en cada cuadro, el tiempo transcurrido y el trabajo de renderizado en milisegundos. Excluí del segundo dato las esperas del limitador y V-Sync. Con CPU y GPU solapadas usá el mayor de ambos tiempos de trabajo. El cálculo reserva un 5 % de margen. La política de sesión es la misma de `Pacer`.

```cpp
frame_at_time::AutoPacer limiter({120, 1});
while (running) {
    render();
    const int target = limiter.wait(elapsedMs(), renderWorkMs(), sessionReportedByEngine());
    swapChain->Present(0, flags);
}
```

## Compilación y pruebas

Hace falta Windows x64, .NET 8 SDK y Visual Studio 2022 Build Tools con C++ x64 y Windows SDK 10.0.26100 con C++/WinRT. La salida experimental requiere Windows 10 1903 o posterior con captura de ventana disponible. La distribución requiere .NET Desktop Runtime 8 x64. El ZIP incluye Intel PresentMon 2.3.0 x64 con su [licencia](docs/PresentMon-LICENSE.txt). Al compilar desde el repositorio, el segundo comando descarga y verifica la herramienta opcional.

```powershell
.\build.cmd
.\Tests\Get-PresentMon.ps1
.\out\FrameAtTime.exe
```

Para activar RTX Studio tras instalar la aplicación, ejecutá `& "$env:LOCALAPPDATA\FrameAtTimeDesktop\current\Get-Streamline.ps1"` en PowerShell. El runtime se guarda fuera del directorio que se reemplaza al actualizar. En el ZIP, ejecutá `.\Get-Streamline.ps1 -Destination .` desde la carpeta extraída. Para compilarlo desde el repositorio, ejecutá `.\Tests\Get-Streamline.ps1` antes de `.\build.cmd`. Se verifica el SHA-256 del archivo de [Streamline 2.14.16](https://github.com/NVIDIA-RTX/Streamline/releases/tag/v2.14.16) y las firmas de NVIDIA. Los controles de perfiles y la reproyección externa funcionan sin el paquete RTX.

El build ejecuta pruebas deterministas del reloj, política de sesión y parser CSV. Para consultar la frecuencia de escritorio, la señal nominal del monitor y el reloj de medición sin abrir ventanas ni tocar perfiles, usá `.\out\FrameAtTime.Output.exe --signal`.

Las siguientes pruebas requieren una GPU Direct3D 11. Cerrá la utilidad antes de correrlas. El test de UI también lee el perfil NVIDIA del ejecutable de prueba. La prueba `output` está configurada para una pantalla de 120 Hz y cambia de 60 a 30 y después a 40 FPS con el overlay visible. Ver [control del reloj y de la señal](docs/mediciones.md#control-del-reloj-y-de-la-señal).

```powershell
.\out\tests\Tests.exe ui
.\out\tests\Tests.exe output
.\out\tests\Tests.exe auto
.\Tests\Measure.ps1 -Seconds 15 | Format-Table
```

Con `-Driver` se modifica temporalmente sólo el perfil de `FrameAtTime.Probe.exe`. Si se interrumpe el proceso antes del cierre, `.\out\tests\Tests.exe 0` restaura el perfil respaldado. Las pruebas de Measure guardan sus CSV en una carpeta única bajo `out\sessions` y bloquean otra ejecución simultánea del mismo script. Ver [resultados y limitaciones](docs/mediciones.md).

### Publicación automática

[GitHub Actions](.github/workflows/windows.yml) compila para Windows x64, ejecuta las pruebas deterministas y verifica el ZIP en cada pull request, actualización de `main` o ejecución manual. Las pruebas gráficas se realizan por separado en un equipo con GPU.

Para publicar una versión, elegí un commit probado en `main`, creá una etiqueta nueva con `git tag v0.4.0` y subila con `git push origin v0.4.0`. Reemplazá el ejemplo por la versión que corresponda. Las etiquetas con sufijo `-alpha.1`, `-beta.1` o `-rc.1` generan versiones preliminares. Al subir la etiqueta se publican el instalador, el ZIP, sus sumas SHA-256 y los archivos JSON y NUPKG que usa [Velopack](docs/Velopack-LICENSE.txt) para actualizar.

### Sesiones independientes de análisis

Cada ejecución de `Tests.exe session` lee una captura PresentMon v1, limita el análisis al tramo solicitado y escribe `review.png`, `overlay.png` y `result.json` en su propia carpeta en `out\tests\sessions`. Los argumentos son archivo, FPS, segundo inicial inclusivo y segundo final exclusivo. Se pueden ejecutar varias sesiones en paralelo sin mostrar ventanas, registrar atajos, iniciar el juego ni tocar perfiles. La propiedad `LastWindowGreen` evalúa el final del gráfico y `SpreadMs` mide la diferencia entre el intervalo máximo y el mínimo del tramo completo.

```powershell
.\out\tests\Tests.exe session .\captura.csv 60 15 70
```

Las capturas en vivo usan identificadores únicos de sesión y archivo. El perfil de NVIDIA y los ajustes de un juego siguen siendo compartidos por sus instancias. Un segundo escritorio no aísla la carga de la GPU ni las mediciones físicas de la misma pantalla.
