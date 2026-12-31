import test from 'node:test'
import assert from 'node:assert/strict'
import {bytes, crearAlmacen, nombre} from '../src/common/almacen.js'

const TROZO = 690
const texto = b => Buffer.from(b).toString('latin1')

// Móvil, disco y reloj de mentira. El tiempo solo avanza cuando no queda nada más que hacer.
function montar({dibujos, disco = new Map(), falla = () => false, pierde = () => false, ritmo = 4}) {
  let hora = 0, tareas = [], pedidos = [], avisos = [], libre = true, serie = 0
  const poner = (f, ms) => { tareas.push({id: ++serie, f, t: hora + ms}); return serie }
  const contestar = (accion, o, hacer) => poner(() => falla(accion, o.uri) ? o.fail() : hacer(), 1)
  const archivos = {
    readText: o => contestar('readText', o, () => disco.has(o.uri) ? o.success({text: disco.get(o.uri)}) : o.fail()),
    writeText: o => contestar('writeText', o, () => { disco.set(o.uri, o.text); o.success() }),
    writeArrayBuffer: o => contestar('writeArrayBuffer', o, () => { disco.set(o.uri, texto(o.buffer)); o.success() }),
    mkdir: o => contestar('mkdir', o, () => o.success()),
    rmdir: o => contestar('rmdir', o, () => { [...disco.keys()].forEach(x => x.startsWith(o.uri + '/') && disco.delete(x)); o.success() }),
    list: o => contestar('list', o, () => o.success({fileList: [...disco.keys()].map(uri => ({uri}))})),
    delete: o => contestar('delete', o, () => { disco.delete(o.uri); o.success() })
  }
  const almacen = crearAlmacen({
    archivos, libre: () => libre, ritmo: () => ritmo, cambio: () => {},
    reloj: {poner, quitar: id => { tareas = tareas.filter(x => x.id !== id) }, ahora: () => 0},
    enviar(p) {
      if (p.e) { avisos.push(p.e); return }
      pedidos.push(p)
      const todo = Buffer.from(dibujos[p.d] || '', 'latin1')
      if (!todo.length) { poner(() => almacen.recibir({id: p.id, n: 0, t: 0, d: ''}), 5); return }
      for (let n = 0; n < p.v && p.o + n * TROZO < todo.length; n++) {
        if (pierde(pedidos.length, n)) continue
        const d = todo.subarray(p.o + n * TROZO, p.o + (n + 1) * TROZO).toString('base64')
        poner(() => almacen.recibir({id: p.id, n, t: todo.length, d}), 5 + n)
      }
    }
  })
  almacen.usar('pack')
  function pasar(ms = 60000) {
    const fin = hora + ms
    for (;;) {
      const t = tareas.filter(x => x.t <= fin).sort((a, b) => a.t - b.t || a.id - b.id)[0]
      if (!t) { hora = fin; return }
      tareas = tareas.filter(x => x !== t)
      hora = t.t
      t.f()
    }
  }
  return {almacen, disco, pedidos, avisos, pasar, ocupar: x => { libre = !x }}
}

const imagenes = largos => largos.map((n, i) => String.fromCharCode(65 + i).repeat(n))
const dibujo = (largos, mas = {}) => JSON.stringify({w: 9, h: 8, l: largos, ...mas}) + '\n' + imagenes(largos).join('')
const guardado = (m, k) => { const x = m.almacen.ver(k); return Array.from({length: x.hechos}, (_, i) => m.disco.get(x.imagen(i))) }

test('convierte base64 de cualquier largo sin salirse', () => {
  for (let n = 1; n < 40; n++) {
    const datos = Uint8Array.from({length: n}, (_, i) => i * 37 % 256)
    assert.deepEqual(bytes(Buffer.from(datos).toString('base64')), datos)
  }
})

test('cada clave tiene su nombre, corto', () => {
  const claves = ['f:a', 'b:a', 'i:a', 'f:a-b', 'f:a_b', 'x40:una-imagen-con-un-nombre-larguisimo-de-verdad']
  assert.equal(new Set(claves.map(nombre)).size, claves.length)
  assert.ok(claves.every(x => /^[a-z0-9]{1,11}$/.test(nombre(x))))
})

test('un dibujo llega entero aunque sus imágenes no cuadren con los mensajes', () => {
  const largos = [1500, 10, 690, 2000], m = montar({dibujos: {'f:a': dibujo(largos, {s: [0, 100]})}})
  m.almacen.querer([], ['f:a'])
  m.pasar()
  assert.deepEqual(guardado(m, 'f:a'), imagenes(largos))
  assert.deepEqual([m.almacen.ver('f:a').w, m.almacen.ver('f:a').bucle, m.almacen.ver('f:a').total], [9, [0, 100], 4])
})

