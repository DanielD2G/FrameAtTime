# Cómo decide Auto

El objetivo es sostener un ritmo regular hasta el máximo elegido. Por ejemplo, con un máximo de 90 FPS cada cuadro dispone de 11,11 ms. Si cuatro cuadros tardan 8 ms cada uno y el quinto tarda 14 ms, el promedio da 9,2 ms. Parece suficiente, pero uno de cada cinco cuadros llega tarde. Auto elige 71 FPS, que dejan 14,08 ms por cuadro. El costo de ganar regularidad en esta escena es una tasa menor.

## Qué mide

[PresentLimiter.hpp](../Native/PresentLimiter.hpp) mide el trabajo entre llamadas a `Present`, incluida la duración de la llamada anterior y descontada la espera del limitador. Para cada cuadro guarda juntos el intervalo completo y el trabajo. Al cambiar de límite, el reloj toma la última presentación como referencia para evitar un cuadro demasiado corto.

La estimación puede incluir esperas del motor, V-Sync o un límite del controlador. [PresentMon distingue las llamadas a Present, el tiempo de GPU y el tiempo en pantalla](https://github.com/GameTechDev/PresentMon/blob/main/README-CaptureApplication.md#metric-and-csv-column-definitions). Auto controla las llamadas del juego. No puede garantizar cuándo se verá cada cuadro ni eliminar el costo de cargar recursos.

## Qué cambia el límite

[AutoRate.hpp](../Native/AutoRate.hpp) evalúa ventanas consecutivas de al menos 500 ms y ocho cuadros. Usa un arreglo fijo de hasta 512 tiempos. Una pausa superior a 500 ms descarta la observación parcial y las confirmaciones pendientes, conservando el límite actual.

1. **Estimar el ritmo sostenible.** Ordena los tiempos de trabajo. Excluye del cálculo los valores superiores al doble de la mediana cuando son menos del 12,5 %, y los mayores de 50 ms cuando son menos del 25 %. Estos últimos superan incluso el tiempo disponible a 20 FPS. Calcula el [percentil 95](https://www.itl.nist.gov/div898/handbook/prc/section2/prc262.htm) por rango, dejando fuera al menos el peor cuadro. Divide 1000 por ese tiempo en milisegundos y redondea a FPS enteros entre 20 y el máximo efectivo. El filtro solo interviene en la decisión.
2. **Bajar.** Una bajada normal requiere dos ventanas consecutivas. Se elige la estimación más alta de ambas para evitar una caída excesiva por una sola muestra. Se toleran diferencias de aproximadamente el 2 % salvo si se llega al piso o más de la mitad de los cuadros llega tarde. Un cuadro cuenta como tarde si supera su tiempo disponible en más del 2 %.
3. **Reaccionar a una sobrecarga.** Si al menos tres de cada cuatro cuadros exceden en más del 25 % el tiempo disponible, basta una ventana. La respuesta puede tardar más si el cambio ocurre a mitad de ventana.
4. **Recuperar.** Se necesitan cuatro ventanas seguidas con un máximo del 8 % de cuadros tardíos en cada una. La mejora mínima es del 5 % y al menos 2 FPS, salvo para volver al máximo. Si la capacidad cae más del 5 % de una ventana a la siguiente, la confirmación vuelve a empezar. Se toma la segunda estimación más baja o el promedio de las dos centrales si difieren en hasta 1 FPS.
5. **Evitar oscilaciones.** Si se revierte una subida en las seis ventanas siguientes, Auto suspende las subidas durante doce ventanas. Puede seguir bajando. Una vez terminado ese período, la recuperación necesita nuevamente cuatro ventanas favorables.

El historial registra las decisiones de Auto y permite consultar mediciones guardadas con versiones anteriores. La rutina de sugerencias para muestras sin límite usa el mismo controlador cuando recibe intervalos individuales. Procesa en memoria hasta 120 segundos o 120 000 intervalos y requiere al menos dos segundos y 16 muestras válidas después de una pausa. Las sesiones guardadas conservan su estimación original. La integración opcional [RenderBudget](../Native/AutoPacer.hpp) conserva su reserva del 5 % para motores que proporcionan sus propios tiempos.

## Elección del método

El promedio puede esconder retrasos periódicos. El p99 sin filtro puede equivaler al peor cuadro de una ventana corta. El p95 filtrado permite responder a cuadros lentos que se repiten y tolerar un pico aislado. El diseño toma como referencias el [uso de cuadros tardíos en Swappy](https://android.googlesource.com/platform/frameworks/opt/gamesdk/+/refs/heads/main/games-frame-pacing/common/SwappyCommon.cpp) y la [respuesta rápida de Unreal Engine ante una sobrecarga](https://dev.epicgames.com/documentation/en-us/unreal-engine/dynamic-resolution-in-unreal-engine#over-budget-panic). Los umbrales se eligieron para Frame At Time y pueden requerir ajuste según el motor.

### Comparación con la versión anterior

Se simuló cada cuadro con un intervalo igual al mayor entre el trabajo y el período del límite vigente. La referencia fue el controlador de `5d4af56`. Los porcentajes cuentan trabajos que excedieron el presupuesto de su propio límite en más del 2 %, omitiendo los primeros dos segundos. Los cambios de límite se cuentan desde el inicio.

| Carga simulada | Cuadros tardíos antes | Cuadros tardíos ahora | Cambios antes → ahora |
| --- | ---: | ---: | ---: |
| Máximo de 90 FPS, cuatro cuadros de 8 ms y uno de 14 ms, durante 16 s | 20 % | 0 % | 0 → 1 |
| Máximo de 120 FPS, 8 ms con una pausa de 180 ms cada 85 cuadros, durante 16 s | 1,2 % | 1,2 % | 2 → 0 |
| Máximo de 120 FPS, alternancia entre 15 ms y 8 ms cada 3 s, durante 40 s | 10,6 % | 4,9 % | 5 → 7 |

El primer caso reduce los retrasos al bajar de 90 a 71 FPS. En el segundo, la pausa sigue presente y el límite se mantiene. El tercero muestra el costo de reaccionar más rápido cuando la carga cambia seguido. Los resultados dependen de la carga y no representan cuadros descartados por la pantalla.

## Cómo reproducir las pruebas

```powershell
.\build.cmd
.\out\tests\Tests.exe auto
.\out\tests\Tests.exe auto12
```

La compilación ejecuta [pruebas deterministas](../Tests/Cadence.cpp) de carga, picos, pausas, recuperación y cadencia, además de las [pruebas del historial](../Tests/HistoryTest.cs). Las pruebas gráficas necesitan un escritorio de al menos 90 Hz. Comprueban 90 → 80 → 90, Fijo a 30 y el regreso a Auto en Direct3D 11 y 12.

La última escena usa la entrada `125 70` de `--source` o `--source12`. Simula cuatro cuadros de 8 ms y uno de 14,29 ms. El objetivo esperado es 70 FPS. La prueba mide los 100 últimos intervalos en el propio proceso de la escena y exige una media entre 14 y 14,6 ms y un error absoluto p95 inferior a 0,5 ms respecto de 1000/70 ms. Es una carga controlada y no mide la latencia física del monitor.

En la prueba local del 14 de diciembre de 2026 con una GeForce RTX 5080 se obtuvieron estos valores en la escena irregular. Las cifras corresponden a una pasada de cada API.

| API | Límite elegido | Intervalo medio | Error absoluto p95 |
| --- | ---: | ---: | ---: |
| Direct3D 11 | 70 FPS | 14,286 ms | 0,002 ms |
| Direct3D 12 | 70 FPS | 14,286 ms | 0,001 ms |
