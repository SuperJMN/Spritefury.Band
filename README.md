# Spritefury.Band

Juega a [Spritefury](https://github.com/SuperJMN/Spritefury) en una Xiaomi Smart Band 11. El móvil ejecuta el juego y guarda las partidas. La pulsera muestra los combates y recoge los toques.

- Batalla rápida de 3 contra 3, o de 6 contra 6 si el pack tiene al menos doce combatientes. Con tu equipo o al azar.
- Torre de Batalla, con tienda, fichajes, entrenamientos y partidas guardadas.
- Catálogo de combatientes y búsqueda por nombre, con un teclado que se arrastra con el dedo.
- Las reglas, los dibujos y las animaciones salen del pack que elijas.

Está hecho para la pantalla de la Band 11, de 212 × 520 píxeles, y solo se ha probado en ella.

## Qué necesitas

- Una Xiaomi Smart Band 11 y un móvil con Android 8 o posterior y procesador de 64 bits.
- **SuppaBand** en el móvil, conectada a la pulsera por Bluetooth directo. Lleva los mensajes entre el móvil y la pulsera e instala la app en ella. Todavía no es pública.
- Un pack de Spritefury. El público es **Suppa Creatures**, con ocho criaturas originales: [descarga `suppa-creatures.fury`](https://github.com/SuperJMN/Spritefury.Packs/releases/latest/download/suppa-creatures.fury) o mira [su repositorio](https://github.com/SuperJMN/Spritefury.Packs).

No hay apps ya compiladas para descargar. Las tres apps deben llevar la misma firma, y la de la pulsera se compila con los dibujos de tu pack.

## Empezar

1. [Compila e instala las dos apps](docs/INSTALAR.md).
2. [Pon un pack](docs/PACKS.md) en el móvil y en la pulsera.
3. Abre Spritefury en la pulsera.

Para saber cómo está hecho o cambiar algo, lee [Cómo funciona](docs/COMO-FUNCIONA.md).

## Limitaciones

- No tiene sonido.
- La pulsera necesita tener el móvil cerca y conectado.
- Las animaciones son una versión sencilla de las del pack.
- Si Android cierra la app del móvil a mitad de un combate, ese combate se pierde. La partida de la Torre se conserva como estaba al empezarlo.

## Licencia

El código usa la [licencia MIT](LICENSE). Cada pack tiene la suya. La app compilada para la pulsera contiene los dibujos del pack: compártela solo si su licencia lo permite.

Este proyecto no tiene relación con Xiaomi.
