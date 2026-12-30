# Instalar Spritefury en la pulsera

Hay que compilar dos apps: `Spritefury-Band.apk`, para el móvil, y `Spritefury-Band.rpk`, para la pulsera. Los scripts son de Bash y se han probado en Linux.

## 1. Prepara el ordenador

| Herramienta | Para qué |
|---|---|
| SDK de .NET 10 con la carga `android` (`dotnet workload install android`) | App del móvil |
| JDK 17 y SDK de Android, con la plataforma 36 y `build-tools` 36.0.0 | App del móvil |
| Node.js 22 o posterior | App de la pulsera |
| Python 3 con Pillow (`python3 -m pip install pillow`) | Dibujos del pack |
| OpenSSL | Firma |

## 2. Descarga el código

Spritefury es un submódulo y tiene los suyos, así que hay que traerlos todos:

```bash
git clone --recurse-submodules https://github.com/SuperJMN/Spritefury.Band.git
```

Si ya lo habías clonado sin ellos:

```bash
git submodule update --init --recursive
```

## 3. Pon la firma

SuppaBand, la app del móvil y la de la pulsera deben llevar el mismo certificado. Si no coincide, SuppaBand no entrega los mensajes.

Usa la carpeta de firma con la que compilaste SuppaBand, que contiene `private.pem` y `certificate.pem`:

```bash
export BAND_SIGN=/ruta/a/SuppaBand/.local/sign
```

Sin esa variable, los scripts buscan la firma en `.local/sign`. Git ignora esa carpeta. No publiques `private.pem`.

## 4. App del móvil

Indica dónde están el SDK de Android y el JDK, y compila:

```bash
export ANDROID_HOME=~/Android/Sdk
export JAVA_HOME=/ruta/al/jdk-17
scripts/movil
```

Instala el resultado con el móvil conectado por USB y la depuración activada:

```bash
adb install -r artifacts/Spritefury-Band.apk
```

Esta app no contiene ningún pack. Lo eliges en ella después.

## 5. App de la pulsera

Compílala con el pack al que vas a jugar:

```bash
scripts/pulsera suppa-creatures.fury
```

La primera vez descarga las herramientas de Xiaomi con `npm`. Copia el resultado al móvil:

```bash
adb push artifacts/Spritefury-Band.rpk /sdcard/Download/
```

En el móvil, abre **SuppaBand → Apps de la pulsera → Instalar desde archivo** y elige `Spritefury-Band.rpk`. Con archivos de unos 5 MB, el envío tarda entre 4 y 5 minutos.

## 6. Elige el pack en el móvil

Abre **Spritefury Band** en el móvil, toca **Elegir pack** y selecciona el mismo archivo `.fury`. Ya puedes abrir Spritefury en la pulsera.

## Actualizar

Actualiza siempre las dos apps a la vez. Una versión antigua en la pulsera puede no entender al móvil.

```bash
git pull
git submodule update --init --recursive
```

Después repite los pasos 4 y 5. Las partidas y el pack del móvil se conservan.

## Si algo falla

| Qué ves en la pulsera | Qué hacer |
|---|---|
| «Instala Spritefury Band en el móvil» | Falta la app del móvil o lleva otra firma. Repite el paso 4 con la firma de SuppaBand. |
| «Abre Spritefury Band en el móvil y elige un pack» | Haz el paso 6. |
| «Sin conexión con el móvil» o «Sin respuesta del móvil» | Comprueba en SuppaBand que la pulsera está conectada y toca para reintentar. |
| Un combatiente no se ve | El pack del móvil y el de la pulsera no son el mismo. Mira [Packs](PACKS.md). |
