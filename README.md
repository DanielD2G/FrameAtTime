# Frame At Time

Limitador para Windows x64 con perfiles NVIDIA por aplicación y un módulo C++ de cadencia para motores que lo integran directamente. Licencia MIT.

![Prueba de Direct3D 11 a 120 FPS](docs/d3d11.png)

## Uso

1. Abrí `FrameAtTime.exe`. Al inicio se mide el reloj local. Este modo no limita juegos. Se suspende al minimizar la ventana.
2. Con el botón de cuatro cuadrados elegí el ejecutable de renderizado o una ventana abierta. Evitá seleccionar el launcher. Todo ejecutable externo usa el perfil del controlador.
3. Escribí un límite entre 20 y 1000 FPS y pulsá **Apply** o Enter. Reiniciá el juego para que lea la configuración. El perfil persiste al cerrar la utilidad y puede afectar a otros programas con el mismo nombre de archivo. Si el controlador agrupa varios ejecutables se pide confirmación.
4. Para deshacer el cambio, elegí el juego guardado y usá **Restore previous NVIDIA limit** en el menú o aplicá 0. El respaldo se guarda en `%LOCALAPPDATA%\FrameAtTime\Profiles`. Evitá editar el perfil desde otra herramienta al mismo tiempo.

El alfiler mantiene la ventana visible. El menú **Direct3D 11 test** abre una prueba con movimiento propia. Permite cambiar FPS mientras corre. **Local timing test** vuelve a medir sólo el reloj. La escala vertical de la curva abarca ±50 % del intervalo objetivo con un mínimo de ±2 ms. Los extremos fuera de rango se recortan. Cada punto representa una muestra, el texto promedia hasta 120 intervalos. En un perfil sin datos se muestra un aviso.

### Juegos y anti-cheat

Frame At Time no inyecta DLL, no modifica archivos del juego y no clasifica la protección inspeccionando procesos. Los títulos externos, incluidos los de estado desconocido, sólo reciben el límite por [NVAPI DRS](https://docs.nvidia.com/nvapi/group__drsapi.html). No hay certificación de compatibilidad con anti-cheat. Revisá las reglas del juego. El control externo para Intel y AMD queda pendiente.

Para medir un proceso elegido entre las ventanas abiertas, **Measure with PresentMon** inicia opcionalmente la copia de PresentMon de NVIDIA FrameView SDK en Archivos de programa. Se lee la primera cadena de presentación con datos válidos para ese PID. Sólo se admiten métricas CSV v1. La medición con [ETW requiere permisos de Windows](https://learn.microsoft.com/windows/win32/api/evntrace/nf-evntrace-starttracew). La aplicación no solicita elevación ni cambia permisos. La falta de telemetría no impide guardar un perfil.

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

Hace falta Windows 10 1803 o posterior x64, .NET 8 SDK y Visual Studio 2022 Build Tools con C++ x64 y Windows SDK. La distribución requiere .NET Desktop Runtime 8 x64. No se incluye el controlador NVIDIA ni PresentMon.

```powershell
.\build.cmd
.\out\FrameAtTime.exe
```

El build ejecuta pruebas deterministas del reloj, política de sesión y parser CSV. Las siguientes pruebas requieren una GPU Direct3D 11. Cerrá la utilidad antes de correrlas. El test de UI también lee el perfil NVIDIA del ejecutable de prueba.

```powershell
.\out\tests\Tests.exe ui
.\Tests\Measure.ps1 -Seconds 15 | Format-Table
```

Con `-Driver` se modifica temporalmente sólo el perfil de `FrameAtTime.Probe.exe`. Si se interrumpe el proceso antes del cierre, `.\out\tests\Tests.exe 0` restaura el perfil respaldado. Los CSV se escriben en `out`. Ver [resultados y limitaciones](docs/mediciones.md).
