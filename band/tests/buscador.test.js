import test from 'node:test'
import assert from 'node:assert/strict'
import {TECLAS, limpiar, buscar} from '../src/common/buscador.js'

const nombres = ['Machaca', 'Lechuza', 'Dr. Ácido', 'Bambú', 'Chispa', 'Muñeco'].map(limpiar)

test('salen antes los que empiezan por lo escrito', () => {
  assert.deepEqual(buscar(nombres, 'ch'), {total: 3, primeras: [4, 0, 1]})
})

test('no hacen falta tildes, espacios ni signos', () => {
  assert.deepEqual(buscar(nombres, 'drac').primeras, [2])
  assert.deepEqual(buscar(nombres, 'bambu').primeras, [3])
})

test('sin letras no hay resultados y cualquier letra de un nombre se puede teclear', () => {
  assert.equal(buscar(nombres, '').total, 0)
  assert.ok(nombres.join('').split('').every(x => TECLAS.flat().includes(x)))
})

test('la lista se corta, pero dice cuántos hay', () => {
  const resultado = buscar(Array(40).fill('ana'), 'a')
  assert.deepEqual([resultado.total, resultado.primeras.length], [40, 12])
})
