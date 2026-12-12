# Prueba local del 12 de diciembre de 2026

Equipo con NVIDIA GeForce RTX 5080, controlador 32.0.16.2147 y pantalla configurada a 120 Hz. Windows x64. Se ejecutó `Tests/Measure.ps1 -Seconds 15 -Driver` con una escena Direct3D 11 liviana en ventana, presentación sin sincronización vertical y reloj QPC inmediatamente antes de llamar a Present.

Se mide el intervalo entre llamadas de la CPU. Esto no mide cuándo se ilumina un píxel, el tiempo de renderizado de un juego, la latencia de entrada ni el número de cuadros descartados por el compositor. El [resumen CSV](resultados.csv) contiene las estadísticas de los intervalos sin suavizar, separadas por tramo. El percentil 99 se calcula por rango más cercano sobre el error absoluto respecto de 1000/FPS.

## Espera integrada

El tramo estable comprende desde el segundo 1 inclusive hasta el segundo 15 exclusivo. Se midió una corrida por límite.

| Objetivo | Media FPS | Intervalos | Error p99 | Error máximo | Errores > 0,1 ms |
| --- | --- | --- | --- | --- | --- |
| 30 | 30,0000 | 420 | 0,00807 ms | 0,01613 ms | 0 |
| 60 | 60,0000 | 840 | 0,10407 ms | 0,13633 ms | 9 |
| 120 | 120,0000 | 1680 | 0,00017 ms | 0,03183 ms | 0 |

Durante el primer segundo, los errores máximos fueron de 0,00017 ms, 2,18367 ms y 12,48477 ms respectivamente. El promedio estable no implica cadencia perfecta. En otra prueba de interfaz, la misma ventana pasó de 120 a 60 FPS sin reiniciar y se verificó un intervalo medio entre 16 y 18 ms después del cambio.

## Sólo controlador NVIDIA

Se desactivó la espera integrada para aislar el efecto del perfil. Se fijó 120 antes de iniciar y se guardó 60 con el proceso abierto al cabo de unos 15 segundos.

| Tramo | Media FPS | Error p99 respecto del objetivo |
| --- | --- | --- |
| 120 al iniciar, segundos 1–14 | 120,0048 | 0,33743 ms |
| 60 en caliente, segundos 16–30 | 120,0048 | 8,35487 ms |
| 60 tras reiniciar, segundos 1–15 | 60,0024 | 0,02207 ms |

La lectura del perfil confirmó 60 incluso cuando la prueba seguía a 120. Tras la prueba se verificó la eliminación del perfil temporal. No se modificó el límite global.

## Alcance de la validación

Se probaron los estados internos protegido, desconocido y autorizado con datos de prueba. No se ejecutaron juegos protegidos. Se probó el lector de CSV de PresentMon con entradas controladas. Se validaron el cambio de objetivo, el rechazo de 0 en la prueba, el alfiler y la transición al perfil externo mediante WPF. [Captura del modo externo](profile.png).

## Assetto Corsa en la RTX 5080 y LG TV de 120 Hz

Benchmark local del juego con los componentes instalados en la máquina. Se activó el benchmark integrado en una pantalla en lugar de OpenVR. El límite del juego y su V-Sync estaban desactivados. Cada ejecución tuvo el límite NVIDIA aplicado antes de arrancar. Se restauraron los archivos de configuración con verificación de hash y se comprobó que el perfil volvió a su estado inicial.

Se usó Intel PresentMon 2.3.0 x64 en formato v1. Se analizaron los segundos 15 a 70 de cada captura de 75 s para excluir el arranque. El p99 de la tabla mide el error absoluto del intervalo mostrado respecto del objetivo. Los descartes corresponden a los eventos marcados con Dropped. Los tiempos de visualización estimados por PresentMon no miden el tiempo físico de respuesta del panel ni la latencia de entrada.

