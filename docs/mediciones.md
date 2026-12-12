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

## Salida independiente en ventana

La prueba usa una copia de la ventana de Assetto Corsa mediante Windows Graphics Capture. Una cadena DXGI independiente pide dos refrescos por imagen a 60 FPS en la pantalla de 120 Hz. El proceso de salida mantiene un máximo de un cuadro en cola y copia la captura más reciente disponible. El perfil NVIDIA del juego queda intacto. Se restauró su configuración original de OpenVR al terminar cada prueba. El overlay de pantalla estuvo abierto y Windows no lo reportó oculto en los sondeos. Una primera prueba sin foco no generó cuadros de salida. Se corrigió el orden de las ventanas antes de las siguientes mediciones.

### Comparación a 60 FPS

| V-Sync dentro del juego | Descartes de PresentMon | Intervalos NVAPI con dos refrescos | Rango de intervalos NVAPI | Huecos DXGI |
| --- | ---: | ---: | ---: | ---: |
| Apagado | 617 / 2377 | 701 / 2144 | 8,3000 a 41,6674 ms | 2139 / 2399 |
| Encendido | 0 / 2359 | 2400 / 2400 | 16,6317 a 16,7024 ms | 0 / 2399 |

Se tomaron los segundos [15, 55) de pantalla y PresentMon, y [5, 45) desde el inicio de la salida. Los relojes tienen distintos puntos de partida. El modo de presentación también cambió de Composed Flip a Hardware Composed Independent Flip. PresentMon rastreó la copia, no el ejecutable original. La espera mediana desde Present de la copia hasta la visualización estimada fue de 16,45 ms con V-Sync activado. Esta métrica excluye la espera previa al recoger el cuadro del juego.

Con V-Sync activado se registraron 2400 capturas con marcas nuevas y 2399 pares consecutivos de identificadores de presentación. Los 2399 pares avanzaron dos refrescos. Las diferencias de SyncQPCTime oscilaron entre 16,6663 y 16,6683 ms. Hubo un paso de la fuente de un refresco y otro de tres. PresentMon señaló cinco saltos superiores a 1 ms y registró menos eventos que los otros dos canales. Su mayor error fue de 316,67 ms. Los otros canales no corroboraron esas pausas. Se conservan las tres trazas, sin rellenar huecos ni asumir la causa de la discrepancia.

Las siguientes pruebas usan una espera de hasta 2 ms si al despertar sólo hay una captura intermedia. La aplicación no interpola contenido. Los indicadores de reutilización y de paso de la fuente se basan en marcas de captura. No certifican que el juego haya cambiado todos los píxeles.

### Cambio de 60 a 30 FPS sin reiniciar el juego

La prueba Direct3D propia validó el cambio desde el botón Apply. En el juego se envió el mismo cambio al proceso de salida por su entrada estándar a los 25 s. Se midieron [15, 30) y [40, 55) en la pantalla y en PresentMon, y [5, 20) y [30, 45) en la salida. Se guardaron las pasadas completas, incluido el arranque. Este [CSV](window.csv) reúne las pruebas comerciales con datos de salida, incluida la comprobación adicional con reloj absoluto.

| Método | Pasos de origen irregulares a 60 | A 30 | Intervalos de pantalla correctos a 60 | A 30 |
| --- | ---: | ---: | ---: | ---: |
| Última captura recibida (`change`) | 3 / 899 | 229 / 449 | 900 / 900 | 450 / 450 |
| Elección por marca de tiempo (`aligned`) | 0 / 899 | 0 / 449 | 900 / 900 | 450 / 450 |
| Elección por marca y transición (`transition`) | 2 / 899 | 0 / 449 | 900 / 900 | 450 / 450 |

El selector de la versión distribuida usa el último refresco sincronizado para calcular la marca de captura deseada. Deja un refresco de margen, unos 8,33 ms a 120 Hz. Puede conservar una captura futura para el siguiente cuadro. El grupo de ocho superficies de captura puede aumentar el consumo de memoria gráfica. En la prueba `aligned` también hubo dos pasos irregulares justo después del cambio y fuera de los tramos de la tabla.

La versión `transition` guarda el primer cuadro del cambio y distingue el intervalo solicitado del que sigue en tránsito. En la traza completa, los dos pasos de transición todavía avanzaron dos refrescos cada uno. Los siguientes 749 pasos avanzaron cuatro cada uno sin huecos de DXGI, capturas reutilizadas ni saltos enteros de refresco en las marcas de origen. En la fase anterior de 60 FPS hubo una reutilización en la primera fila, tres huecos de DXGI, un error de refresco y nueve pasos de origen irregulares entre filas. La prueba no garantiza que todas las máquinas tengan exactamente dos pasos en tránsito.

