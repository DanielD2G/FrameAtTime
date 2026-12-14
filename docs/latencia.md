# Controles a 240 Hz con imagen a 30 FPS

Un juego puede leer el mouse cada 4,17 ms y dibujar cada 33,33 ms. Eso permite registrar una pulsación breve entre cuadros. Cuándo modifica el juego su estado y cuándo se ve el resultado son dos decisiones adicionales del motor.

## Qué puede cambiar Frame At Time

Activá **Menú y ajustes → Baja latencia**. Funciona con Fijo y Auto y empieza desactivado. El interruptor activa las cuatro funciones juntas. Al volver a abrir el menú aparece **Avanzado…** para personalizarlas.

| Opción avanzada | Efecto |
| --- | --- |
| Espera antes del próximo cuadro | Deja parte de la espera para después de Present, antes de volver al juego. |
| Espera adaptativa | Ajusta el margen de espera activa entre 0,25 y 1,5 ms en función de las demoras de Windows. |
| Compensación experimental | Detecta demoras periódicas de Present y adelanta la llamada hasta un 1 % del intervalo, con un máximo de 0,2 ms. |
| Espera final en ensamblador | Ejecuta el último tramo de espera en x64 con el mismo reloj de alta resolución. |

El interruptor principal apaga las cuatro funciones y conserva tu selección hasta salir de la app. Si desmarcás la última opción desde Avanzado, se apaga el modo y la siguiente activación vuelve a usar las cuatro.

| Modo | Orden del trabajo en un juego que lee los controles al empezar cada cuadro |
| --- | --- |
| Habitual | Lectura → actualización y dibujo → espera del limitador → Present |
| Baja latencia | Espera principal → lectura → actualización y dibujo → ajuste final → Present |

Después de un Present exitoso, el [limitador](../Native/PresentLimiter.hpp) calcula el tiempo libre hasta el próximo objetivo. Reserva el mayor coste de actualización y dibujo observado en los últimos 16 cuadros, más el mayor entre 1,5 ms y el 10 % de ese coste. Si queda menos de 1 ms libre, omite la primera espera. El ajuste final conserva el reloj del límite. Auto descuenta ambas esperas.

El dato **Espera tras Present** en las estadísticas mide tiempo trasladado. Para conocer la mejora hay que medir desde la entrada. Si el juego procesa controles en un hilo que ya va por delante, o si la GPU está saturada, el beneficio puede ser escaso. Si la carga sube de golpe, algún cuadro puede llegar tarde. [Epic explica el efecto de los distintos hilos en Unreal](https://dev.epicgames.com/documentation/en-us/unreal-engine/low-latency-frame-syncing-in-unreal-engine).

## Qué hacen otros sistemas

- [NVIDIA Reflex](https://developer.nvidia.com/performance-rendering-tools/reflex) coordina el trabajo de CPU y GPU. [AMD Anti-Lag 2](https://gpuopen.com/learn/integrating-amd-radeon-anti-lag-2-sdk-in-your-game/) ubica la espera justo antes de que el motor consulte los controles. Frame At Time conoce las llamadas a Present y estima el tiempo libre sin acceso al inicio de la simulación ni a la cola interna de la GPU.
- [Special K](https://wiki.special-k.info/en/Advanced/Video) también documenta un limitador con dos esperas. Frame At Time conserva los parámetros de sincronización del juego.
- [Reflex 2 Frame Warp](https://www.nvidia.com/en-us/geforce/news/reflex-2-even-lower-latency-gameplay-with-frame-warp/) usa una posición de cámara más reciente para modificar la imagen ya dibujada. Requiere información adicional del motor y solo corrige la vista.
- Windows ya puede acumular varios eventos entre cuadros mediante [Raw Input](https://learn.microsoft.com/en-us/windows/win32/inputdev/about-raw-input). [GameInput](https://learn.microsoft.com/en-us/gaming/gdk/docs/reference/input/gameinput/interfaces/igameinput/methods/igameinput_getnextreading) permite recorrer cambios anteriores. Repetir eventos con [SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput) podría duplicar acciones sin aumentar la frecuencia de actualización del motor.

## Prueba reproducible

Ejecutá `.\build.cmd` y después `.\out\tests\Tests.exe input` y `.\out\tests\Tests.exe input12`. La [escena](../Native/Probe.cpp) usa un [hilo de muestreo](../Native/InputSampler.hpp) a 240 Hz en todos los tramos. Simula una pulsación de dos lecturas cada 13 para variar su posición dentro del cuadro. Cada pulsación mueve la barra una sola vez. Se simulan unos 4,17 ms de trabajo por cuadro. Cada tramo descarta los primeros 500 ms y mide unos tres segundos.

**Media desde la detección de la pulsación simulada hasta la llamada a Present**, en milisegundos. Prueba local en una GeForce RTX 5080 con las cuatro funciones activas en los tramos de baja latencia. Se midieron 30,00 FPS y entre 239,3 y 240,0 lecturas por segundo.

| Prueba | Fijo habitual | Fijo con baja latencia | Auto con baja latencia | Fijo al desactivar |
| --- | ---: | ---: | ---: | ---: |
| Direct3D 11 | 49,59 | 20,44 | 23,43 | 51,19 |
| Direct3D 12 | 50,03 | 22,37 | 22,63 | 50,29 |

Hubo entre 56 y 57 cuadros con pulsaciones por tramo. El recuento de pulsaciones coincidió con el esperado. El hilo de muestreo tuvo el mismo objetivo de 240 Hz en ambos modos, por lo que esta comparación mide el efecto conjunto de las cuatro opciones. Quedan fuera la entrada física del dispositivo, la cola posterior a Present y el monitor. Los resultados corresponden a la escena propia. Las pruebas `inject` e `inject12` comprueban el límite y la espera en una escena sin integración, sin medir pulsaciones.

Para probar con el mouse, ejecutá `.\out\FrameAtTime.Probe.exe --mouse12 240`, elegí esa ventana en la app y fijá 30 FPS. Dale foco a la escena, mové el puntero dentro de la ventana y hacé clic para alternar el color de la barra. Compará la respuesta con la opción activada y desactivada. El parámetro `240` define la carga simulada de la escena. El hilo de lectura tiene su propio reloj a 240 Hz.
