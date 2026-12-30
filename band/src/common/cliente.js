// Pide pantallas al móvil. Una respuesta larga llega en trozos y cada trozo se pide por separado.
// Repetir una petición con el mismo id repite la respuesta sin volver a jugarla, así que reintentar es seguro.
const ESPERA = 3500, INTENTOS = 5, CARGA = 1200

export function crearCliente(enviar, avisar, reloj) {
  const {poner, quitar, ahora} = reloj
  let ultimo = 0, actual = null, timer

  function transmitir() {
    const peticion = actual
    quitar(timer)
    timer = poner(() => {
      if (peticion !== actual) return
      if (++peticion.intentos >= INTENTOS) fallar('Sin respuesta del móvil')
      else transmitir()
    }, ESPERA)
    const parte = peticion.trozos.length
    enviar(parte ? {id: peticion.id, n: parte} : {id: peticion.id, r: peticion.r, a: peticion.a}, () => {
      if (peticion === actual) fallar('Sin conexión con el móvil')
    })
  }

  function fallar(texto) {
    quitar(timer)
    actual = null
    avisar.error(texto)
  }

  return {
    get ocupado() { return !!actual },
    pedir(r, a) {
      if (actual) return false
      ultimo = Math.max(ultimo + 1, ahora())
      actual = {id: String(ultimo), r, a, trozos: [], intentos: 0}
      transmitir()
      return true
    },
    recibir(respuesta) {
      if (typeof respuesta === 'string') respuesta = JSON.parse(respuesta)
      if (respuesta.str) respuesta = JSON.parse(respuesta.str)
      if (!actual || respuesta.id !== actual.id) return
      if (respuesta.error) { fallar(respuesta.error); return }
      if (respuesta.espera) {
        avisar.espera(respuesta.espera)
        actual.intentos = 0
        const peticion = actual
        quitar(timer)
        timer = poner(() => { if (peticion === actual) transmitir() }, CARGA)
        return
      }
      if (respuesta.n !== actual.trozos.length) return
      actual.trozos.push(respuesta.d)
      actual.intentos = 0
      if (actual.trozos.length < respuesta.k) { transmitir(); return }
      const texto = actual.trozos.join('')
      quitar(timer)
      actual = null
      avisar.pantalla(JSON.parse(texto))
    },
    cerrar() { quitar(timer); actual = null }
  }
}