En los 15 s comparables de 30 FPS de la última prueba, la lectura de pantalla estuvo entre 33,3283 y 33,3400 ms. Las diferencias de DXGI estuvieron entre 33,3334 y 33,3356 ms. PresentMon registró 425 intervalos, cero descartes marcados y un error máximo de 400,02 ms. La lectura de pantalla registró 450 intervalos sin huecos en ese tramo, pero el seguimiento completo reportó 538 discontinuidades incluyendo el arranque y el cierre. La sección siguiente contrasta los saltos de PresentMon con los otros dos registros. Ninguna prueba demuestra variación cero en milisegundos o mide ópticamente la pantalla.

### Comprobación con reloj absoluto

En la pasada final (`qpc`) se añadió una reserva inicial de dos refrescos antes de mostrar la copia y una espera limitada para recoger una captura pendiente. La salida conserva el identificador de envío, su instante QPC y la marca de sincronización de DXGI. El benchmark volvió a pasar de 60 a 30 FPS con V-Sync del juego y con el overlay abierto. Se restauraron los dos archivos de configuración del juego. No hubo cambios en los perfiles del controlador.

| Comprobación en las mismas ventanas de 15 s | 60 FPS | 30 FPS |
| --- | ---: | ---: |
| Intervalos correctos según DXGI | 899 / 899 | 449 / 449 |
| Pasos irregulares de origen | 0 | 0 |
| Intervalos con el recuento esperado según NVAPI | 899 / 899 | 450 / 450 |
| Diferencia entre mínimo y máximo de DXGI | 0,0018 ms | 0,0021 ms |
| Mínimo y máximo de NVAPI | 16,6547–16,6795 ms | 33,3248–33,3436 ms |
| Error p99 de pantalla | 0,00423 ms | 0,00237 ms |
| Intervalos registrados por PresentMon | 898 | 447 |

**Prueba completa de salida.** Se analizaron 2234 pasos entre 2235 filas. Los primeros seis tuvieron alguna anomalía. Se encontraron cuatro pares incompletos de medición, un recuento de refrescos incorrecto y cinco pasos irregulares de la fuente. Estas categorías se pueden superponer. PresentMon marcó tres descartes en el arranque. El último fallo detectado ocurrió a los 0,1312064 s. El registro de pantalla incluye también los segundos previos y posteriores al proceso de salida. En toda esa captura hubo 525 discontinuidades, incluidas las registradas fuera del período de salida.

Los siguientes 2228 pasos consecutivos coincidieron con la cadencia solicitada, incluidos los dos intervalos pendientes durante el cambio. Se comprobó la secuencia de identificadores y refrescos de DXGI, el avance temporal de la fuente, el token y el recuento de refrescos en la pantalla. No hubo reutilizaciones en la traza. La diferencia entre los relojes emparejados fue como máximo 80,4 µs en esta secuencia. Hubo 33 duraciones distintas de DXGI para dos refrescos y 21 para cuatro. La medición descarta la hipótesis de tiempos idénticos en milisegundos.

**Eventos ausentes en PresentMon.** Se comparó `--qpc_time` con las llamadas a Present del proceso de salida. Las 2227 filas de PresentMon tuvieron correspondencia única con envíos registrados, con una diferencia máxima de 45,1 µs. Faltaron ocho filas en cinco tramos. Para cada hueco se cruzó el identificador de envío con la presentación que DXGI informó después y se buscó el cambio de imagen de NVAPI a menos de 250 µs. Se verificaron los 13 intervalos entre los extremos de los cinco huecos, sin pérdidas de secuencia ni cambios irregulares de refresco. Esto indica cobertura incompleta del CSV. No establece el motivo de la pérdida ni mide la emisión de luz. [Cruce por intervalo](qpc-gaps.csv).

En la pasada anterior (`transition`) sólo había tiempos relativos de llamada. Se alinearon las primeras llamadas y se comprobó el resto con un margen de 250 µs. Las 2207 filas de PresentMon se alinearon con 2236 registros de salida y faltaron 29. La aparente pausa de 433,35 ms coincide con 13 intervalos consecutivos de cuatro refrescos y 12 filas ausentes de PresentMon. Es una correspondencia temporal y tiene menos fuerza que la comprobación con identificadores de envío. [Resultados de alineación relativa](transition-gaps.csv).

### Cómo auditar los intervalos

