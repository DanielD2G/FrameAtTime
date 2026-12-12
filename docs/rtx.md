# DLSS, Reflex y Frame Warp en Frame At Time

Implementación y pruebas del 12 de diciembre de 2026. Las mediciones de Frame At Time están separadas de las referencias a otros proyectos. No se ejecutaron mods de terceros.

## Resultados locales

Windows x64, GeForce RTX 5080, controlador 621.47, pantalla de 120 Hz y [Streamline 2.14.16](https://github.com/NVIDIA-RTX/Streamline/releases/tag/v2.14.16). La escena D3D12 dibuja una carretera y calcula color, profundidad normalizada y vectores de movimiento desde la cámara anterior sin incluir el desplazamiento temporal. DLSS Quality recibió 853 × 480 y produjo 1280 × 720. DLAA recibió 1280 × 720. Los ensayos incluyen el overlay de la aplicación.

Cada ejecución comenzó con una petición de 60 FPS. Después de recoger al menos 45 intervalos la prueba cambió el límite por stdin. En la tabla se muestran **todos** los intervalos a la segunda tasa. El [CSV de resultados](rtx-results.csv) también incluye el arranque. El primer cuadro de cada tasa queda sin intervalo comparable. Los valores de frametime miden el tiempo entre llamadas a Present de cuadros renderizados. La columna de presentaciones usa el contador de Streamline cuando se solicita FG. En la prueba sin FG se registra una llamada por cuadro.

| Renderizado | Objetivo | FPS base medios | Intervalos | Presentaciones | Factor medio | Error p99 de la base |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Nativo + Reflex | 30 | 30,03 | 153 | 153 | 1,00× | 0,10 ms |
| DLSS Quality + Reflex | 30 | 30,02 | 421 | 842 | 2,00× | 0,17 ms |
| DLAA + Reflex Boost | 30 | 30,05 | 421 | 1684 | 4,00× | 0,86 ms |
| DLSS Quality + Reflex, 6× | 30 | 27,50 | 384 | 2304 | 6,00× | 3,20 ms |
| DLSS Quality + Reflex, 6×, primera prueba a 20 | 20 | 20,01 | 281 | 876 | 3,12× | 0,23 ms |
| DLSS Quality + Reflex, 6×, segunda prueba a 20 | 20 | 20,05 | 280 | 1680 | 6,00× | 8,69 ms |

En la primera pasada a 20 FPS, 162 intervalos tuvieron una sola presentación. En pruebas de inicialización, Streamline indicó que suspende FG cuando la ventana carece de foco. El registro por cuadro no permite atribuir cada caída a esa causa. Un factor alto puede superar la frecuencia del monitor o reducir los FPS base. El controlador informó 6× a 27,5 FPS en la petición de 30. La pantalla de 120 Hz no puede mostrar 165 imágenes completas por segundo. No se midieron latencia óptica, mejora de respuesta respecto a Reflex apagado ni estabilidad de intervalos entre imágenes generadas.

![Overlay DLAA con cuatro presentaciones por cuadro](rtx-1-4.png)

## Qué se integró

* **D3D12.** [RtxHost.hpp](../Native/RtxHost.hpp) recibe un identificador propio de proyecto, inicializa Streamline antes de DXGI, comprueba funciones por adaptador y usa un token por cuadro. [Rtx.cpp](../Native/Rtx.cpp) enlaza la implementación con un dispositivo y una cola propios. El temporizador de Frame At Time limita el inicio de la simulación. Se desactiva el límite adicional de Reflex. Se ejecuta la espera de Reflex antes de la simulación con marcadores PCL de simulación, envío y presentación. La escena usa una cámara animada. El marcador de entrada identifica el punto de muestreo, sin medir una acción física del usuario.
* **Perfiles de juego.** Se escriben sólo los campos NGX de [NvApiDriverSettings.h](https://github.com/NVIDIA/nvapi/blob/main/NvApiDriverSettings.h) del perfil seleccionado. La prueba en el ejecutable de la demo configuró Quality, DLAA, Balanced y Performance, verificó los valores, conservó el límite independiente y restauró el perfil. No se validó la adopción de esos valores en un juego comercial. El controlador puede limitar los [juegos y funciones compatibles](https://www.nvidia.com/en-eu/geforce/news/nvidia-rtx-games-engines-apps/).
* **Reproyección externa D3D11.** La corrección bidimensional rota los rayos de la cámara con datos recientes del mouse. Se usa un margen fijo del 4 % por borde y se reduce el ángulo si alguna esquina sale del área visible. Para una captura que supere 100 ms de antigüedad incluida la demora estimada, se anula la corrección. Se comprobaron 27 píxeles mediante lectura de la GPU y proyección analítica con movimiento positivo, negativo y nulo. La prueba de captura con entrada relativa automatizada registró cero correcciones. Este modo necesita validación con un mouse físico en el juego. La copia externa no incorpora el runtime propietario de NVIDIA Frame Warp.

En la prueba de ventana con cursor (`cursor-output.csv`), la fuente D3D11 de la aplicación funcionó a 30 FPS. El tramo a 120 Hz tuvo 468 registros de salida y 350 reutilizaciones. Tres pares no tuvieron marcas completas. Se detectó un intervalo con recuento incorrecto de refrescos en el tramo de 30 FPS. El movimiento diagonal del cursor durante el tramo de 40 FPS produjo 20 correcciones, seis sobre capturas reutilizadas. El indicador confirma que se aplicó la rotación. La prueba no cuantifica la precisión de la orientación en un juego. El archivo `relative-output.csv` corresponde al experimento independiente con mouse relativo.

## Reproducción

En la raíz del proyecto, con el SDK opcional instalado y el programa cerrado, las pruebas de GPU abren ventanas excepto la validación de píxeles. La prueba de perfil usa y restaura únicamente el perfil aislado de la demo. Las pruebas RTX requieren que la escena esté en primer plano. El ejemplo de 6× es para hardware compatible.

```powershell
.\Tests\Get-Streamline.ps1
.\build.cmd
.\out\WarpGpu.exe
.\out\tests\Tests.exe dlss-profile
.\out\tests\Tests.exe window-warp
.\out\tests\Tests.exe rtx 2 1 0
.\out\tests\Tests.exe rtx 0 2 0
.\out\tests\Tests.exe rtx 1 4 1
.\out\tests\Tests.exe rtx 0 6 0 20
.\Tests\Analyze-Rtx.ps1 .\quality-2x.csv
```

Los argumentos RTX eligen renderizado (0 Quality, 1 DLAA, 2 nativo), multiplicador (1 desactiva FG), Boost (0 o 1) y tasa final opcional. Cada sesión emite la ruta del CSV. Para repetir el análisis usá esa ruta o un archivo del ZIP de mediciones.

## Qué permite cada punto de integración

| Punto de acceso | Qué permite | Qué falta validar |
| --- | --- | --- |
| Captura externa de ventana | Presentar una copia al ritmo de la pantalla. Aproximar el giro si se conoce la cámara. | El HUD viene mezclado con la escena. Faltan profundidad, vectores y el instante de lectura de entrada del juego. |
| Plugin de escalado temporal | Reutilizar los datos de FSR 2+, XeSS o DLSS para otra reconstrucción temporal. | Escalas y dirección de vectores, desplazamiento subpíxel, profundidad, exposición y reinicio del historial ante cortes. |
| Plugin con acceso al inicio de cada cuadro | Programar la espera de Reflex antes de leer la entrada y medir la cola CPU/GPU. | Qué hilo simula el juego y en qué punto toma la entrada. Un callback de presentación puede llegar demasiado tarde. |
| Plugin de cámara y renderizado | Reproyectar la escena con la última orientación y componer la interfaz encima. | Matrices de ambas cámaras, sincronización del cuadro, cobertura de bordes y profundidad para desplazamientos. |

### DLSS

[OptiScaler](https://github.com/optiscaler/OptiScaler) documenta la sustitución de escaladores temporales. La existencia de un selector de XeSS o FSR no prueba que se entreguen todos los datos. La [guía de Super Resolution](https://github.com/NVIDIA-RTX/Streamline/blob/main/docs/ProgrammingGuideDLSS.md) exige color de entrada, destino de salida, profundidad y vectores de movimiento, además de constantes coherentes. Cambiar una biblioteca de versión sólo sirve si ya existe una integración compatible.

[Frame Generation](https://github.com/NVIDIA-RTX/Streamline/blob/main/docs/ProgrammingGuideDLSS_G.md) es independiente del reescalado. Requiere además manejar la escena sin interfaz y la presentación de imágenes generadas. Mantener por separado los contadores de cuadros renderizados, generados y efectivamente mostrados.

### Reflex Low Latency

[Special K](https://wiki.special-k.info/advanced/video) demuestra la posibilidad de añadir Reflex a juegos D3D11 y D3D12 compatibles y compara varios puntos del cuadro. En una integración autorizada, ejecutar la espera una vez por cuadro de simulación, asociar las marcas de entrada, simulación, render y presentación al mismo identificador y evitar esperas de dos limitadores simultáneos. [Streamline](https://github.com/NVIDIA-RTX/Streamline/blob/main/docs/ProgrammingGuideReflex.md) separa el control de latencia, el límite temporal y la medición PCL. Usar Reflex únicamente en el dispositivo de la copia externa no controla la simulación del juego.

### Frame Warp con y sin el SDK

[NVIDIA anunció el 9 de diciembre](https://www.nvidia.com/en-us/geforce/news/reflex-2-frame-warp-available-now-in-the-finals/) el lanzamiento en THE FINALS y la futura publicación del SDK. El [ejemplo oficial de Streamline](https://github.com/NVIDIA-RTX/Streamline_Sample) ya documenta una ruta NGX que requiere un paquete adicional. Esa muestra separa Latewarp y DLSS Frame Generation. No extrapolar esa restricción de la muestra a todos los motores.

* **Componente NVIDIA.** [Reflex2 Warp Lab](https://github.com/chasmlol/reflex2-warp-lab) describe una prueba D3D12 con el runtime de NVIDIA y sin el SDK público específico de Frame Warp. [El prototipo para Cyberpunk 2077](https://github.com/chasmlol/reflex2-framewarp-reshade) muestra una integración específica del juego. La disponibilidad del ejemplo no concede derechos de redistribución del runtime. No incluir binarios propietarios en el paquete MIT sin comprobar sus términos.
* **Reproyección propia.** [XPAR](https://github.com/xPoiler/Reshade-Asynchronous-Reprojection) documenta una implementación independiente y un modo de giro cuando falta la profundidad. Puede orientar el diseño. Su código tiene licencia GPL-3.0. En [LateWarp.hpp](../Native/LateWarp.hpp) ya hay un prototipo propio de giro horizontal. El siguiente experimento razonable es reproyectar giro horizontal y vertical con las matrices originales y tardías, renderizar con margen para cubrir bordes y añadir la interfaz después. Un giro puro con el mismo centro óptico permite trabajar con direcciones. Al desplazar la cámara hacen falta distancias y un tratamiento de las zonas recién visibles.

## Trabajo pendiente en motores y juegos

1. Empezar en una escena propia con cámara y HUD separados. Usar un movimiento reproducible y comparar la imagen reproyectada contra un render de referencia con la pose tardía. Registrar error angular, bordes sin datos y desplazamiento del HUD.
2. Probar a 30 y 60 FPS de simulación en 120 Hz, con el mismo recorrido, overlay y configuración. Comparar salida base, sólo Reflex, sólo reproyección y ambos. Medir el coste GPU y la edad de la entrada de cámara por separado de la latencia de simulación. La rotación puede responder antes aunque la física siga actualizándose 30 veces por segundo.
3. Registrar todos los intervalos, arranque, cambios de tasa, repeticiones y descartes. Contrastar con DXGI y el monitor. La edad de entrada al enviar el cuadro no equivale a la latencia hasta la luz emitida. Ninguna de estas funciones garantiza variación nula.
4. Para Assetto Corsa, [ac-dlssg](https://github.com/flopsy2iqq/ac-dlssg) documenta un puente de D3D11 a D3D12 que depende de DLSS ya activo en CSP 0.3.0-preview o superior. La versión 0.2.11 examinada no satisface ese requisito. Tratar esa vía como específica del juego.

Limitar los plugins a títulos y modos donde estén permitidos. Para juegos con anti-cheat, usar la opción nativa del juego si existe. El seguimiento externo depende también de las reglas de cada título.
