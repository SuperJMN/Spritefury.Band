// La lista del reloj necesita saber la altura de cada fila antes de dibujarla.
// Cuenta como el reloj: no parte palabras.
export function lineas(texto, letras) {
  let total = 0
  texto.split('\n').forEach(parrafo => {
    let usadas = 0
    total++
    parrafo.split(' ').forEach(palabra => {
      if (usadas && usadas + 1 + palabra.length > letras) { total++; usadas = 0 }
      usadas += (usadas ? 1 : 0) + palabra.length
      while (usadas > letras) { total++; usadas -= letras }
    })
  })
  return total
}
const FONDO = ['#26304a', '#2b5fc7', '#191e2b', '#2c7a4b', '#10141f']

export function filas(lista, sprites) {
  return lista.map((x, i) => {
    const icono = x[2] && sprites[x[2]] ? '/common/i' + sprites[x[2]][0] + '.png' : ''
    const ancho = icono ? 116 : 172
    const titulo = Math.min(2, lineas(x[0], icono ? 11 : 17)) * 24
    const detalle = x[1] ? lineas(x[1], icono ? 14 : 21) * 19 : 0
    const alto = Math.max(icono ? 64 : 54, titulo + detalle + 16)
    return {i, titulo: x[0], detalle: x[1], icono, ancho: ancho + 'px', altoTitulo: titulo + 'px', altoDetalle: detalle + 'px',
      alto: alto + 'px', hueco: alto + 6 + 'px', fondo: FONDO[x[3]], color: x[3] === 2 ? '#7d879d' : '#ffffff', suave: x[3] === 2 ? '#697287' : x[3] === 1 ? '#dbe6ff' : '#b9c4da',
      tocable: x[3] === 0 || x[3] === 1 || x[3] === 3}
  })
}