En el ZIP de datos, los archivos `*-pm.csv` son de PresentMon, `*-panel.csv` de NVAPI y `*-output.csv` de la cadena DXGI de salida. El registro de salida distingue el intervalo entre llamadas a Present (`present_ms`) de las marcas de sincronización (`sync_qpc`). Se puede volver a medir la variación desde la carpeta extraída.

```powershell
.\Compare-Output.ps1 .
.\Analyze-Transition.ps1 transition-output.csv
.\Compare-Presents.ps1 transition -Relative -Verbose
.\Compare-Presents.ps1 qpc -Verbose
.\Verify-Cadence.ps1 qpc
.\Analyze-Output.ps1 sync-output.csv 60 120 5 45 10000000
.\Analyze-Panel.ps1 sync-panel.csv 2 120 15 55
.\Analyze.ps1 sync-pm.csv 60 15 55
```

El campo `ZeroVariation` exige al menos dos intervalos válidos con idéntica duración, sin pérdidas de medición, errores de refresco ni saltos o repeticiones de la fuente. Es un criterio más estricto que el color de la curva. En este equipo, QPC cuenta 10 millones de ticks por segundo. El período nominal de 60 FPS equivale a 166666,666… ticks. Los intervalos enteros del reloj no permiten representar esa duración exacta en cada muestra.

### Control del reloj y de la señal

La consulta de sólo lectura `FrameAtTime.Output.exe --signal` devolvió 120/1 Hz para el escritorio y la señal, 3840 × 2160 activos, 4400 × 2250 totales y 1.188.000.000 píxeles/s. El cociente del reloj de píxel y el tamaño total también da 120 Hz. Son los [parámetros de señal informados por Windows](https://learn.microsoft.com/windows/win32/api/wingdi/ns-wingdi-displayconfig_video_signal_info). La salida ahora usa la misma fracción de frecuencia que la interfaz y redondea una sola vez cada desplazamiento de varios refrescos. En un panel a 120000/1001 Hz, por ejemplo, el intervalo de dos refrescos se calcula como 16,6833 ms.

Como control se ejecutó la escena D3D11 propia con el overlay visible a 60 → 30 → 40 FPS (`clock-output.csv`). La última tasa representa exactamente 250.000 ticks por cuadro en este [reloj QPC](https://learn.microsoft.com/windows/win32/sysinfo/acquiring-high-resolution-time-stamps). Se contó cada par consecutivo, separando los dos pasos pendientes por cambio. Los cuatro pasos de transición tuvieron el número esperado de refrescos.

| Objetivo | Pares | Pares incompletos | Refrescos incorrectos | Pasos irregulares de fuente | Mínimo–máximo DXGI (ms) | Δ |
| --- | ---: | ---: | ---: | ---: | --- | ---: |
| 60 FPS desde el inicio | 237 | 4 | 1 | 5 | 8,3375–16,6705 | 8,333 ms |
| 30 FPS | 140 | 0 | 0 | 0 | 33,3334–33,3355 | 2,1 µs |
| 40 FPS | 334 | 0 | 0 | 0 | 24,9999–25,0020 | 2,1 µs |

Los 334 pares a 40 FPS duraron tres refrescos cada uno, con cero capturas reutilizadas. La diferencia de 21 ticks persiste incluso al eliminar el período fraccionario. [Present en modo flip](https://learn.microsoft.com/windows/win32/api/dxgi/nf-dxgi-idxgiswapchain-present) permite pedir un mínimo de refrescos por imagen. Los datos de DXGI por sí solos no permiten identificar cuánto de esa diferencia corresponde al panel y cuánto al registro de las marcas de tiempo. Para contrastar la salida luminosa haría falta una medición óptica independiente con resolución suficiente.

```powershell
.\Analyze-Transition.ps1 clock-output.csv
.\Analyze-Output.ps1 clock-output.csv 60 120 0 3.9999116 10000000
.\Analyze-Output.ps1 clock-output.csv 30 120 4.0165180 8.7166912 10000000
.\Analyze-Output.ps1 clock-output.csv 40 120 8.7499768 18 10000000
```

Se ensayó también iniciar la salida a un refresco por imagen durante los primeros diez envíos antes de pedir dos. En `priming-output.csv`, la primera transición a dos refrescos conservó un intervalo corto de un refresco. Hubo además 19 pasos irregulares de fuente en el tramo de dos refrescos. Se descartó la variante. El comando `.\Analyze-Transition.ps1 priming-output.csv` separa las fases por objetivo, transición y número esperado de refrescos.
