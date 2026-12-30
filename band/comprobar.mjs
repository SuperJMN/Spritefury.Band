// Arranca la página ya compilada, sin el reloj: carga sus módulos, evalúa toda la plantilla y pide la primera pantalla.
import {readFileSync, writeFileSync, mkdtempSync, existsSync} from 'node:fs'
import {join} from 'node:path'
import {tmpdir} from 'node:os'
import {pathToFileURL} from 'node:url'
import assert from 'node:assert/strict'

const carpeta = process.argv[2]
const copia = join(mkdtempSync(join(tmpdir(), 'banda-')), 'index.mjs')
writeFileSync(copia, readFileSync(join(carpeta, 'pages/index/index.js')))
const enviados = [], enlace = {send: x => enviados.push(x.data)}
const modulos = {'@app-module/system.interconnect': {instance: () => enlace}, '@app-module/system.app': {}, '@app-module/system.router': {}}
const relojes = new Set()
const global = {
  setTimeout: (f, ms) => { const t = setTimeout(f, ms); relojes.add(t); return t },
  setInterval: (f, ms) => { const t = setInterval(f, ms); relojes.add(t); return t },
  clearTimeout, clearInterval, $app_require$: x => modulos[x], $translateStyle$: x => x
}
globalThis.$app_require$ = global.$app_require$
globalThis.$translateStyle$ = x => x
globalThis.aiot = {
  __ce__: (tipo, o, hijos) => ({tipo, o: o.__opts__, hijos: hijos || []}),
  __ci__: (o, f) => ({si: o.__opts__.shown, f}),
  __cf__: (o, f) => ({lista: o.__opts__.exp, f})
}
let definicion
globalThis.$app_define$ = () => {}
const pagina = (await import(pathToFileURL(copia))).default
const app = {}
const salida = pagina(global, globalThis, {}, app, {}) || app
definicion = {}
const entrada = salida.entry || app.entry || global.entry
assert.equal(typeof entrada, 'function', 'la página compilada no expone su entrada')
entrada(definicion)
const def = definicion.default
const vm = Object.assign({$app: {exit() {}}}, def.private)
for (const k in def) if (typeof def[k] === 'function' && k !== 'template') vm[k] = def[k].bind(vm)
const valor = x => typeof x === 'function' ? x() : x
function pintar(n) {
  if (Array.isArray(n)) return n.flatMap(pintar)
  if (n.si) return n.si() ? pintar(n.f()) : []
  if (n.lista) return n.lista().flatMap((x, i) => pintar(n.f(i, x)))
  const o = n.o, src = valor(o.src || (o.attrs && o.attrs.src))
  if (src) assert.ok(existsSync(join(carpeta, src)), `falta ${src}`)
  valor(o.style)
  return [valor(o.value), ...n.hijos.flatMap(pintar)].filter(x => typeof x === 'string')
}
const textos = () => pintar(def.template(vm))
assert.ok(textos().includes('Spritefury'))
def.onReady.call(vm)
assert.equal(enviados.length, 1)
const responder = async p => {
  enlace.onmessage({data: {id: enviados.at(-1).id, n: 0, k: 1, d: JSON.stringify(p)}})
  await new Promise(r => setTimeout(r, 60))
}
await responder({v: 'm', r: 1, t: 'Menú', s: '', b: 0, l: [['Jugar', 'Ya', '', 1]]})
assert.ok(textos().includes('Jugar'))
vm.elegir(0)
await responder({v: 'k', r: 2, t: 'Equipo', b: 1, l: [['Ana', 'a'], ['Blas', 'b']]})
vm.teclear('b')
assert.ok(textos().includes('ñ') && textos().includes('Blas') && !textos().includes('Ana'))
vm.tocar(vm.hallados[0])
assert.equal(enviados.at(-1).a, 1)
await responder({v: 'b', r: 2, p: ['a', 'Ana', 50, 9, 9, ''], f: ['b', 'Blas', 50, 9, 9, ''], e: [], t: '¿Qué hará Ana?', g: '', b: 1,
  l: [['Golpe', '#4D5468', '5/5', 1], ['Más', '', '', 1]]})
assert.ok(textos().includes('Golpe') && textos().includes('Ana'))
// Los combatientes se mueven solos entre turnos y no les falta ninguna pose.
const lista = nombre => JSON.parse(new RegExp(nombre + '=(\\{.*?\\})').exec(readFileSync(copia, 'utf8'))[1].replace(/([{,])([\w-]+):/g, '$1"$2":'))
const sprites = lista('SPRITES')
for (const [numero, , , , , frente, espaldas] of Object.values(sprites)) {
  for (const [lado, bucle] of [['f', frente], ['b', espaldas]]) {
    bucle.forEach((x, i) => i % 2 || assert.ok(existsSync(join(carpeta, `common/${lado}${numero}-${x}.png`)), `falta la pose ${lado}${numero}-${x}`))
  }
}
const movido = Object.keys(sprites).sort((a, b) => sprites[b][5].length - sprites[a][5].length)[0]
if (movido && sprites[movido][5].length > 2) {
  vm.elegir(0)
  await responder({v: 'b', r: 2, p: [movido, 'Ana', 50, 9, 9, ''], f: [movido, 'Blas', 50, 9, 9, ''], e: [], t: 'Quietos', g: '', b: 1, l: [['Golpe', '#4D5468', '', 1]]})
  const vistas = new Set()
  for (let i = 0; i < 200 && vistas.size < 3; i++) { vistas.add(vm.rPose); textos(); await new Promise(r => setTimeout(r, 25)) }
  assert.ok(vistas.size > 1, 'los combatientes no se mueven')
}
// Un turno con cada efecto del pack: así se comprueba que están todas sus imágenes.
const efectos = Object.keys(lista('EFECTOS'))
for (const efecto of ['#FF0000', ...efectos]) {
  vm.elegir(0)
  enlace.onmessage({data: {id: enviados.at(-1).id, n: 0, k: 1, d: JSON.stringify({v: 'b', r: 3, p: ['a', 'Ana', 50, 9, 9, ''], f: ['b', 'Blas', 50, 5, 9, ''],
    e: [['c', 3, `x0,0,1,9,-9,1;h1,0,3,FF0000,70;f0,3,FF0000,70;p${efecto},0,3,10,20,110,120,0,0,0,40`], ['h', 1, 5]], w: [], t: 'Fin', g: '', b: 1, l: [['Golpe', '#4D5468', '', 1]]})}})
  for (let i = 0; i < 40 && !textos().includes('Fin'); i++) await new Promise(r => setTimeout(r, 25))
  assert.ok(textos().includes('Fin'), `el turno con ${efecto} no termina`)
}
relojes.forEach(clearTimeout)
console.log(`La página compilada arranca, pinta el menú, busca y juega un turno con cada uno de sus ${efectos.length} efectos`)
