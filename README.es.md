# <img src="docs/FrameAtTime.svg" alt="" width="40" align="absmiddle"> Frame At Time

[Descargar instalador para Windows x64](https://github.com/DanielD2G/FrameAtTime/releases/latest/download/FrameAtTime-Setup.exe) · [English](README.md) · [Compilación](#compilación-y-pruebas) · [Auto FPS](#auto-fps) · [Mediciones](docs/mediciones.md) · [Licencia MIT](LICENSE)

Frame At Time mide el tiempo entre cuadros, permite guardar límites por juego en perfiles NVIDIA y ajusta automáticamente la salida de una ventana. También incluye un módulo C++ para motores que controlan el renderizado directamente.

| Historial de Assetto Corsa | Límite en vivo en la prueba Direct3D 11 |
| :---: | :---: |
| ![Última sesión de Assetto Corsa](docs/home.png) | ![Medidor con el límite aplicado](docs/session.png) |

## Uso

Ejecutá **[FrameAtTime-Setup.exe](https://github.com/DanielD2G/FrameAtTime/releases/latest/download/FrameAtTime-Setup.exe)**. Si usabas el ZIP 0.1.0, cerrá esa copia e instalá la nueva una vez. Se conservan los perfiles y las capturas. El instalador comprueba si tenés [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/es-es/download/dotnet/8.0). Windows puede advertir que el instalador no tiene firma digital. Podés verificar la suma SHA-256 en [Releases](https://github.com/DanielD2G/FrameAtTime/releases).

**Actualizaciones automáticas.** La versión instalada consulta la última publicación estable al abrir y cada cuatro horas en una sesión normal. Descarga el paquete en segundo plano, verifica su integridad y lo instala cuando elegís salir desde la bandeja. También podés usar **☰ → Buscar actualizaciones**. Las versiones preliminares quedan excluidas. El [ZIP portátil](https://github.com/DanielD2G/FrameAtTime/releases/latest/download/FrameAtTime-win-x64.zip) se actualiza manualmente.

1. Pulsá **Añadir juego** y elegí una ventana abierta o el archivo .exe del juego. Después podés cambiar de juego o añadir otro desde el nombre que aparece debajo de la barra.
2. Elegí **Auto** para indicar un máximo o **Fijo** para elegir un límite constante. Escribí los FPS y pulsá **Aplicar** o **Enter**. Si el juego está cerrado, la app espera a que lo abras.
3. **Aplicado** confirma el cambio. Al editar los FPS, el límite anterior sigue activo hasta que vuelvas a pulsar **Aplicar**. Usá **Detener** para desactivarlo.
4. La chincheta mantiene la ventana encima. **HUD** muestra u oculta el medidor dentro del juego. Los dos botones se ven verdes cuando están activos. Con **Historial** y **Ver en vivo** podés consultar sesiones anteriores mientras la partida sigue en marcha.

Para guardar un límite en el controlador, elegí **☰ → Perfil NVIDIA → Guardar** y reiniciá el juego. Ese ajuste persiste aunque cierres la aplicación. Para deshacerlo, elegí **Restaurar límite NVIDIA anterior** o guardá 0. El respaldo queda en `%LOCALAPPDATA%\FrameAtTime\Profiles`.

La app inicia con **DLSS, Frame Generation, Reflex y Warp apagados**. La biblioteca y el HUD indican el estado de la app. Se respetan las opciones propias del juego y los cambios guardados previamente en NVIDIA. El estudio RTX se abre en modo nativo con generación y Reflex apagados. Pedir generación en la prueba requiere Reflex.

### Biblioteca e historial

El medidor aparece al poner en primer plano un juego registrado, también desde la bandeja o con el perfil NVIDIA abierto. Usa las marcas de tiempo de Windows Graphics Capture. Los FPS de captura pueden diferir de los FPS renderizados o mostrados. La vista previa no guarda imágenes ni historial. Windows puede mostrar un borde de captura. Podés desactivarla en **HUD** antes de aplicar un límite o desde la bandeja. Tu preferencia se conserva.

| Atajo | Con un juego registrado en primer plano |
| --- | --- |
| **Ctrl + Alt + L** | Alterna el límite elegido. El modo inicial es Automático. Ajusta la salida de una copia capturada sin cambiar el renderizado del juego ni su perfil. |
| **Ctrl + Alt + F** | Muestra u oculta el medidor. |
| **L3 + R3 + X** | Abre o cierra los ajustes del HUD con un mando XInput. Presioná ambos sticks y la X de Xbox a la vez. |
| **Cruceta** | Arriba y abajo eligen una fila. Izquierda y derecha cambian modo, FPS o visibilidad. |
| **LB / RB** | Restan o suman 5 FPS. |
| **A / B** | Aplican o cancelan. Cambiar de ventana también descarta los ajustes pendientes. |

![Controles del HUD](docs/controller.png)

El juego sigue recibiendo los botones. Solo la instancia principal detecta juegos y mandos. **☰ → Cómo funciona** indica si un atajo de teclado está ocupado.

En **Historial**, elegí una sesión para ver los FPS medios y el p99 del tiempo de cuadro. **Auto** muestra el último objetivo. Pasá el cursor por encima para ver hasta ocho cambios. **Auto sugiere** estima un límite con hasta 120 segundos de entrada. Otros límites o una captura incompleta pueden afectar la estimación. **☰ → Importar historial CSV** acepta registros v1 del mismo ejecutable y usa el monitor actual.

Minimizar o pulsar la **X** mantiene la sesión activa en la bandeja del sistema. Hacé clic en el icono para volver. Con clic derecho podés detener la sesión o elegir **Salir de Frame At Time** para salir y aplicar una actualización pendiente. Si volvés a abrir la app, reaparece la ventana existente. Usá `--new-window` para otra sesión independiente.

El historial guarda hasta 64 juegos, 12 sesiones por juego y 64 puntos por curva en `%LOCALAPPDATA%\FrameAtTime\history.json`, con un máximo de **512 KiB**. Se conservan las sesiones más recientes. Los CSV completos son opcionales y quedan fuera del límite. Activá **☰ → Guardar CSV en sesiones nuevas** antes de medir si querés guardar el detalle. Al salir se desactiva. Los benchmarks de 30 segundos siempre guardan un CSV.

### Cadencia fija para juegos NVIDIA

En una pantalla de 120 Hz, elegí 120, 60, 40 o 30 FPS para pedir uno, dos, tres o cuatro refrescos por imagen. En modos fraccionarios se usa la frecuencia real dividida por el número de refrescos. La confirmación indica el valor solicitado.

1. Seleccioná el juego, abrí **☰ → Perfil NVIDIA** y escribí los FPS. Volvé al menú y elegí **Sincronizar con frecuencia fija…**. Si hay varias pantallas, elegí la que va a usar el juego. La pantalla determina el cálculo del intervalo. El cambio afecta al perfil completo.
2. Confirmá y reiniciá el juego en pantalla completa con V-Sync activado dentro del juego y su propio limitador apagado. El perfil solicita [V-Sync y frecuencia fija](https://github.com/NVIDIA/nvapi/blob/51e5aae4bc40c3ccd3fb7d4dfd94256e7bfc496e/NvApiDriverSettings.h), dejando inactivo el temporizador de FPS. Puede aumentar bastante la latencia. El juego o el controlador pueden ignorar la solicitud.
3. **Ctrl + Alt + F** abre el seguimiento de pantalla para un perfil fijo. El menú **Medir toda la pantalla · NVIDIA** también permite iniciarlo con otros perfiles. **Guardar** vuelve al límite convencional y restablece las preferencias de V-Sync y VRR anteriores. Aplicar 0 restaura también el límite original.

En Assetto Corsa a 60 FPS, el error p99 de los intervalos mostrados pasó de 3,819 a 0,043 ms. La mediana de espera desde Present hasta la visualización pasó de 0,81 a 64,42 ms. A 30 FPS hubo una pasada con cuatro refrescos por imagen en todo el tramo y otra con 16 intervalos irregulares. Ver [mediciones y método](docs/mediciones.md). No se comprobó variación nula en milisegundos.

| Intervalos irregulares | Intervalos estables |
| --- | --- |
| ![Gris](docs/gray.png) | ![Verde](docs/green.png) |

El gráfico empieza **gris**. Pasa a **verde** con al menos 30 intervalos seguidos dentro de ±1,5 % del período objetivo y ±0,25 ms a la vez. Un intervalo fuera de tolerancia, un descarte o un salto detectado deja el gráfico gris hasta que entren 180 muestras válidas. Sin objetivo conocido permanece gris. Es un criterio visual elegido para la aplicación. Los cálculos y los CSV usan las mediciones originales.

### Auto FPS

Con **Auto** elegís el máximo. Si fijás 90 FPS y una escena sostiene 80, el objetivo puede bajar a 80 y recuperar 90 al volver a tener margen. El campo editable conserva el máximo. Para pasar a **Fijo** durante la partida, usá el menú del HUD o **Fijo → Aplicar** en la ventana principal. **Detener** cierra la salida.

El controlador evalúa ventanas de un segundo. Espera dos ventanas de caída y cuatro de recuperación. Toma los dos valores centrales para subir y espera más si una subida falla. El mínimo es 20 FPS. Se pueden elegir valores enteros hasta la frecuencia nominal del monitor. Para uno a cuatro refrescos por cuadro usa DXGI. En las tasas intermedias programa los envíos con el reloj de alta resolución. En un monitor fijo de 120 Hz, 80 FPS alternan duraciones de pantalla distintas.

| Escena a 80 FPS | Recuperación a 90 FPS |
| --- | --- |
| ![Captura a 80 FPS](docs/auto-low.png) | ![Recuperación a 90 FPS](docs/auto-high.png) |

El gráfico de la ventana muestra la salida. En la captura del inicio de esta guía, **Pantalla 60 FPS** equivale a un cuadro cada 16,67 ms en promedio y **Captura 120 FPS** indica la entrada. El HUD destaca la entrada e indica la fuente. **Juego · PresentMon** mide las presentaciones del proceso y tiene prioridad. Si Windows requiere permiso, usá **☰ → Medir FPS del juego** desde la sesión. **Captura · Windows** mide cuadros entregados por Windows Graphics Capture, que puede agruparlos. **Pantalla** corresponde a intervalos de visualización disponibles. Si faltan, el gráfico gris muestra **Envíos** medidos. El resumen usa envíos cuando hay menos de dos tiempos de pantalla o cubren menos del 10 % de los cuadros. Los intervalos de pantalla y de envío se calculan por separado. El historial conserva una sola serie e identifica su fuente.

La prueba de la escena Direct3D 11 en Windows con una RTX 5080 a 330 Hz registró el cambio 90 → 80 → 90, tanto con intervalos del renderizador como con la captura de Windows. En esta configuración DXGI no entregó una serie de tiempos de pantalla válida. A 330 Hz, las cifras de salida corresponden a los envíos de la app. En otra prueba a 120 Hz, DXGI sí registró intervalos de pantalla. Las capturas de arriba muestran el promedio y la variación que produce una frecuencia fija con objetivos de 80 y 90 FPS. El CSV incluye `captured` y `auto_input_fps` (0 al iniciar, −1 en manual).

### Salida en ventana con cambio de FPS en vivo

**Fijo** limita la copia visible de la ventana. El motor del juego sigue renderizando de forma independiente. La captura puede sumar latencia y carga de GPU. Usá una ventana SDR o sin bordes. Evitá HDR, pantalla completa exclusiva y ventanas siempre visibles. Si cambia el tamaño o la pantalla, volvé a abrir la sesión. Windows puede mostrar un borde de captura.

![Cambio de 60 a 30 FPS en la prueba local](docs/output30.png)

Una segunda sesión de Frame At Time no puede tomar la misma ventana. Los primeros dos pasos tras un cambio pueden conservar el intervalo anterior. El CSV guarda la solicitud en `refreshes` y el paso esperado en `expected_step`. Ver [pruebas en Assetto Corsa y diferencias entre mediciones](docs/mediciones.md#salida-independiente-en-ventana).

Se usa [Windows Graphics Capture](https://learn.microsoft.com/windows/win32/api/windows.graphics.capture.interop/nf-windows-graphics-capture-interop-igraphicscaptureiteminterop-createforwindow) para la ventana seleccionada y [una cola DXGI de un cuadro](https://learn.microsoft.com/windows/win32/api/dxgi1_3/nf-dxgi1_3-idxgiswapchain2-getframelatencywaitableobject) para la salida. Las imágenes se procesan en memoria. Con el registro detallado activado se guarda telemetría en `Captures\output-*.csv`. El gráfico usa marcas de sincronización consecutivas de [DXGI](https://learn.microsoft.com/windows/win32/api/dxgi/ns-dxgi-dxgi_frame_statistics) cuando coinciden con los refrescos de presentación.

Una captura nueva puede contener los mismos píxeles. Windows puede descartar cuadros o devolver estadísticas incompletas. La gráfica gris evita indicar estabilidad de pantalla cuando faltan esos datos.

### Juegos y anti-cheat

Frame At Time no inyecta DLL, no modifica archivos del juego y no clasifica la protección inspeccionando procesos. Los títulos externos, incluidos los de estado desconocido, sólo reciben el límite por [NVAPI DRS](https://docs.nvidia.com/nvapi/group__drsapi.html). No hay certificación de compatibilidad con anti-cheat. Revisá las reglas del juego. El control externo para Intel y AMD queda pendiente.

### Overlay y seguimiento

![Overlay de Frame At Time](docs/overlay.png)

- **☰ → Medir FPS sin limitar** abre una sesión PresentMon del proceso. Windows puede pedir permiso. El HUD promedia hasta 30 intervalos y el p99 usa hasta 180. El gráfico identifica los envíos cuando faltan datos de pantalla.
- **Prueba de 30 segundos** deja cinco segundos para volver al juego. Al terminar, el HUD muestra el resultado. **Abrir carpeta de capturas** abre `%LOCALAPPDATA%\FrameAtTime\Captures`. [Definiciones de PresentMon](https://github.com/GameTechDev/PresentMon/blob/main/README-ConsoleApplication.md).
- El seguimiento de pantalla consulta [NVAPI](https://github.com/NVIDIA/nvapi/blob/51e5aae4bc40c3ccd3fb7d4dfd94256e7bfc496e/nvapi.h) sin UAC. Incluye el escritorio y otras aplicaciones. El HUD indica el peor error desde el inicio o el último cambio de objetivo, los recuentos de refrescos incorrectos (`off`) en modo fijo y las discontinuidades de muestreo (`gaps`). Sin objetivo muestra el máximo reciente. Se conserva el CSV al cambiar el perfil desde la misma pantalla. Se convierten las marcas de tiempo usando la frecuencia de QPC, verificada en este equipo a 10 MHz. El encabezado de NVIDIA no especifica la unidad para todos los controladores.
- Es una ventana externa transparente. El modo de pantalla completa exclusiva puede ocultarla y el compositor puede cambiar el modo de presentación. Las pruebas locales miden llamadas de CPU. El seguimiento externo necesita [permisos ETW](https://learn.microsoft.com/windows/win32/api/evntrace/nf-evntrace-starttracew). El auxiliar de captura solicita UAC cuando el usuario no tiene permisos para controlar sesiones ETW y ejecuta la versión verificada de Intel PresentMon con el PID elegido. Se usa la primera cadena con datos válidos.

**☰ → Pruebas y herramientas → Reproducir CSV** reproduce el primer flujo del archivo respetando sus tiempos originales. Escribí los FPS en el campo antes de abrir el menú para usarlos como referencia de color. La reproducción no aplica límites. Volvé a una prueba o seleccioná un juego para salir. Una línea amarilla marca el cambio de objetivo mientras quedan datos anteriores a la vista.

![Cambio de 120 a 60 FPS](docs/overlay-change.png)

### G-SYNC y reproyección

![Estado de VRR](docs/sync.png)

**G-SYNC / VRR** consulta cada segundo las pantallas activas y la [información VRR de NVIDIA](https://github.com/NVIDIA/nvapi/blob/51e5aae4bc40c3ccd3fb7d4dfd94256e7bfc496e/nvapi.h). Pulsá el nombre para cambiar de pantalla. Que el panel esté en modo VRR no prueba que el juego lo esté usando. El botón VRR sugiere 3 FPS debajo de la frecuencia redondeada. Es un margen práctico editable. **Half** sugiere la mitad de la frecuencia. Usá **Aplicar** para limitar la ventana o **Guardar** si estás en el perfil NVIDIA. La utilidad no cambia la configuración global de G-SYNC. [Activación desde NVIDIA](https://www.nvidia.com/content/Control-Panel-Help/vLatest/en-us/mergedProjects/Display/To_use_variable_refresh_rates.htm).

### DLSS y generación de cuadros en juegos compatibles

Elegí el ejecutable con el menú del mando. Si el controlador ya tiene un perfil para ese juego, abrí **Opciones DLSS del controlador…**. Elegí Quality, DLAA, Balanced o Performance y un multiplicador de 2× a 6× si el título y la GPU lo admiten. Guardá y reiniciá el juego con la función correspondiente habilitada dentro del juego. La lectura posterior verifica los valores del perfil. El juego o el controlador pueden ignorarlos. Consultá la [lista de compatibilidad de NVIDIA](https://www.nvidia.com/en-eu/geforce/news/nvidia-rtx-games-engines-apps/).

![Configuración por juego](docs/dlss-profile.png)

**Original** restaura cada grupo a los valores anteriores al primer cambio. Elegí Original en las dos filas y pulsá **Restore original DLSS settings** para deshacer todo. Los ajustes afectan a todos los ejecutables del perfil. El respaldo se guarda por separado en `%LOCALAPPDATA%\FrameAtTime\DLSS`. Si Frame At Time creó el perfil al aplicar un límite de FPS, restaurá primero DLSS y luego el límite. El programa nunca instala DLL en la carpeta del juego.

### RTX studio y Reflex

Escribí los FPS de **renderizado** y elegí **Estudio RTX · DLSS y Reflex…**. La escena propia usa D3D12 y Streamline. Ofrece resolución nativa, DLSS Quality, DLAA, Reflex con Boost opcional y generación de cuadros. El número pedido es el objetivo base. En una pantalla de 120 Hz con RTX 5080 podés probar 30 FPS y 4×. Mantené la escena enfocada. **Aplicar límite** cambia el límite en vivo. La gráfica mide las llamadas a Present de la escena. El multiplicador del overlay es la media de hasta 60 recuentos informados por Streamline. Una pérdida de foco puede suspender la generación. El CSV `Captures\rtx-*.csv` registra cada intervalo y la resolución interna.

![Panel RTX](docs/rtx.png)

El código de integración para motores propios está en [RtxHost.hpp](Native/RtxHost.hpp). Reflex controla la cola del proceso que crea el dispositivo. El modo externo no controla el bucle de simulación de otro proceso. Consultá [pruebas y límites](docs/rtx.md).

### Reproyección de cámara

**Late warp experiment** compara dos vistas de la misma escena D3D11. La derecha corrige giro horizontal y vertical al final de la espera con una rotación máxima de 0,065 radianes. El retículo se dibuja después.

**Window Warp · Ratón…** está disponible al elegir una ventana abierta. Usa la última captura SDR y presenta por defecto a la frecuencia del monitor. Configurá el campo horizontal de visión, las cuentas del mouse necesarias para girar 360° y una estimación del tiempo entre entrada y captura. Con **Use window cursor** se usan píxeles de desplazamiento del cursor dentro del área cliente. El seguimiento sólo funciona con la ventana seleccionada en primer plano. La pantalla pierde un 4 % por borde para dar margen al giro. El HUD del juego se desplaza con la escena. Si ves oscilaciones, revisá la sensibilidad y el retraso o elegí **Stop paced output**.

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
.\out\tests\Tests.exe auto-capture
.\out\tests\Tests.exe games-sim
.\Tests\Measure.ps1 -Seconds 15 | Format-Table
```

`auto` usa intervalos reales de la escena para probar la misma entrada que consume PresentMon. `auto-capture` usa la captura de Windows en una sesión sin permisos ETW. `games-sim` simula el foco y los botones sobre la captura real. `games` necesita poder activar la ventana de prueba.

Con `-Driver` se modifica temporalmente sólo el perfil de `FrameAtTime.Probe.exe`. Si se interrumpe el proceso antes del cierre, `.\out\tests\Tests.exe 0` restaura el perfil respaldado. Las pruebas de Measure guardan sus CSV en una carpeta única bajo `out\sessions` y bloquean otra ejecución simultánea del mismo script. Ver [resultados y limitaciones](docs/mediciones.md).

### Publicación automática

[GitHub Actions](.github/workflows/windows.yml) compila para Windows x64, ejecuta las pruebas deterministas y verifica el ZIP en cada pull request, actualización de `main` o ejecución manual. Las pruebas gráficas se realizan por separado en un equipo con GPU.

Para publicar una versión, elegí un commit probado en `main`, creá una etiqueta nueva con `git tag v0.6.0` y subila con `git push origin v0.6.0`. Reemplazá el ejemplo por la versión que corresponda. Las etiquetas con sufijo `-alpha.1`, `-beta.1` o `-rc.1` generan versiones preliminares. Al subir la etiqueta se publican el instalador, el ZIP, sus sumas SHA-256 y los archivos JSON y NUPKG que usa [Velopack](docs/Velopack-LICENSE.txt) para actualizar.

### Sesiones independientes de análisis

Cada ejecución de `Tests.exe session` lee una captura PresentMon v1, limita el análisis al tramo solicitado y escribe `review.png`, `overlay.png` y `result.json` en su propia carpeta en `out\tests\sessions`. Los argumentos son archivo, FPS, segundo inicial inclusivo y segundo final exclusivo. Se pueden ejecutar varias sesiones en paralelo sin mostrar ventanas, registrar atajos, iniciar el juego ni tocar perfiles. La propiedad `LastWindowGreen` evalúa el final del gráfico y `SpreadMs` mide la diferencia entre el intervalo máximo y el mínimo del tramo completo.

```powershell
.\out\tests\Tests.exe session .\captura.csv 60 15 70
```

Las capturas en vivo usan identificadores únicos de sesión y archivo. El perfil de NVIDIA y los ajustes de un juego siguen siendo compartidos por sus instancias. Un segundo escritorio no aísla la carga de la GPU ni las mediciones físicas de la misma pantalla.
