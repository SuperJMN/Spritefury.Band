// Teclado del buscador: más ancho que la pantalla, se arrastra con el dedo.
export const TECLAS = ['qwertyuiop', 'asdfghjklñ', 'zxcvbnm'].map(x => x.split(''))
const TILDES = {á: 'a', à: 'a', é: 'e', è: 'e', í: 'i', ó: 'o', ö: 'o', ú: 'u', ü: 'u'}, TOPE = 12

// Sin tildes, espacios ni signos: «Dr. Ácido» se encuentra escribiendo «dracido».
export function limpiar(texto) {
  return texto.toLowerCase().split('').map(x => TILDES[x] || x).filter(x => /[a-z0-9ñ]/.test(x)).join('')
}

// Posiciones que encajan: primero las que empiezan así y después las que lo llevan dentro.
export function buscar(nombres, texto) {
  const empiezan = [], contienen = []
  if (texto) nombres.forEach((x, i) => {
    const donde = x.indexOf(texto)
    if (donde === 0) empiezan.push(i)
    else if (donde > 0) contienen.push(i)
  })
  const todas = empiezan.concat(contienen)
  return {total: todas.length, primeras: todas.slice(0, TOPE)}
}
