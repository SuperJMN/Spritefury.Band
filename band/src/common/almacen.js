// Dibujos del pack: se piden al móvil cuando hacen falta y se guardan en la pulsera para siempre.
// Las claves y el formato están descritos en BandDrawings.cs.
const RAIZ = 'internal://files/', CARPETA = RAIZ + 'dibujos', CUENTA = RAIZ + 'cuenta'
const SILENCIO = 4000, CORTE = 1500, DISCO = 3000, DESCANSO = 15000, INTENTOS = 4
// Lo que puede ocupar en la pulsera. Al pasarse, se vacía y se empieza de nuevo.
const LIMITE = 7500000

const LETRAS = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/'
const VALOR = new Uint8Array(128)
for (let i = 0; i < 64; i++) VALOR[LETRAS.charCodeAt(i)] = i

export function bytes(texto) {
  const n = texto.length
  const largo = n / 4 * 3 - (texto.charCodeAt(n - 2) === 61 ? 2 : texto.charCodeAt(n - 1) === 61 ? 1 : 0)
  const salida = new Uint8Array(largo)
  let j = 0
  for (let i = 0; i < n; i += 4) {
    const v = VALOR[texto.charCodeAt(i)] << 18 | VALOR[texto.charCodeAt(i + 1)] << 12 | VALOR[texto.charCodeAt(i + 2)] << 6 | VALOR[texto.charCodeAt(i + 3)]
    salida[j++] = v >> 16
    // En la pulsera, escribir fuera de la tabla es un error.
    if (j < largo) salida[j++] = v >> 8
    if (j < largo) salida[j++] = v
  }
  return salida
}

// Un nombre corto y distinto para cada clave: el disco de la pulsera puede no admitir nombres largos.
export function nombre(clave) {
  let a = 0xdeadbeef, b = 0x41c6ce57
  for (let i = 0; i < clave.length; i++) {
    a = Math.imul(a ^ clave.charCodeAt(i), 2654435761)
    b = Math.imul(b ^ clave.charCodeAt(i), 1597334677)
  }
  a = Math.imul(a ^ a >>> 16, 2246822507) ^ Math.imul(b ^ b >>> 13, 3266489909)
  b = Math.imul(b ^ b >>> 16, 2246822507) ^ Math.imul(a ^ a >>> 13, 3266489909)
  return ((b & 0x1fffff) * 0x100000000 + (a >>> 0)).toString(36)
}

