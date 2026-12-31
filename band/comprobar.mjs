// Arranca la página ya compilada, sin el reloj: carga sus módulos, evalúa toda la plantilla y pide la primera pantalla.
import {readFileSync, writeFileSync, mkdtempSync, existsSync} from 'node:fs'
import {join} from 'node:path'
import {tmpdir} from 'node:os'
import {pathToFileURL} from 'node:url'
import assert from 'node:assert/strict'

const carpeta = process.argv[2]
const copia = join(mkdtempSync(join(tmpdir(), 'banda-')), 'index.mjs')
writeFileSync(copia, readFileSync(join(carpeta, 'pages/index/index.js')))
// Pantallas pedidas. Los dibujos se contestan solos, con dos poses inventadas.
const enviados = [], disco = new Map(), dibujos = new Set()
const enlace = {send: ({data}) => {
  if (!('d' in data)) { enviados.push(data); return }
  assert.notEqual(data.d, '', data.e)
  dibujos.add(data.d)
  const linea = data.d[0] === 'q' ? '{"l":[],"q":["f:reserva"]}\n' : '{"w":20,"h":20,"l":[3,2],"s":[0,100,1,100]}\n12345'
  setTimeout(() => enlace.onmessage({data: {id: data.id, n: 0, t: linea.length, d: Buffer.from(linea).toString('base64')}}), 1)
}}
const contesta = (o, bien) => setTimeout(() => bien ? o.success(bien) : o.fail(), 1)
const archivos = {
  readText: o => contesta(o, disco.has(o.uri) && {text: disco.get(o.uri)}),
  writeText: o => { disco.set(o.uri, o.text); contesta(o, {}) },
  writeArrayBuffer: o => { disco.set(o.uri, o.buffer); contesta(o, {}) },
  mkdir: o => contesta(o, {})
}
const modulos = {'@app-module/system.interconnect': {instance: () => enlace}, '@app-module/system.file': archivos, '@app-module/system.app': {}, '@app-module/system.router': {}}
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
  if (src) assert.ok(src.startsWith('internal:') ? disco.has(src) : existsSync(join(carpeta, src)), `falta ${src}`)
  valor(o.style)
  return [valor(o.value), ...n.hijos.flatMap(pintar)].filter(x => typeof x === 'string')
}
const textos = () => pintar(def.template(vm))
assert.ok(textos().includes('Spritefury'))
def.onReady.call(vm)
assert.equal(enviados.length, 1)
const responder = async p => {
  enlace.onmessage({data: {id: enviados.at(-1).id, n: 0, k: 1, d: JSON.stringify(p)}})
  await new Promise(r => setTimeout(r, 200))
}
await responder({v: 'm', h: 'pack', r: 1, t: 'Menú', s: '', b: 0, l: [['Jugar', 'Ya', 'a', 1]]})
assert.ok(textos().includes('Jugar'))
vm.elegir(0)
await responder({v: 'k', h: 'pack', r: 2, t: 'Equipo', b: 1, l: [['Ana', 'a'], ['Blas', 'b']]})
vm.teclear('b')
assert.ok(textos().includes('ñ') && textos().includes('Blas') && !textos().includes('Ana'))
await new Promise(r => setTimeout(r, 400))
assert.ok(textos() && vm.hallados[0].icono, 'el icono no llega')
vm.tocar(vm.hallados[0])
assert.equal(enviados.at(-1).a, 1)
await responder({v: 'b', h: 'pack', r: 2, p: ['a', 'Ana', 50, 9, 9, ''], f: ['b', 'Blas', 50, 9, 9, ''], e: [], t: '¿Qué hará Ana?', g: '', b: 1,
  l: [['Golpe', '#4D5468', '5/5', 1], ['Más', '', '', 1]]})
assert.ok(textos().includes('Golpe') && textos().includes('Ana'))
// Los combatientes se mueven solos entre turnos.
const vistas = new Set()
for (let i = 0; i < 200 && vistas.size < 2; i++) { vistas.add(vm.rPose); textos(); await new Promise(r => setTimeout(r, 25)) }
assert.ok(vistas.size > 1, 'los combatientes no se mueven')
// Un turno con una imagen que hay que pedir: se espera a que llegue y después se juega.
vm.elegir(0)
await responder({v: 'b', h: 'pack', r: 3, p: ['a', 'Ana', 50, 9, 9, ''], f: ['b', 'Blas', 50, 5, 9, ''],
  e: [['c', 6, 'x0,0,1,9,-9,1;h1,0,3,FF0000,70;f0,3,FF0000,70;p#FF0000,0,3,10,20,110,120,0,0,0,40;pfuego,0,6,10,20,110,120,0,0,0,40'], ['h', 1, 5]], w: [], t: 'Fin', g: 'campo', b: 1, l: [['Golpe', '#4D5468', '', 1]]})
let volando = false
for (let i = 0; i < 80 && !textos().includes('Fin'); i++) { volando = volando || !!(vm.faDibujo || vm.fbDibujo); await new Promise(r => setTimeout(r, 25)) }
assert.ok(textos().includes('Fin'), 'el turno no termina')
assert.ok(volando, 'no se ve el efecto')
assert.ok(vm.fondo, 'no se ve el fondo')
assert.deepEqual(['i:a', 'i:b', 'f:b', 'b:a', 'x40:fuego', 'g:campo', 'f:reserva'].filter(x => !dibujos.has(x)), [], 'dibujos sin pedir')
relojes.forEach(clearTimeout)
console.log('La página compilada arranca, pinta el menú, busca, recibe dibujos y juega un turno')
