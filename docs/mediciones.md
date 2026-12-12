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

Se probaron los estados internos protegido, desconocido y autorizado con datos de prueba. No se ejecutaron juegos protegidos. Se probó el lector de CSV de PresentMon con entradas controladas. La captura externa no se pudo verificar en esta sesión de Windows. Se validaron el cambio de objetivo, el rechazo de 0 en la prueba, el alfiler y la transición al perfil externo mediante WPF. [Captura del modo externo](profile.png).
