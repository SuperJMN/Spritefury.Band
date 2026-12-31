import test from 'node:test'
import assert from 'node:assert/strict'
import {inicio, crearTurno, crearEstados, escenario, pose} from '../src/common/escena.js'

const lucha = (id, hp) => [id, id, 50, hp, 100, '']
const pantalla = (p, f, e = []) => ({p, f, e})

function reproducir(turno, mirar = () => {}, rapido = false) {
  let pasos = 0
  while (turno.tic(rapido)) { mirar(turno); assert.ok(++pasos < 1000) }
  return pasos
}

test('un turno termina con la vida y la posición finales y sin restos en escena', () => {
  const antes = inicio(null, pantalla(lucha('a', 100), lucha('b', 90)))
  const turno = crearTurno(antes, pantalla(lucha('a', 100), lucha('b', 0), [
    ['t', 'Ascuas'], ['c', 10, 'x0,0,4,20,-20,1;pfuego,2,6,10,20,110,120,0,0,0,40;h1,6,4,FF6600,70;v1,6,4,4,3;x0,6,4,0,0,2'],
    ['h', 1, 0], ['c', 4, 'o1,0,4,0']]))
  reproducir(turno)
  const [yo, rival] = turno.luchadores
  assert.deepEqual([yo.hp, yo.x, yo.y, yo.o], [100, 0, 0, 1])
  assert.deepEqual([rival.hp, rival.tiembla, rival.o], [0, 0, 0])
  assert.deepEqual(turno.escena, escenario())
})

test('una ficha va de su origen a su destino siguiendo la curva', () => {
  const turno = crearTurno(null, pantalla(lucha('a', 1), lucha('b', 1), [['c', 10, 'p#FF0000,0,10,0,0,100,0,0,-40,0,20']]))
  const vistas = []
  reproducir(turno, x => { if (x.escena.fichas[0]) vistas.push({...x.escena.fichas[0]}) })
  assert.deepEqual([vistas[0].x, vistas[0].y], [0, 0])
  assert.deepEqual([vistas[5].x, vistas[5].y, vistas[5].dibujo], [50, -20, '#FF0000'])
})

test('el relevo entra con sus datos y colocado desde el primer paso', () => {
  const antes = inicio(null, pantalla(lucha('a', 0), lucha('b', 90)))
  const turno = crearTurno(antes, pantalla(lucha('c', 70), lucha('b', 90),
    [['s', 0, lucha('c', 70)], ['c', 8, 'x0,0,0,-18,0,0;o0,0,0,0;o0,0,8,100;x0,0,8,0,0,2']]))
  turno.tic(false)
  assert.deepEqual([turno.luchadores[0].id, turno.luchadores[0].x, turno.luchadores[0].o], ['c', -18, 0])
  reproducir(turno)
  assert.deepEqual([turno.luchadores[0].hp, turno.luchadores[0].x, turno.luchadores[0].o], [70, 0, 1])
})

test('acelerar acorta el turno y termina igual', () => {
  const nuevo = () => crearTurno(null, pantalla(lucha('a', 1), lucha('b', 1), [['t', 'Uno'], ['c', 20, 'x0,0,20,30,0,0'], ['t', 'Dos']]))
  const lento = nuevo(), veloz = nuevo()
  assert.ok(reproducir(veloz, undefined, true) * 2 < reproducir(lento))
  assert.equal(veloz.luchadores[0].x, lento.luchadores[0].x)
})

test('un estado se repite', () => {
  const escena = escenario(), tic = crearEstados([[4, 'h0,0,4,FFDD44,60']], inicio(null, pantalla(lucha('a', 1), lucha('b', 1))), escena)
  const vistos = []
  for (let i = 0; i < 50; i++) { tic(); vistos.push(!!escena.halos[0]) }
  assert.equal(vistos.filter((x, i) => x && !vistos[i - 1]).length, 3)
})

test('cada pose dura lo que dice el pack y el bucle vuelve a empezar', () => {
  const bucle = [0, 100, 1, 50, 0, 50]
  assert.deepEqual([0, 99, 100, 149, 150, 199, 200, 300].map(ms => pose(bucle, ms)), [0, 0, 1, 1, 0, 0, 0, 1])
})