| Límite | Presentación observada | VRR según NVAPI | FPS Present | FPS mostrados | Descartes | Error p99 |
| --- | --- | --- | ---: | ---: | ---: | ---: |
| 117 | Composed Flip en ventana | Sin confirmar | 116,91 | 64,93 | 2860 / 6430 | 24,82 ms |
| 117 | Hardware Composed Independent Flip | Activo | 116,10 | 116,11 | 0 / 6386 | 6,88 ms |
| 60 | Composed Flip con pantalla completa solicitada | Sin confirmar | 59,97 | 44,93 | 827 / 3298 | 25,01 ms |
| 60 | Hardware Composed Independent Flip | Activo | 59,99 | 59,99 | 0 / 3299 | 3,82 ms |

En la mejor pasada a 60 FPS todavía hubo 821 intervalos mostrados con errores mayores a 1 ms. La coincidencia entre VRR y menor cantidad de descartes no aísla la causa. Cambiaron también el modo de presentación y las condiciones de la sesión. Una prueba preliminar detectó que el nombre corto acs.exe llevaba al perfil ACS. Se corrigió la selección para consultar por ruta completa y se repitieron las pruebas con el perfil Assetto Corsa.

[Datos por tramo](assetto.csv). Para reproducir el cálculo sobre los archivos de captura usá el límite y el nombre de la fila correspondiente.

```powershell
.\Tests\Analyze.ps1 -Csv .\repeat-60.csv -Target 60 -From 15 -Until 70
```

### Overlay y latencia

Las cuatro capturas de la tabla anterior se hicieron antes de incorporar el overlay. El intento adicional de registrar Assetto Corsa en vivo con el auxiliar de Frame At Time no recibió confirmación UAC antes de expirar. En las pruebas posteriores se midió con el overlay de pantalla y PresentMon de Intel. No se aisló el impacto del overlay en el rendimiento. Se verificaron su visibilidad en WPF, el registro del atajo, el controlador del mensaje de Windows, la actualización con la prueba local y la reproducción del CSV de Assetto Corsa mientras la ventana se ocultaba y reaparecía. No se simuló la pulsación física del teclado.

![Reproducción de tiempos del juego](overlay-replay.png)

En la prueba de reproyección propia se registraron 181 actualizaciones de orientación en 3 s a 60 FPS con un máximo de 0,021406 radianes. Es una medición de la corrección enviada al shader. No se ha medido una reducción de latencia de entrada ni se integró NVIDIA Reflex 2.

## Cadencia por refresco fijo

En el mismo equipo se probó el perfil **Sync to fixed refresh**. Desactiva el temporizador Max Frame Rate del perfil y pide V-Sync con un intervalo entero de refrescos y frecuencia fija. El juego corrió en pantalla completa con su propia sincronización vertical activada. El perfil afecta a dos ejecutables. Se guardaron resultados y se verificó la restauración de los ajustes originales después de cada pasada.

### Resultado a 60 FPS

| Limitador de NVIDIA y VRR | Dos refrescos por imagen |
| --- | --- |
| ![Gráfico gris, intervalos irregulares](gray.png) | ![Gráfico verde, cadencia estable](green.png) |
| ![Overlay gris](overlay-gray.png) | ![Overlay verde](overlay-green.png) |

Las imágenes se generaron con el código de la aplicación reproduciendo el tramo medido. Cada gráfico contiene los últimos 180 intervalos mostrados. Los colores evalúan tolerancias. Los datos completos están en el [resumen CSV](fixed.csv). El caso de referencia con VRR se había medido sin overlay. También cambiaron los ajustes del juego y del controlador, así que esta comparación no permite atribuir toda la mejora a un ajuste aislado.

| Modo | FPS mostrados | Intervalos | Descartes | Error p99 | Peor error | Mediana hasta pantalla |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 60 con VRR y temporizador | 59,987 | 3299 | 0 | 3,819 ms | 22,741 ms | 0,81 ms |
| 60 fijo, V-Sync del juego apagado | 115,815 | 6369 | 231 | 8,437 ms | 16,713 ms | 39,42 ms |
| 120 fijo | 119,997 | 6600 | 0 | 0,039 ms | 0,122 ms | 31,41 ms |
| 60 fijo | 59,998 | 3300 | 0 | 0,043 ms | 0,200 ms | 64,42 ms |
| 30 fijo, primera pasada | 29,890 | 1644 | 0 | 0,223 ms | 24,991 ms | 132,73 ms |
| 30 fijo, repetición | 29,999 | 1650 | 0 | 0,084 ms | 0,173 ms | 131,03 ms |
| 30 fijo, cola reducida | 29,836 | 1640 | 0 | 0,159 ms | 33,339 ms | 97,13 ms |

