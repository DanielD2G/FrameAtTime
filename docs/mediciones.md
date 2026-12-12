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

Las cuatro capturas de juego anteriores son anteriores a la incorporación del overlay. El intento adicional de registrar Assetto Corsa en vivo con el auxiliar de Frame At Time no recibió confirmación UAC antes de expirar. No hay una medición del impacto del overlay en ese juego. Se verificaron su visibilidad en WPF, el registro del atajo, el controlador del mensaje de Windows, la actualización con la prueba local y la reproducción del CSV de Assetto Corsa mientras la ventana se ocultaba y reaparecía. No se simuló la pulsación física del teclado.

![Reproducción de tiempos del juego](overlay-replay.png)

En la prueba de reproyección propia se registraron 181 actualizaciones de orientación en 3 s a 60 FPS con un máximo de 0,021406 radianes. Es una medición de la corrección enviada al shader. No se ha medido una reducción de latencia de entrada ni se integró NVIDIA Reflex 2.
