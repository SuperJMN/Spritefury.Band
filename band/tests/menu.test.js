import test from 'node:test'
import assert from 'node:assert/strict'
import {filas, lineas} from '../src/common/menu.js'

test('las líneas se cuentan por palabras enteras', () => {
  assert.equal(lineas('Lo último que ha pasado', 21), 2)
  assert.equal(lineas('uno\ndos', 21), 2)
  assert.equal(lineas('', 21), 1)
})

test('solo se pueden tocar las filas con acción', () => {
  const lista = [0, 1, 2, 3, 4].map(estilo => ['x', '', '', estilo])
  assert.deepEqual(filas(lista, () => '').map(x => x.tocable), [true, true, false, true, false])
})
