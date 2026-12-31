# Poner un pack

Un pack contiene los combatientes, las técnicas, los dibujos, las animaciones y la Torre. El público es **Suppa Creatures**: [descarga `suppa-creatures.fury`](https://github.com/SuperJMN/Spritefury.Packs/releases/latest/download/suppa-creatures.fury). También sirve cualquier otro pack de Spritefury.

## Cambiar de pack

En el móvil, abre **Spritefury Band**, toca **Elegir pack** y selecciona el archivo. No hay que tocar la app de la pulsera: el móvil le manda los dibujos cuando hacen falta.

La primera vez que aparece un combatiente, sale quieto unos segundos, hasta que llega toda su animación. Después queda guardado en la pulsera.

La app del móvil guarda un solo pack: el nuevo sustituye al anterior. Las partidas de la Torre se conservan por pack y vuelven a aparecer si lo eliges de nuevo.

## Preparar un pack para la pulsera

Los dibujos se toman de los recursos que declara `pack.json`:

- **Combatientes:** el retrato (`portraitAssetId`) y los recursos con el mismo nombre terminados en `-front`, `-back` e `-icon`. Si existen `-front-anim-sheet` o `-front-anim`, y lo mismo con `-back`, se usan los animados.
- **Fondos:** los recursos de tipo `background`.
- **Efectos:** las imágenes que nombran las animaciones y los estados.

Sin imagen de frente o de espalda, el combatiente se puede jugar, pero no se ve.

Las animaciones también son las del pack. El móvil las simplifica:

- Donde el pack usa `featureGate`, se toma su alternativa para `GpuEffects`, `ExpensiveEffects`, `Audio` y `Music`.
- No se dibujan los giros, los cambios de tamaño ni los sombreadores sin alternativa.
- De cada ráfaga se ven como mucho cuatro partículas a la vez.

Si una técnica queda pobre, añade al pack una alternativa mejor con `featureGate`. La [documentación de Spritefury](https://github.com/SuperJMN/Spritefury) explica cómo se crean y empaquetan los packs.

## Compartir

Las dos apps se compilan sin ningún pack. Los archivos `.fury` sí llevan sus dibujos: compártelos solo si su licencia lo permite. Git los ignora en este repositorio.
