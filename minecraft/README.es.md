# Integración con Minecraft

[English](README.md) | [日本語](README.ja.md) | [简体中文](README.zh-CN.md) | [한국어](README.ko.md) | **Español** | [Tagalog](README.tl.md)

Tu juguete vibra cuando recibes daño.

| | Dónde va | Cuándo usarlo |
| --- | --- | --- |
| **DamageBuzz** (mod) | la carpeta `mods` de tu Minecraft | La opción habitual. Funciona en un jugador y en cualquier servidor |
| **DamageCurl** (plugin) | la carpeta `plugins` del servidor | El servidor elige a qué jugadores reacciona |

Con los dos instalados, cada golpe cuenta dos veces.

Descarga los jar de [Releases](https://github.com/HackShiitake/HapticDeck-Vibration-Controller/releases) (3.1.0 o posterior) o [compílalos](#compilación) en `dist\minecraft`.

## DamageBuzz

Instala un solo jar, el de tu cargador. No hacen falta otros mods, ni siquiera Fabric API.

| Archivo | Versiones | Probado al iniciar en |
| --- | --- | --- |
| `DamageBuzz-3.1.2-fabric.jar` | 1.14 y posteriores | 26.1.2 |
| `DamageBuzz-3.1.2-neoforge.jar` | 1.20.5 y posteriores | 1.21.1, 26.3 |
| `DamageBuzz-3.1.2-forge.jar` | 1.16.5 y posteriores | 1.16.5, 1.20.1, 26.3 |
| `DamageBuzz-3.1.2-forge-1.12.2.jar` | 1.12.2 | 1.12.2 |

Si HapticDeck no está abierto, se inicia sin ventana y se cierra con el juego (solo Windows). Si abres antes la ventana de HapticDeck, se usará esa.

La primera vez se abre la ventana de HapticDeck con el aviso legal. Nada se mueve hasta que lo aceptes (solo mayores de 18 años).

Los ajustes están en `config/damagebuzz.properties`, que se crea con explicaciones al iniciar por primera vez. Los cambios se aplican con el juego abierto. Se conservan los ajustes del antiguo mod para 1.12.2. Las explicaciones se escriben en el idioma del PC (español, inglés, japonés, chino, coreano o tagalo).

## DamageCurl

Un solo jar para Spigot / Paper / Folia 1.8.8 y posteriores.

Al principio no reacciona a nadie. Cada jugador lo activa con `/damagecurl on`.

| Comando (o `/dc`) | Significado |
| --- | --- |
| `on` / `off` | Si reacciona a tu propio daño |
| `player <nombre> <true\|false>` | Lo mismo para otra persona |
| `power <1-10>` / `time <segundos>` | Intensidad / duración |
| `mode <fixed\|scaled>` | Siempre la misma intensidad / a más daño, más intensidad |
| `url <dirección>` | El PC donde está HapticDeck |
| `test` / `status` / `reload` | Probar con intensidad 1 / ajustes actuales / volver a leer `config.yml` |

Las respuestas aparecen en el idioma del juego de cada jugador (español, inglés, japonés, chino, coreano o tagalo). Todo salvo `on` y `off` requiere el permiso `damagecurl.admin` (OP por defecto).

Si el servidor y HapticDeck están en equipos distintos, inicia HapticDeck con `--host 0.0.0.0` y pon en `url` `http://<IP de ese PC>:4545/API/`. La API no tiene autenticación: úsala solo en una red de confianza.

## Compilación

Solo hace falta un JDK 17 o posterior, sin Gradle.

```powershell
..\build.ps1        # crea antes HDVC-release-V3.exe (va incluido en los mods)
.\build.ps1 -Test   # crea los jar en dist\minecraft
```

El mod apenas toca el interior de Minecraft (solo los cuatro nombres de `damagebuzz/core/.../Game.java`), y por eso un solo jar sirve para muchas versiones.
