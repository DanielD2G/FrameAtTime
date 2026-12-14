# Frame At Time · Validación del inyector

**Implementado para Direct3D 11 y 12 en Windows x64.** Las pruebas `inject` e `inject12` usan la escena propia sin integración y comprueban los cambios de límite y la recuperación al detenerlo.

En una sesión de **Dragon Sword: Awakening**, una captura externa registró 780 intervalos en 26 segundos con el límite en 30 FPS. La media en pantalla fue 30,0002 FPS y no hubo descartes. El error absoluto p99 fue de 0,065 ms entre llamadas a Present y de 2,305 ms entre cambios en pantalla. El proceso ya tenía cargada una DLL de pruebas. Falta repetir desde un arranque limpio con la versión instalada.

## Punto de partida

La primera versión necesitaba que el motor cargara voluntariamente `FrameAtTime.Pacer.dll`. Ahora la aplicación puede iniciar la sesión en juegos compatibles al pulsar **Aplicar**.

Hay dos resultados distintos que demostrar. El primero es que el juego seleccionado pueda usar el componente de Frame At Time sin preparación manual. El segundo es que ese componente controle efectivamente el ritmo del juego. **Que la DLL esté cargada no demuestra que el límite funcione.**

## Qué debe poder hacer el usuario

- [ ] Elegir un juego offline sin anticheat que ya esté abierto, escribir 60 y pulsar **Aplicar**. Todo debe funcionar con la instalación normal de Frame At Time, sin ReShade, archivos en la carpeta del juego ni reinicios.
- [ ] Usar únicamente la DLL de Frame At Time incluida con la aplicación. Queda fuera de alcance cargar DLL arbitrarias.
- [ ] Cambiar los FPS durante la partida. El cambio debe afectar solo al juego elegido, incluso con otra aplicación 3D abierta.
- [ ] Ver que **Aplicar** cambia a **Detener** y que el indicador se pone verde cuando el juego confirma el límite. El HUD debe mostrar por separado el objetivo y los FPS medidos, incluso si el equipo rinde por debajo del objetivo.
- [ ] Poder detener el límite, volver a activarlo y cerrar Frame At Time por completo sin interrumpir el juego. Minimizar a la bandeja debe conservar la sesión.
- [ ] Si la sesión es incompatible, está protegida o pierde la conexión, ver el motivo y poder seguir jugando sin un límite residual.

## Prueba de aceptación en Dragon Sword

En la revisión local se encontró `FrameRateLimit=90.000000` en los ajustes del juego. Los 87,46 FPS medidos anteriormente podrían estar condicionados por ese tope. No usarlos como referencia de rendimiento libre.

Elegí una escena jugable que supere los 60 FPS de forma sostenida. Anotá los límites del juego y del controlador, la frecuencia de pantalla y el estado de V-Sync. Mantené la misma escena, el HUD visible y el mismo proceso durante toda la prueba.

| Acción | Resultado que debe observarse en el juego |
| --- | --- |
| Empezar con Frame At Time desactivado | Registrar el rendimiento inicial de la escena |
| Aplicar 60 FPS | Intervalos cercanos a 16,67 ms |
| Cambiar a 30 FPS | Intervalos cercanos a 33,33 ms |
| Cambiar a 40 FPS | Intervalos cercanos a 25,00 ms |
| Pulsar **Detener** | Recuperar el rendimiento inicial sin reiniciar |
| Repetir el límite y salir desde la bandeja | Recuperar el rendimiento y seguir jugando |

Medí el proceso del juego con una herramienta independiente del HUD. Como prueba inicial, usá 30 segundos por tramo y registrá también cuánto tardó cada cambio. Calculá el error absoluto de cada intervalo como `|intervalo medido en ms − 1000 / FPS objetivo|`. Anotá su percentil 99, el peor error y los cuadros descartados. Separá los tiempos de presentación del juego de los tiempos en pantalla.

**Validación parcial.** Queda demostrar la secuencia completa en el juego comercial, incluida la recuperación al salir. Un promedio de 60 FPS puede ocultar cuadros irregulares.
