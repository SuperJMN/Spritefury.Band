# Poner un pack

Un pack contiene los combatientes, las técnicas, los dibujos, las animaciones y la Torre. El público es **Suppa Creatures**: [descarga `suppa-creatures.fury`](https://github.com/SuperJMN/Spritefury.Packs/releases/latest/download/suppa-creatures.fury). También sirve cualquier otro pack de Spritefury.

El pack va en dos sitios:

| Dónde | Qué usa | Cómo se cambia |
|---|---|---|
| Móvil | Reglas, textos, equipos, Torre y animaciones | En **Spritefury Band**, con **Elegir pack** |
| Pulsera | Dibujos de los combatientes, fondos y efectos | Compilando e instalando otra vez la app de la pulsera |

Los dibujos van dentro de la app de la pulsera porque enviarlos por Bluetooth durante el combate sería demasiado lento. Por eso, **elegir otro pack en el móvil no cambia los dibujos de la pulsera**.

## Cambiar de pack

1. Compila la app de la pulsera con el pack nuevo:

   ```bash
   scripts/pulsera mi-pack.fury
   ```

2. Instala `artifacts/Spritefury-Band.rpk` desde SuppaBand, como en el [paso 5 de la instalación](INSTALAR.md#5-app-de-la-pulsera).
3. En el móvil, abre **Spritefury Band**, toca **Elegir pack** y selecciona el mismo archivo.

La app del móvil guarda un solo pack: el nuevo sustituye al anterior. Las partidas de la Torre se conservan por pack y vuelven a aparecer si lo eliges de nuevo.

## Varios packs a la vez

`scripts/pulsera` acepta varios archivos `.fury` o carpetas. Así, la pulsera lleva los dibujos de todos y puedes cambiar entre ellos solo desde el móvil:

```bash
scripts/pulsera suppa-creatures.fury mi-pack.fury
```

Cuantos más dibujos, más tarda la instalación. SuppaBand admite archivos de hasta 32 MB. Si dos packs usan el mismo identificador para un dibujo, vale el último.

## Preparar un pack para la pulsera

Los dibujos se toman de los recursos que declara `pack.json`:

- **Combatientes:** el retrato (`portraitAssetId`) y los recursos con el mismo nombre terminados en `-front`, `-back` e `-icon`. Si existen `-front-anim-sheet` o `-front-anim`, y lo mismo con `-back`, se usan los animados.
- **Fondos:** los recursos de tipo `background`.
- **Efectos:** las imágenes que nombran las animaciones y los estados.

Sin imagen de frente o de espalda, el combatiente se puede jugar, pero no se ve. Al compilar aparece «Sin dibujo» con su nombre.

Las animaciones también son las del pack. El móvil las simplifica:

- Donde el pack usa `featureGate`, se toma su alternativa para `GpuEffects`, `ExpensiveEffects`, `Audio` y `Music`.
- No se dibujan los giros, los cambios de tamaño ni los sombreadores sin alternativa.
- De cada ráfaga se ven como mucho cuatro partículas a la vez.

Si una técnica queda pobre, añade al pack una alternativa mejor con `featureGate`. La [documentación de Spritefury](https://github.com/SuperJMN/Spritefury) explica cómo se crean y empaquetan los packs.

## Compartir

`Spritefury-Band.rpk` contiene los dibujos del pack. Compártelo solo si la licencia del pack lo permite. Git ignora los archivos `.rpk`, `.apk` y `.fury` de este repositorio.
