"""Prepara los dibujos de un pack para la pulsera.

Uso: python3 dibujos.py CARPETA_COMMON CARPETA_DE_PACK…

El resultado contiene arte del pack: no se versiona ni se publica.
"""
import json
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageSequence

out, packs = Path(sys.argv[1]), [Path(x) for x in sys.argv[2:]]
# Las poses se reducen a esta cantidad de colores para que el envío a la pulsera no se alargue.
COLORES = 64
SCENE = (212, 286)
# Hueco para cada lado: delante el rival, detrás el jugador.
BOXES = {'front': (150, 110), 'back': (124, 112)}
# Tamaños de los efectos; la pulsera usa el más cercano al que pide la coreografía.
TALLAS = [16, 24, 40, 64, 88]
CUADROS_EFECTO = 8


def frames(path):
    """Fotogramas de una hoja con su JSON, de un GIF o de una imagen fija."""
    image = Image.open(path)
    sheet = path.with_suffix('.json')
    if not sheet.exists():
        return [f.convert('RGBA') for f in ImageSequence.Iterator(image)]
    a = json.loads(sheet.read_text())
    image = image.convert('RGBA')
    w, h, columns = a['frameWidth'], a['frameHeight'], a['columns']
    return [image.crop((i % columns * w, i // columns * h, i % columns * w + w, i // columns * h + h)) for i in range(a['frameCount'])]


def times(path, count):
    """Duración de cada fotograma, en milisegundos."""
    sheet = path.with_suffix('.json')
    if sheet.exists():
        a = json.loads(sheet.read_text())
        changed = a.get('durationOverrides') or {}
        return [changed.get(str(i), a.get('defaultDurationMs', 100)) for i in range(count)]
    return [f.info.get('duration') or 100 for f in ImageSequence.Iterator(Image.open(path))]


def poses(all_frames, durations):
    """Dibujos distintos y el bucle entero como pares seguidos de pose y milisegundos."""
    distinct, sequence = {}, []
    for frame, ms in zip(all_frames, durations):
        number = distinct.setdefault(frame.tobytes(), (len(distinct), frame))[0]
        if sequence and sequence[-2] == number:
            sequence[-1] += ms
        else:
            sequence += [number, ms]
    return [x[1] for x in distinct.values()], sequence


def fewer_colours(image):
    return image.quantize(COLORES, method=Image.Quantize.FASTOCTREE, dither=Image.Dither.NONE)


def enlarge(image, factor):
    size = (round(image.width * factor), round(image.height * factor))
    if factor == int(factor):
        return image.resize(size, Image.NEAREST)
    return image.resize((image.width * 4, image.height * 4), Image.NEAREST).resize(size, Image.BOX)


def save(image, name):
    image.save(out / name, optimize=True)


def fit(image, box):
    image = image.crop(image.getbbox())
    k = min(box / image.width, box / image.height)
    k = int(k) if k >= 2 else k
    image = image.resize((max(1, round(image.width * k)), max(1, round(image.height * k))), Image.NEAREST if k == int(k) else Image.LANCZOS)
    result = Image.new('RGBA', (box, box))
    result.paste(image, ((box - image.width) // 2, (box - image.height) // 2))
    return result


# Todo sale de lo que declaran los packs: recursos por su id y, si dos coinciden, el último.
assets, combatants, animations = {}, {}, []
for manifest in sorted(m for pack in packs for m in pack.rglob('pack.json')):
    definition = json.loads(manifest.read_text())
    presentation = definition.get('presentation') or {}
    for asset in presentation.get('assets') or []:
        path = (manifest.parent / asset.get('path', '')).resolve()
        if path.is_file():
            assets[asset['id']] = (asset['kind'], path)
    for combatant in (definition.get('ruleset') or {}).get('combatants') or []:
        if combatant.get('portraitAssetId'):
            combatants[combatant['id']] = combatant['portraitAssetId']
    animations += [presentation.get('animations'), presentation.get('visualAttachments')]

sprites = {}
for name, portrait in sorted(combatants.items()):
    root = portrait.removesuffix('-front').removesuffix('-back')
    options = {side: [f'{root}-{side}-anim-sheet', f'{root}-{side}-anim', f'{root}-{side}', portrait] for side in BOXES}
    found = {side: next((assets[x][1] for x in ids if x in assets), None) for side, ids in options.items()}
    if not all(found.values()):
        print(f'Sin dibujo: {name}')
        continue
    number = len(sprites)
    entry, sequences = [number], []
    for side, (width, height) in BOXES.items():
        every = frames(found[side])
        chosen, sequence = poses(every, times(found[side], len(every)))
        sequences.append(sequence)
        boxes = [f.getbbox() for f in chosen if f.getbbox()]
        area = (min(b[0] for b in boxes), min(b[1] for b in boxes), max(b[2] for b in boxes), max(b[3] for b in boxes))
        w, h = area[2] - area[0], area[3] - area[1]
        factor = next((k for k in (2, 1.75, 1.5, 1.25, 1) if w * k <= width and h * k <= height), min(width / w, height / h))
        for i, frame in enumerate(chosen):
            image = fewer_colours(enlarge(frame.crop(area), factor))
            save(image, f'{side[0]}{number}-{i}.png')
        entry += image.size
    if f'{root}-icon' in assets:
        save(fit(Image.open(assets[f'{root}-icon'][1]).convert('RGBA'), 48), f'i{number}.png')
    # [número, ancho y alto de frente, ancho y alto de espaldas, bucle de frente, bucle de espaldas]
    sprites[name] = entry + sequences

backgrounds = {}
for name, (kind, path) in assets.items():
    if kind != 'background':
        continue
    image = Image.open(path).convert('RGB')
    w, h = SCENE[0] // 2, SCENE[1] // 2
    scaled = image.resize((max(w, round(image.width * h / image.height)), h), Image.LANCZOS)
    left = (scaled.width - w) // 2
    image = scaled.crop((left, 0, left + w, h))
    for y in range(h):
        shade = .75 * min(1, (h - y) / 24)
        for x in range(w):
            image.putpixel((x, y), tuple(int(v * shade) for v in image.getpixel((x, y))))
    backgrounds[name] = len(backgrounds)
    save(image.resize(SCENE, Image.NEAREST), f'b{backgrounds[name]}.png')

# Efectos: las imágenes que nombran las coreografías y los estados. Las que cubren la escena llevan además su ancho.
used = {}


def collect(node):
    if isinstance(node, list):
        for x in node:
            collect(x)
    elif isinstance(node, dict):
        for key, value in node.items():
            if key in ('spriteKey', 'firstSpriteKey', 'secondSpriteKey') or key.endswith('ssetId') and 'hader' not in key:
                if isinstance(value, str) and value in assets and assets[value][0] in ('sprite', 'animatedSprite', 'spriteSheetAnimation', 'icon'):
                    whole = node.get('kind') in ('showSpriteFrame', 'playSpriteAnimation', 'showTokenOverlay') and node.get('target') in ('field', 'scene')
                    used[value] = used.get(value, False) or whole
            collect(value)


collect(animations)
effects = {}
for number, (name, whole) in enumerate(used.items()):
    chosen = frames(assets[name][1])
    count = min(len(chosen), CUADROS_EFECTO)
    chosen = [chosen[i * len(chosen) // count] for i in range(count)]
    boxes = [f.getbbox() for f in chosen if f.getbbox()]
    area = (min(b[0] for b in boxes), min(b[1] for b in boxes), max(b[2] for b in boxes), max(b[3] for b in boxes))
    for i, frame in enumerate(chosen):
        frame = frame.crop(area)
        for size in [212] if whole else TALLAS:
            image = frame.copy()
            k = size / max(image.size)
            image = image.resize((max(1, round(image.width * k)), max(1, round(image.height * k))), Image.LANCZOS)
            result = Image.new('RGBA', (size, size))
            result.paste(image, ((size - image.width) // 2, (size - image.height) // 2))
            save(result, f'x{number}-{size}-{i}.png')
    effects[name] = [number, count, int(whole)]

(out / 'dibujos.js').write_text(
    '// Generado por dibujos.py\n'
    f'export const SPRITES = {json.dumps(sprites, separators=(",", ":"))}\n'
    f'export const FONDOS = {json.dumps(backgrounds, separators=(",", ":"))}\n'
    f'export const EFECTOS = {json.dumps(effects, separators=(",", ":"))}\n'
    f'export const TALLAS = {json.dumps(TALLAS)}\n')

logo = Image.new('RGBA', (96, 96))
draw = ImageDraw.Draw(logo)
draw.ellipse((0, 0, 95, 95), fill='#2a1f5c')
draw.polygon([(56, 10), (24, 54), (45, 54), (38, 86), (72, 40), (51, 40)], fill='#ffcf33')
save(logo, 'logo.png')
print(f'{len(sprites)} combatientes, {len(backgrounds)} fondos, {len(effects)} efectos, {sum(f.stat().st_size for f in out.glob("*.png")) // 1024} KB')