Se usaron los segundos [15, 70) de PresentMon. La mediana de `msUntilDisplayed` mide la espera desde Present hasta la visualización estimada. La latencia total desde la entrada del jugador requiere otra medición. El error se calcula sobre cada `msBetweenDisplayChange` positivo sin descarte y respecto de 1000/FPS. El p99 puede esconder un tirón. En la primera prueba de 30 FPS hubo 16 intervalos con más de 1 ms de error.

### Verificación independiente por pantalla

El overlay se mantuvo abierto durante el tramo medido con V-Sync del juego activado. La captura de NVAPI registra la salida completa de vídeo. Se usaron los segundos [5, 60) de los archivos de pantalla que comenzaron unos 10 s después de PresentMon. Son ventanas de 55 s con relojes independientes. No hay correspondencia garantizada cuadro a cuadro. Las cinco consultas puntuales a NVAPI durante cada prueba indicaron VRR inactivo.

| FPS | Refrescos esperados | Intervalos con el recuento esperado | Mínimo | Máximo | Error p99 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 120 | 1 | 6600 / 6600 | 8,2379 ms | 8,4291 ms | 0,0023 ms |
| 60 | 2 | 3300 / 3300 | 16,5375 ms | 16,7967 ms | 0,0044 ms |
| 30 | 4 | 1628 / 1644 | 33,2953 ms | 58,3343 ms | 0,0397 ms |
| 30 repetición | 4 | 1650 / 1650 | 33,2108 ms | 33,4576 ms | 0,0059 ms |
| 30 cola reducida | 4 | 1625 / 1641 | 33,3153 ms | 66,6681 ms | 0,0199 ms |

La última pasada usó temporalmente `PRERENDERLIMIT=1` en el perfil del juego. Para esa prueba se abrió el overlay antes del juego y se analizaron los segundos [15, 70) de ambas capturas. Hay un intervalo más en el registro de pantalla. Windows informó que el overlay seguía visible en todos los sondeos. La espera mediana disminuyó, pero los errores de cadencia y el peor intervalo observado desaconsejan imponer el cambio de cola. La aplicación distribuida deja ese ajuste intacto.

No faltaron muestras en esas ventanas de 55 segundos. Fuera de ellas hubo discontinuidades y cambios de cadencia. El primer registro de cada archivo carece de intervalo anterior. El recuento de refrescos fue constante en tres ventanas, pero las marcas de tiempo variaron en todas. El controlador y PresentMon no son instrumentos ópticos. No se midieron los instantes de emisión de luz de la pantalla.

![Captura del overlay durante la segunda corrida de 30 FPS](panel30.png)

En esta captura histórica el error máximo se calculaba sobre los últimos 180 intervalos. La versión actual conserva el pico desde el inicio del seguimiento o el cambio de límite. Incluye el arranque del juego si ya se estaba midiendo. El contador de ventanas visibles de Windows no prueba que un juego exclusivo permita verlas por encima de su imagen.

![Overlay de la corrida con cola reducida, con el pico acumulado desde el arranque](panel-queue.png)

### Reproducción del análisis

Con los archivos crudos extraídos en una carpeta, desde el repositorio se pueden ejecutar los siguientes comandos.

```powershell
.\Tests\Compare-Sync.ps1 -Directory .\mediciones
.\Tests\Analyze-Panel.ps1 .\mediciones\sync2-panel-verified.csv 2 120 5 60
.\out\tests\Tests.exe session .\mediciones\repeat-60.csv 60 15 70
.\out\tests\Tests.exe session .\mediciones\sync2game.csv 60 15 70
```
