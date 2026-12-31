# Cómo funciona

| Pieza | Dónde | Qué hace |
|---|---|---|
| Juego | `external/Spritefury` | Motor, packs, rival y Torre. Es un submódulo |
| Pantallas | `src/Spritefury.Band` | Convierte el juego en listas, búsquedas y combates |
| App del móvil | `src/Spritefury.Band.Android` | Instala un pack y atiende a la pulsera a través de SuppaBand |
| App de la pulsera | `band/src` | Dibuja las pantallas y devuelve la posición tocada |
| Dibujos | `src/Spritefury.Band/BandDrawings.cs` | Adapta los dibujos del pack a la pulsera y se los envía |
| Almacén | `band/src/common/almacen.js` | Pide los dibujos que faltan y los guarda en la pulsera |

La pulsera no conoce las reglas. Solo sabe qué pantalla dibujar y qué posición se ha tocado.

## Mensajes

La pulsera pide `{id, r, a}`: elegir la posición `a` de la pantalla `r`. `a = -1` es volver, y `r = -1` pide la pantalla actual. Cada respuesta es `{id, n, k, d}`, el trozo `n` de `k`. Los demás se piden con `{id, n}`. Repetir un `id` repite la respuesta sin volver a jugarla. El móvil también puede contestar `{id, espera}` mientras carga el juego o `{id, error}`.

SuppaBand solo transporta esos mensajes. Enlaza el servicio `GameService` de la app del móvil, que comprueba que las dos lleven la misma firma.

## Dibujos

La app de la pulsera no lleva dibujos. Pide cada uno la primera vez que lo necesita y lo guarda en su memoria, donde sigue al cerrar la app o actualizarla. El formato está descrito en `BandDrawings.cs`.

- **Orden:** primero, una pose de cada combatiente, el fondo y los efectos del turno. Después, el resto de las poses. Por último, lo que probablemente hará falta: efectos de las técnicas y combatientes en la reserva.
- **Espera:** un combate o un turno espera a sus dibujos 3 segundos como mucho. Lo que no haya llegado aparece en cuanto llega. Un combatiente está quieto hasta que tiene todas sus poses.
- **Ritmo:** en combate, los mensajes se piden de uno en uno, porque convertir muchos seguidos frena la animación. En los menús se piden de cuatro en cuatro, y mientras se espera, de doce en doce. Un toque siempre pasa delante.
- **Packs:** cada pantalla lleva la huella de los dibujos del pack. La pulsera guarda los de cada huella por separado.
- **Espacio:** al pasar de 7,5 MB, la pulsera borra todos los dibujos guardados y vuelve a pedir los que necesite.

## Coreografías

`BandChoreography` traduce cada animación del pack a trazos: mover, desvanecer, sacudir, iluminar o lanzar una partícula. Declara lo que la pulsera sabe hacer, y donde el pack usa `featureGate` toma la alternativa. `band/src/common/escena.js` los reproduce sin saber de qué técnica se trata. El formato de los trazos está descrito en `BandChoreography.cs`.

## Combatientes

Cada combatiente reproduce el bucle entero de su pack. El móvil envía una sola vez cada pose, con 64 colores, y cuánto dura. La pulsera cambia la imagen con su propio reloj. No se usa `image-animator`: en la Band 11, los combatientes se quedaban quietos con él.

## Búsqueda

El móvil envía todos los nombres (`BandSearch`) y la pulsera los filtra sola, para responder a cada letra sin esperar.

## Pruebas

```bash
dotnet test Spritefury.Band.slnx
npm test
```

`scripts/pulsera` arranca además la página ya compilada, le da dibujos inventados y juega un turno.

## Actualizar Spritefury

```bash
git -C external/Spritefury fetch origin master
git -C external/Spritefury checkout origin/master
git submodule update --init --recursive external/Spritefury
```

Pasa las pruebas y guarda la nueva referencia del submódulo en un commit.
