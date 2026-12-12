# DLSS, Reflex y Frame Warp en Frame At Time

Investigación del 12 de diciembre de 2026. Los proyectos de terceros documentan sus propias pruebas. No se ejecutaron esos binarios ni se validaron sus cifras en este proyecto.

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

## Prueba propuesta

1. Empezar en una escena propia con cámara y HUD separados. Usar un movimiento reproducible y comparar la imagen reproyectada contra un render de referencia con la pose tardía. Registrar error angular, bordes sin datos y desplazamiento del HUD.
2. Probar a 30 y 60 FPS de simulación en 120 Hz, con el mismo recorrido, overlay y configuración. Comparar salida base, sólo Reflex, sólo reproyección y ambos. Medir el coste GPU y la edad de la entrada de cámara por separado de la latencia de simulación. La rotación puede responder antes aunque la física siga actualizándose 30 veces por segundo.
3. Registrar todos los intervalos, arranque, cambios de tasa, repeticiones y descartes. Contrastar con DXGI y el monitor. La edad de entrada al enviar el cuadro no equivale a la latencia hasta la luz emitida. Ninguna de estas funciones garantiza variación nula.
4. Para Assetto Corsa, [ac-dlssg](https://github.com/flopsy2iqq/ac-dlssg) documenta un puente de D3D11 a D3D12 que depende de DLSS ya activo en CSP 0.3.0-preview o superior. La versión 0.2.11 examinada no satisface ese requisito. Tratar esa vía como específica del juego.

Limitar los plugins a títulos y modos donde estén permitidos. Para juegos con anti-cheat, usar la opción nativa del juego si existe. El seguimiento externo depende también de las reglas de cada título.