test('lo guardado no se vuelve a pedir al abrir otra vez, y otro pack no lo ve', () => {
  const dibujos = {'f:a': dibujo([900])}, antes = montar({dibujos})
  antes.almacen.querer([], ['f:a'])
  antes.pasar()
  const despues = montar({dibujos, disco: antes.disco})
  despues.almacen.querer([], ['f:a'])
  despues.pasar()
  assert.deepEqual([despues.pedidos.length, guardado(despues, 'f:a')], [0, imagenes([900])])
  despues.almacen.usar('otro')
  assert.equal(despues.almacen.ver('f:a'), null)
  despues.almacen.querer([], ['f:a'])
  despues.pasar()
  assert.ok(despues.pedidos.length > 0)
})

test('los mensajes perdidos se vuelven a pedir desde donde faltan', () => {
  const largos = [3000, 3000], m = montar({dibujos: {'f:a': dibujo(largos)}, pierde: (pedido, n) => pedido % 2 === 1 && n >= pedido % 3})
  m.almacen.querer([], ['f:a'])
  m.pasar()
  assert.deepEqual(guardado(m, 'f:a'), imagenes(largos))
})

test('primero una pose de cada urgente; después, el resto y lo que anuncia el móvil', () => {
  const m = montar({ritmo: 1, dibujos: {'f:a': dibujo([600, 5000]), 'b:b': dibujo([600, 5000]), 'q:1': '{"l":[],"q":["f:c"]}\n', 'f:c': dibujo([5])}})
  m.almacen.querer([['f:a', 1], ['b:b', 1]], ['f:a', 'b:b', 'q:1'])
  assert.equal(m.almacen.falta(), true)
  m.pasar()
  assert.equal(m.almacen.falta(), false)
  const orden = m.pedidos.map(x => x.d).filter((x, i, todos) => x !== todos[i - 1])
  assert.deepEqual(orden, ['f:a', 'b:b', 'f:a', 'b:b', 'q:1', 'f:c'])
})

test('no pide nada mientras el móvil atiende un toque', () => {
  const m = montar({dibujos: {'f:a': dibujo([5])}})
  m.ocupar(true)
  m.almacen.querer([], ['f:a'])
  m.pasar()
  assert.equal(m.pedidos.length, 0)
  m.ocupar(false)
  m.almacen.seguir()
  m.pasar()
  assert.equal(m.almacen.ver('f:a').hechos, 1)
})

test('un dibujo que el pack no tiene no hace esperar', () => {
  const m = montar({dibujos: {}})
  m.almacen.querer([['f:a', 1]], ['f:a'])
  m.pasar()
  assert.deepEqual([m.almacen.falta(), m.almacen.ver('f:a'), m.pedidos.length], [false, null, 1])
})

test('si la pulsera no admite carpetas, guarda igual y se acuerda', () => {
  const falla = (accion, uri) => uri.includes('/dibujos'), dibujos = {'f:a': dibujo([50])}
  const m = montar({dibujos, falla})
  m.almacen.querer([], ['f:a'])
  m.pasar()
  assert.deepEqual(guardado(m, 'f:a'), imagenes([50]))
  const despues = montar({dibujos, falla, disco: m.disco})
  despues.almacen.querer([], ['f:a'])
  despues.pasar()
  assert.equal(despues.pedidos.length, 0)
})

test('si ocupa demasiado, se vacía y sigue', () => {
  const m = montar({dibujos: {'f:a': dibujo([50])}, disco: new Map([['internal://files/cuenta', '{"b":9000000,"p":0}'], ['internal://files/dibujos/viejo/x/0.png', 'x']])})
  m.almacen.querer([], ['f:a'])
  m.pasar()
  assert.equal(m.disco.has('internal://files/dibujos/viejo/x/0.png'), false)
  assert.deepEqual(guardado(m, 'f:a'), imagenes([50]))
  assert.ok(JSON.parse(m.disco.get('internal://files/cuenta')).b < 1000)
})

test('si no se puede guardar nada, el juego sigue sin dibujos', () => {
  const m = montar({dibujos: {'f:a': dibujo([50])}, falla: accion => accion.startsWith('write')})
  m.almacen.querer([['f:a', 1]], ['f:a'])
  m.pasar()
  assert.equal(m.almacen.falta(), false)
  assert.equal(m.avisos.at(-1), 'no se puede guardar')
})
