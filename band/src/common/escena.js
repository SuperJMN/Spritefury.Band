// Reproduce lo que manda el móvil: textos, relevos, vida y las coreografías del pack ya traducidas a trazos.
// Aquí no se sabe nada de ataques ni de tipos: el formato de los trazos está en BandChoreography.cs.
export const PASO = 50, FICHAS = 4
export const SUELO = [{x: 58, y: 284}, {x: 142, y: 180}]
const VIDA = 11, PAUSA = 16

export function vidaColor(hp, max) {
  const q = hp / max
  return q > .5 ? '#48e07a' : q > .2 ? '#ffc83d' : '#ff5a4d'
}

// Pose que toca en un bucle de pares pose, milisegundos. Va con la hora: si la pulsera se retrasa, salta poses en vez de ir lenta.
export function pose(bucle, ahora) {
  let total = 0
  for (let i = 1; i < bucle.length; i += 2) total += bucle[i]
  let resto = ahora % total
  for (let i = 0; i < bucle.length; i += 2) {
    if (resto < bucle[i + 1]) return bucle[i]
    resto -= bucle[i + 1]
  }
  return bucle[0]
}

export function luchador(d) {
  return {id: d[0], nombre: d[1], nivel: d[2], hp: d[3], max: d[4], estado: d[5], x: 0, y: 0, tiembla: 0, o: 1}
}

// Combatientes tal y como estaban antes de los sucesos: se deduce del estado final si la pantalla es nueva.
export function inicio(anteriores, pantalla) {
  return [pantalla.p, pantalla.f].map((datos, lado) => {
    const x = luchador(datos), antes = anteriores && anteriores[lado]
    const entra = pantalla.e.some(e => e[0] === 's' && e[1] === lado)
    if (!antes || (antes.id !== x.id && !entra)) return x
    return Object.assign(x, antes, {x: 0, y: 0, tiembla: 0, o: antes.hp > 0 ? 1 : 0})
  })
}

function leer(texto) {
  return texto.split(';').map(trozo => {
    const tipo = trozo[0], v = trozo.slice(1).split(',')
    const quien = tipo === 'f' ? '' : v.shift()
    return {tipo, quien, t: +v[0], d: +v[1], v: v.slice(2), de: null, hueco: -1, fin: false}
  })
}

function suave(q, curva) {
  return curva === '1' ? q * q * q : curva === '2' ? 1 - (1 - q) * (1 - q) * (1 - q) : q
}

export function escenario() {
  return {fichas: [null, null, null, null], halos: [null, null], campo: null}
}

// Coloca los trazos en el instante t (en pasos) sobre los combatientes y el escenario.
function trazar(trazos, t, luchadores, escena) {
  trazos.forEach(z => {
    if (z.fin || t < z.t) return
    const q = z.d ? Math.min(1, (t - z.t) / z.d) : 1, v = z.v, x = luchadores[+z.quien]
    z.fin = q >= 1
    if (z.tipo === 'x') {
      if (!z.de) z.de = [x.x, x.y]
      const e = suave(q, v[2])
      x.x = z.de[0] + (v[0] - z.de[0]) * e
      x.y = z.de[1] + (v[1] - z.de[1]) * e
    } else if (z.tipo === 'o') {
      if (!z.de) z.de = [x.o]
      x.o = z.de[0] + (v[0] / 100 - z.de[0]) * q
    } else if (z.tipo === 'v') {
      // Con pocos fotogramas, alternar lados se ve mejor que seguir la onda.
      x.tiembla = z.fin ? 0 : (t - z.t) % 2 ? +v[0] : -v[0]
    } else if (z.tipo === 'h') {
      escena.halos[+z.quien] = z.fin ? null : {color: '#' + v[0], o: brillo(q) * v[1] / 100}
    } else if (z.tipo === 'f') {
      escena.campo = z.fin ? null : {color: '#' + v[0], o: brillo(q) * v[1] / 100}
    } else if (z.tipo === 'p') {
      if (z.hueco < 0) z.hueco = escena.fichas.indexOf(null)
      if (z.hueco < 0) return
      const e = suave(q, v[6]), curva = 2 * e * (1 - e)
      escena.fichas[z.hueco] = z.fin ? null : {
        dibujo: z.quien, q, lado: +v[7], o: q > .85 ? .5 : 1,
        x: +v[0] + (v[2] - v[0]) * e + v[4] * curva,
        y: +v[1] + (v[3] - v[1]) * e + v[5] * curva
      }
    }
  })
}

function brillo(q) { return q < .5 ? .4 + q * 1.2 : 1.6 - q * 1.2 }

export function crearTurno(anteriores, pantalla) {
  const luchadores = inicio(anteriores, pantalla), escena = escenario(), cola = pantalla.e.slice()
  let paso = 0, lectura = 0, trazos = null, vida = 0
  const turno = {luchadores, escena, mensaje: '', tic}

  function siguiente() { cola.shift(); paso = 0; trazos = null }

  // Avanza un paso. Devuelve false cuando ya no queda nada que enseñar.
  function tic(rapido) {
    const salto = rapido ? 3 : 1
    lectura -= salto
    while (cola.length) {
      const s = cola[0]
      if (s[0] === 't') {
        if (lectura > 0) return true
        turno.mensaje = s[1]
        lectura = Math.min(34, 14 + Math.floor(s[1].length / 3))
        siguiente()
      } else if (s[0] === 's') {
        Object.assign(luchadores[s[1]], luchador(s[2]))
        siguiente()
      } else if (s[0] === 'h') {
        const x = luchadores[s[1]]
        if (!paso) vida = x.hp
        paso += salto
        x.hp = paso >= VIDA ? s[2] : Math.round(vida + (s[2] - vida) * paso / VIDA)
        if (paso < VIDA) return true
        siguiente()
      } else if (s[0] === 'c') {
        if (!trazos) trazos = leer(s[2])
        trazar(trazos, Math.min(paso, s[1]), luchadores, escena)
        if (paso < s[1]) { paso += salto; return true }
        siguiente()
      } else siguiente()
    }
    return lectura > 0
  }
  return turno
}

// Estados que duran: se repiten, con una pausa, mientras el jugador piensa.
export function crearEstados(lista, luchadores, escena) {
  const total = Math.max(0, ...lista.map(x => x[0]))
  let paso = 0, trazos
  return function tic() {
    if (!paso) trazos = lista.reduce((todos, x) => todos.concat(leer(x[1])), [])
    if (paso <= total) trazar(trazos, paso, luchadores, escena)
    paso = paso >= total + PAUSA ? 0 : paso + 1
  }
}
