# Frame At Time

Limitador para Windows x64 con perfiles NVIDIA por aplicación y un módulo C++ de cadencia para motores que lo integran directamente. Licencia MIT.

![Prueba de Direct3D 11 a 120 FPS](docs/d3d11.png)

## Uso

1. Abrí `FrameAtTime.exe`. Al inicio se mide el reloj local. Este modo no limita juegos. Se suspende al minimizar la ventana si el overlay está oculto.
2. Con el botón de cuatro cuadrados elegí el ejecutable de renderizado o una ventana abierta. Evitá seleccionar el launcher. Todo ejecutable externo usa el perfil del controlador.
3. Escribí un límite entre 20 y 1000 FPS y pulsá **Apply** o Enter. Reiniciá el juego para que lea la configuración. El perfil persiste al cerrar la utilidad y puede afectar a otros programas con el mismo nombre de archivo. Si el controlador agrupa varios ejecutables se pide confirmación.
4. Para deshacer el cambio, elegí el juego guardado y usá **Restore previous NVIDIA limit** en el menú o aplicá 0. El respaldo se guarda en `%LOCALAPPDATA%\FrameAtTime\Profiles`. Evitá editar el perfil desde otra herramienta al mismo tiempo.

El alfiler mantiene la ventana visible. El menú **Direct3D 11 test** abre una prueba con movimiento propia. Permite cambiar FPS mientras corre. **Local timing test** vuelve a medir sólo el reloj. La escala vertical de la curva abarca ±50 % del intervalo objetivo con un mínimo de ±2 ms. Los extremos fuera de rango se recortan. Cada punto representa una muestra, el texto promedia hasta 120 intervalos. En un perfil sin datos se muestra un aviso.

### Juegos y anti-cheat

Frame At Time no inyecta DLL, no modifica archivos del juego y no clasifica la protección inspeccionando procesos. Los títulos externos, incluidos los de estado desconocido, sólo reciben el límite por [NVAPI DRS](https://docs.nvidia.com/nvapi/group__drsapi.html). No hay certificación de compatibilidad con anti-cheat. Revisá las reglas del juego. El control externo para Intel y AMD queda pendiente.

### Overlay y seguimiento

![Overlay de Frame At Time](docs/overlay.png)

- Seleccioná la **ventana abierta** del juego desde los cuatro cuadrados. Si cambiaste el límite y reiniciaste el juego, elegí el nuevo proceso. Un perfil guardado por sí solo no aporta datos en vivo.
- **Ctrl + Alt + F** muestra u oculta el overlay externo. Al mostrarlo por primera vez con un proceso seleccionado se inicia la captura. También podés elegir **Track live + save CSV**. Aceptá el aviso de Windows sólo si querés medir ese título. Si otra aplicación usa el atajo, usá el menú.
- **Benchmark 30 seconds** deja cinco segundos para volver al juego y mide treinta. El overlay queda visible con el resultado. Las pruebas gráficas locales también lo muestran. **Stop tracking** cierra la sesión en vivo. Ocultar el overlay mantiene la captura. Las sesiones en vivo generan CSV que crecen con la duración. **Open captures folder** abre `%LOCALAPPDATA%\FrameAtTime\Captures`.
- En juegos, la ventana principal mide intervalos de Present y el overlay muestra cambios de imagen según PresentMon. Los FPS del overlay promedian las últimas 30 muestras y el p99 es el percentil de los últimos 180 tiempos de cuadro. El error p99 final mide la desviación absoluta respecto del límite. Los descartes se cuentan por separado. [Definiciones de PresentMon](https://github.com/GameTechDev/PresentMon/blob/main/README-ConsoleApplication.md).
- Es una ventana externa transparente. El modo de pantalla completa exclusiva puede ocultarla y el compositor puede cambiar el modo de presentación. Las pruebas locales miden llamadas de CPU. El seguimiento externo necesita [permisos ETW](https://learn.microsoft.com/windows/win32/api/evntrace/nf-evntrace-starttracew). El auxiliar de captura solicita UAC cuando el usuario no tiene permisos para controlar sesiones ETW y ejecuta la versión verificada de Intel PresentMon con el PID elegido. Se usa la primera cadena con datos válidos.

**Replay PresentMon CSV** reproduce el primer flujo del archivo respetando sus tiempos originales. La palabra Replay identifica estas muestras. La reproducción no aplica límites. Volvé a una prueba o seleccioná un juego para salir. En las pruebas propias una línea amarilla marca el cambio de objetivo mientras quedan datos anteriores a la vista.

![Cambio de 120 a 60 FPS](docs/overlay-change.png)

### G-SYNC y reproyección

![Estado de VRR](docs/sync.png)

**G-SYNC / VRR** consulta cada segundo las pantallas activas y la [información VRR de NVIDIA](https://github.com/NVIDIA/nvapi/blob/51e5aae4bc40c3ccd3fb7d4dfd94256e7bfc496e/nvapi.h). Pulsá el nombre para cambiar de pantalla. Que el panel esté en modo VRR no prueba que el juego lo esté usando. El botón VRR sugiere 3 FPS debajo de la frecuencia redondeada. Es un margen práctico editable. **Half** sugiere la mitad de la frecuencia. Usá **Apply** para guardar el límite. La utilidad no cambia la configuración global de G-SYNC. [Activación desde NVIDIA](https://www.nvidia.com/content/Control-Panel-Help/vLatest/en-us/mergedProjects/Display/To_use_variable_refresh_rates.htm).

**Late warp experiment** muestra dos vistas de la misma escena propia de Direct3D 11. Mové el cursor dentro de la demo para girar la cámara. La vista derecha remuestrea el giro horizontal al final de la espera y reproyecta los rayos de cámara sobre una textura con margen. La corrección máxima es 0,09 radianes. No corrige traslación, oclusiones ni objetos en movimiento. Es una prueba local independiente de [NVIDIA Reflex 2](https://www.nvidia.com/en-gb/geforce/news/reflex-2-frame-warp-available-now-in-the-finals/), que requiere integración en el motor del juego.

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

## Compilación y pruebas

Hace falta Windows 10 1803 o posterior x64, .NET 8 SDK y Visual Studio 2022 Build Tools con C++ x64 y Windows SDK. La distribución requiere .NET Desktop Runtime 8 x64. El ZIP incluye Intel PresentMon 2.3.0 x64 con su [licencia](docs/PresentMon-LICENSE.txt). Al compilar desde el repositorio, el segundo comando descarga y verifica la herramienta opcional.

```powershell
.\build.cmd
.\Tests\Get-PresentMon.ps1
.\out\FrameAtTime.exe
```

El build ejecuta pruebas deterministas del reloj, política de sesión y parser CSV. Las siguientes pruebas requieren una GPU Direct3D 11. Cerrá la utilidad antes de correrlas. El test de UI también lee el perfil NVIDIA del ejecutable de prueba.

```powershell
.\out\tests\Tests.exe ui
.\Tests\Measure.ps1 -Seconds 15 | Format-Table
```

Con `-Driver` se modifica temporalmente sólo el perfil de `FrameAtTime.Probe.exe`. Si se interrumpe el proceso antes del cierre, `.\out\tests\Tests.exe 0` restaura el perfil respaldado. Los CSV se escriben en `out`. Ver [resultados y limitaciones](docs/mediciones.md).