// enviar(datos, fallo): manda una petición. libre(): si se puede pedir ahora. ritmo(): mensajes seguidos por petición.
// cambio(): ha llegado algo que quizá haya que enseñar.
export function crearAlmacen({enviar, archivos, reloj, libre, ritmo, cambio}) {
  const {poner, quitar, ahora} = reloj
  let dibujos = {}, pack = '', urgentes = [], resto = [], adelanto = []
  // plano: la pulsera no admite carpetas y todo va junto.
  let cuenta = null, plano = false, guardados = 0, vaciado = false, cerrado = false
  let ocupado = false, peticion = null, fallos = 0, timer, vez = 0
  let serie = ahora()

  function camino(e, archivo) { return (plano ? RAIZ + 'd-' : CARPETA + '/') + pack + (plano ? '-' : '/') + nombre(e.k) + (plano ? '-' : '/') + archivo }

  // Una operación de disco que no contesta no puede dejar parado todo lo demás.
  function disco(accion, datos, bien, mal) {
    const esta = ++vez
    const una = f => x => { if (esta === vez && !cerrado) { vez++; quitar(espera); f(x) } }
    const espera = poner(una(mal), DISCO)
    try { archivos[accion](Object.assign({success: una(bien), fail: una(mal)}, datos)) } catch (error) { una(mal)() }
  }

  function dibujo(k) {
    return dibujos[k] || (dibujos[k] = {k, estado: 'nuevo', meta: null, hechos: 0, leidos: 0, texto: '', imagen: null, puesto: 0, listas: []})
  }

  function bastan(e, poses) { return e.estado === 'listo' || e.estado === 'nada' || (poses > 0 && e.hechos >= poses) }

  function siguiente() {
    for (let i = 0; i < urgentes.length; i++) {
      const e = dibujo(urgentes[i][0])
      if (!bastan(e, urgentes[i][1])) return e
    }
    const k = resto.concat(adelanto).find(x => !bastan(dibujo(x), 0))
    return k && dibujos[k]
  }

  function seguir() {
    if (ocupado || cerrado || !pack || !libre()) return
    if (!cuenta) { ocupado = true; abrir(); return }
    const e = siguiente()
    if (!e) return
    ocupado = true
    if (e.estado === 'nuevo') buscar(e)
    else if (cuenta.b > LIMITE) vaciar(soltar)
    else pedir(e)
  }

  function soltar() { ocupado = false; seguir() }

  function abrir() {
    const listo = x => {
      try { cuenta = JSON.parse(x.text) } catch (error) { cuenta = {b: 0, p: 0} }
      plano = !!cuenta.p
      soltar()
    }
    disco('readText', {uri: CUENTA}, listo, listo)
  }

  function buscar(e) {
    const falta = () => { e.estado = 'falta'; soltar() }
    if (e.k[0] === 'q') { falta(); return }
    disco('readText', {uri: camino(e, 'datos')}, x => {
      try { e.meta = JSON.parse(x.text) } catch (error) { falta(); return }
      e.hechos = e.meta.l.length
      e.estado = 'listo'
      ocupado = false
      cambio()
      seguir()
    }, falta)
  }

  function pedir(e) {
    const p = peticion = {id: 'd' + (++serie).toString(36), e, n: 0, v: ritmo(), t: -1}
    vigilar(SILENCIO)
    enviar({id: p.id, d: e.k, o: e.leidos, v: p.v}, () => { if (p === peticion) vigilar(CORTE) })
  }

  function vigilar(ms) {
    const p = peticion
    quitar(timer)
    timer = poner(() => {
      if (p !== peticion) return
      peticion = null
      fallos++
      // Lo que haya llegado de la tanda vale: se sigue desde ahí.
      if (p.n) { fallos = 0; escribir(p.e) }
      else if (fallos < INTENTOS) soltar()
      else { fallos = 0; timer = poner(soltar, DESCANSO) }
    }, ms)
  }

  function recibir(r) {
    if (!r.id || r.id[0] !== 'd') return false
    const p = peticion
    if (!p || r.id !== p.id || r.n !== p.n) return true
    if (!r.t) {
      acabar()
      p.e.estado = 'nada'
      ocupado = false
      cambio()
      seguir()
      return true
    }
    const trozo = bytes(r.d)
    p.n++
    p.e.leidos += trozo.length
    tragar(p.e, trozo)
    if (p.n >= p.v || p.e.leidos >= r.t) { acabar(); escribir(p.e) }
    else vigilar(CORTE)
    return true
  }

  function acabar() { quitar(timer); peticion = null; fallos = 0 }

  // Reparte lo que llega: primero la línea de datos y después una imagen tras otra.
  function tragar(e, trozo) {
    let i = 0
    if (!e.meta) {
      while (i < trozo.length && trozo[i] !== 10) e.texto += String.fromCharCode(trozo[i++])
      if (i === trozo.length) return
      i++
      e.meta = JSON.parse(e.texto)
    }
    while (i < trozo.length) {
      if (!e.imagen) { e.imagen = new Uint8Array(e.meta.l[e.hechos + e.listas.length]); e.puesto = 0 }
      const n = Math.min(e.imagen.length - e.puesto, trozo.length - i)
      e.imagen.set(trozo.subarray(i, i + n), e.puesto)
      e.puesto += n
      i += n
      if (e.puesto === e.imagen.length) { e.listas.push(e.imagen); e.imagen = null }
    }
  }

  function escribir(e) {
    if (e.meta && e.meta.q) {
      adelanto = e.meta.q
      e.estado = 'listo'
      soltar()
      return
    }
    if (e.listas.length) {
      const guardar = () => disco('writeArrayBuffer', {uri: camino(e, e.hechos + '.png'), buffer: e.listas[0]}, () => {
        guardados++
        e.listas.shift()
        e.hechos++
        cambio()
        escribir(e)
      }, () => sinSitio(e))
      if (e.hechos || plano) guardar()
      else disco('mkdir', {uri: camino(e, '').slice(0, -1), recursive: true}, guardar, guardar)
      return
    }
    if (!e.meta || e.hechos < e.meta.l.length) { soltar(); return }
    // Los datos van al final: si están, es que el dibujo está entero.
    disco('writeText', {uri: camino(e, 'datos'), text: e.texto}, () => {
      e.estado = 'listo'
      cuenta.b += e.leidos
      cambio()
      anotar(soltar)
    }, () => sinSitio(e))
  }

  function anotar(sigue) { disco('writeText', {uri: CUENTA, text: JSON.stringify(cuenta)}, sigue, sigue) }

  function sinSitio(e) {
    if (!plano && !guardados) {
      avisar('sin carpetas')
      plano = true
      cuenta.p = 1
      escribir(e)
    } else if (!vaciado) {
      avisar('sin sitio: ' + cuenta.b)
      vaciado = true
      vaciar(soltar)
    } else {
      avisar('no se puede guardar')
      cerrado = true
      cambio()
    }
  }

  function avisar(texto) { enviar({id: 'e' + (++serie).toString(36), d: '', e: texto}, () => {}) }

  function vaciar(sigue) {
    dibujos = {}
    const fin = () => { cuenta.b = 0; cambio(); anotar(sigue) }
    if (!plano) { disco('rmdir', {uri: CARPETA, recursive: true}, fin, fin); return }
    disco('list', {uri: RAIZ}, x => {
      const sobran = x.fileList.map(f => f.uri).filter(u => u.indexOf('/d-') > 0)
      const borrar = () => { if (sobran.length) disco('delete', {uri: sobran.pop()}, borrar, borrar); else fin() }
      borrar()
    }, fin)
  }

  return {
    recibir, seguir,
    // Cada pack se guarda aparte: la huella cambia con cualquiera de sus dibujos.
    usar(huella) {
      if (huella === pack) return
      pack = huella
      dibujos = {}
      // Lo que estuviera a medias era del otro.
      vez++
      acabar()
      ocupado = false
    },
    // urgentes: pares de clave y poses que bastan para empezar (0, todas). resto: claves, por orden.
    querer(nuevosUrgentes, nuevoResto) {
      Object.keys(dibujos).forEach(k => { if (k[0] === 'q' && (!peticion || peticion.e.k !== k)) delete dibujos[k] })
      urgentes = nuevosUrgentes
      resto = nuevoResto
      adelanto = []
      seguir()
    },
    falta() { return !cerrado && !!pack && urgentes.some(x => !bastan(dibujo(x[0]), x[1])) },
    // Lo que ya se puede enseñar de un dibujo, o null.
    ver(k) {
      const e = dibujos[k]
      return e && e.hechos ? {w: e.meta.w, h: e.meta.h, bucle: e.meta.s, total: e.meta.l.length, hechos: e.hechos, imagen: i => camino(e, i + '.png')} : null
    },
    cerrar() { cerrado = true; quitar(timer); peticion = null }
  }
}
