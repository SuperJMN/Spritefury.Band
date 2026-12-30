import test from 'node:test'
import assert from 'node:assert/strict'
import {crearCliente} from '../src/common/cliente.js'

function montar() {
  const enviados = [], vistas = [], errores = [], esperas = []
  let espera = null
  const cliente = crearCliente(d => enviados.push(d),
    {pantalla: p => vistas.push(p), error: e => errores.push(e), espera: e => esperas.push(e)},
    {poner: f => { espera = f; return 1 }, quitar: () => { espera = null }, ahora: () => 1000000000})
  return {cliente, enviados, vistas, errores, esperas, vencer: () => espera()}
}

test('une los trozos de una respuesta y pide cada uno', () => {
  const m = montar()
  m.cliente.pedir(3, 1)
  const id = m.enviados[0].id
  m.cliente.recibir({id, n: 0, k: 2, d: '{"v":'})
  m.cliente.recibir({str: JSON.stringify({id, n: 1, k: 2, d: '"m"}'})})
  assert.deepEqual(m.enviados, [{id, r: 3, a: 1}, {id, n: 1}])
  assert.deepEqual(m.vistas, [{v: 'm'}])
  assert.equal(m.cliente.ocupado, false)
})

test('ignora trozos repetidos y respuestas de otra petición', () => {
  const m = montar()
  m.cliente.pedir(1, 0)
  const id = m.enviados[0].id
  m.cliente.recibir({id: '1', n: 0, k: 1, d: '{}'})
  m.cliente.recibir({id, n: 0, k: 2, d: '{'})
  m.cliente.recibir({id, n: 0, k: 2, d: '{'})
  m.cliente.recibir({id, n: 1, k: 2, d: '}'})
  assert.deepEqual(m.vistas, [{}])
})

test('reintenta con el mismo id y acaba avisando', () => {
  const m = montar()
  m.cliente.pedir(1, 0)
  for (let i = 0; i < 5; i++) m.vencer()
  assert.equal(m.enviados.length, 5)
  assert.equal(new Set(m.enviados.map(x => x.id)).size, 1)
  assert.deepEqual(m.errores, ['Sin respuesta del móvil'])
})

test('espera mientras el móvil carga el juego', () => {
  const m = montar()
  m.cliente.pedir(-1, -2)
  const id = m.enviados[0].id
  m.cliente.recibir({id, espera: 'Cargando'})
  m.vencer()
  m.cliente.recibir({id, n: 0, k: 1, d: '{"v":"m"}'})
  assert.deepEqual(m.esperas, ['Cargando'])
  assert.deepEqual(m.enviados[1], m.enviados[0])
  assert.deepEqual(m.vistas, [{v: 'm'}])
})

test('no admite una segunda petición hasta tener la primera', () => {
  const m = montar()
  assert.equal(m.cliente.pedir(1, 0), true)
  assert.equal(m.cliente.pedir(1, 1), false)
  assert.equal(m.enviados.length, 1)
})
