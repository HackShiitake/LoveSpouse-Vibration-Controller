# HapticDeck

[English](README.md) | [日本語](README.ja.md) | [简体中文](README.zh-CN.md) | [한국어](README.ko.md) | **Español** | [Tagalog](README.tl.md)

![Captura de pantalla](docs/screenshot-es.png)

Controla juntos, desde Windows, juguetes y sensores de Love Spouse, Lovense, Joyhub, DG-Lab y otros. Antes se llamaba «LoveSpouse Controller».

- **Un solo archivo**: un exe de alrededor de 1,4 MB. No hay que instalar nada más (Windows 10 / 11)
- **Otras marcas**: conecta y usa Joyhub, Lovense, Svakom, We-Vibe, Satisfyer, Kiiroo, The Handy y más, incluidos los masturbadores automáticos. La ventana se adapta a las funciones del modelo ([más](#juguetes-de-otras-marcas))
- **Automatización**: combina varios juguetes y sensores con bloques y crea tus propios botones ([más](#automatización))
- **VRChat (SPS)**: los dispositivos siguen los contactos de tu avatar ([más](#vrchat-sps))
- **Intensidad 0–10**: los mismos niveles que la app oficial
- **Ritmos integrados 1–9**: Latido, Onda, Salto, Abrazo, Clímax, Oleaje, Baile, Marea, Chachachá (en el orden del dial de la app oficial)
- **`.vibepattern`**: reproduce patrones escritos por ti
- **Enlace para compartir**: alguien a distancia puede controlar desde el navegador, sin abrir puertos
- **API HTTP**: contrólalo desde Minecraft o scripts
- **6 idiomas**: español, inglés, japonés, chino simplificado, coreano y tagalo. Se cambia con 🌐, abajo a la derecha. Los invitados ven la página en el idioma de su navegador

## Primeros pasos

1. Activa el Bluetooth del PC
2. Descarga `HDVC-release-V3.exe` de [Releases](https://github.com/HackShiitake/HapticDeck-Vibration-Controller/releases) (3.1.0 o posterior) o [compílalo](#desarrollo), y ábrelo
3. Usa el control deslizante, un ritmo o un patrón

En Windows 11 (22H2 o posterior) el escritorio se ve difuminado a través de la ventana, salvo que los «Efectos de transparencia» estén desactivados en Windows.

`Esc` o el botón Parar lo detienen al instante (salvo con la parada bloqueada). Las teclas `1`–`9` cambian la intensidad y `0` para.

Al cerrar la ventana, la app sigue en marcha en la bandeja del sistema, con la vibración, el enlace y la API activos. Haz clic en el icono para recuperar la ventana, o clic derecho para Parar y Salir. Al salir, el juguete se detiene.

Para actualizar desde el nombre anterior: cierra el exe antiguo y abre `HDVC-release-V3.exe`. Se conservan los ajustes, los programas y los dispositivos añadidos.

## Aviso legal

La primera vez se comprueba el PC (Windows, CPU, memoria, Bluetooth y un envío de prueba) y se muestra este aviso. No se puede controlar nada hasta aceptarlo. Se puede volver a abrir desde abajo a la derecha.

- Este software se ofrece sin garantía. En la medida en que lo permita la ley, el autor no se hace responsable de lesiones, problemas de salud, daños en el juguete o el PC ni de ninguna otra pérdida derivada de su uso
- Es software no oficial, sin relación con el fabricante del juguete ni con la app oficial
- Úsalo bajo tu propia responsabilidad, también si dejas que otros controlen mediante un enlace o usas el mod o el plugin de Minecraft
- **Si sientes dolor o algo extraño, apaga enseguida el juguete con su propio botón**
- Si usas un marcapasos u otro dispositivo médico, estás embarazada o tienes dudas sobre tu salud, consulta antes a un médico
- Solo para mayores de 18 años

## Enlace para compartir

En la pestaña Compartir elige la duración y el límite de intensidad, y pulsa «Crear enlace».

- La primera vez se descarga el programa `cloudflared` (unos 55 MB) desde la fuente oficial de Cloudflare y se comprueba su hash
- El enlace puede tardar unos 2 minutos en funcionar
- **Cualquiera que tenga el enlace puede controlar.** Envíalo solo a personas de confianza
- Admite de 1 a 10 invitados. Si hay varios, manda la última acción
- Los invitados escriben un nombre al conectarse. Todos ven quién tiene el control
- Puedes pedir una contraseña. Tras 5 errores no se puede entrar durante 30 segundos
- Cuando tú paras, los invitados no pueden hacer nada hasta que pulses «Permitir que continúen»
- Si la conexión de un invitado se corta unos 8 segundos, lo que inició se detiene solo
- El enlace deja de funcionar al acabarse el tiempo o al pulsar «Dejar de compartir»
- El límite de los invitados y el permiso de ritmos se pueden cambiar mientras compartes
- El límite de intensidad no se aplica a los ritmos integrados, así que al principio no están permitidos
- Con “Permitir también los dispositivos añadidos y ejecutar programas”, los invitados pueden manejar desde el navegador los dispositivos añadidos, pulsar los botones de programas y ver los sensores. Su límite de intensidad y sus permisos valen también para los programas que inician, que se detienen si se corta su conexión (los ritmos integrados siguen sin límite)
- Con “Permitir también editar programas y el destino de la API” pueden además editar los bloques. **Los programas creados por los invitados permanecen en este PC al terminar de compartir.** Si los ejecutas tú o la API, no se aplica el límite de los invitados
- Añadir y conectar dispositivos, y desbloquear la electroestimulación y otras funciones, solo es posible en la ventana de este PC. Durante el bloqueo de parada no se pueden usar los dispositivos añadidos ni los programas

### Bloqueo de parada

Con un invitado conectado, puedes aceptar no poder parar tú durante 3 a 30 minutos.

- **Durante el bloqueo, la única forma de pararlo tú es el botón de encendido del juguete.** La app no tiene parada de emergencia. Prueba antes ese botón
- Al acabarse el tiempo o desconectarse todos los invitados, se para y se desbloquea. Los invitados también pueden desbloquearlo
- Durante el bloqueo la API HTTP responde `423` y los ritmos usan solo la función 1
- Ten siempre a mano el botón de encendido. No lo uses con juguetes de estimulación eléctrica, si te encuentras mal, si has bebido o si estás inmovilizado

Desde fuera solo se puede acceder a la página de los invitados. El tráfico pasa por Cloudflare. Es su túnel rápido gratuito, así que la disponibilidad no está garantizada.

## Archivos de patrones

Pon los archivos `.vibepattern` en la carpeta `pattern`, junto al exe, y pulsa «Recargar».

```text
{"name": "Olas", "author": "yo"}
3-500ms
7-1.5s
M2-10s
0-2s
```

La primera línea es el nombre (opcional). Las demás son `intensidad-duración`. `M2-10s` es el ritmo integrado 2 durante 10 segundos. Unidades: `ms`, `s`, `m`, `h`.

## API HTTP

Con la app abierta, escucha en `http://127.0.0.1:4545/API/`.

| URL | Acción |
| --- | --- |
| `/API/5-1000ms` | Intensidad 5 durante 1 segundo; después vuelve a lo anterior |
| `/API/M3-10s` | Ritmo integrado 3 durante 10 segundos |
| `/API/mode/3` | Ritmo integrado 3 hasta que se pare |
| `/API/pattern/WAVE` | Reproduce un patrón (nombre del archivo sin extensión) |
| `/API/stop` | Para (también vale `/API/0-50ms`) |
| `/API/parts` | Lista las funciones del juguete conectado |
| `/API/part/c2/10` | Pone la función `c2` a 10 (nombres y máximos en `/API/parts`) |
| `/API/devices` | Lista de dispositivos |
| `/API/device/NOMBRE/5-1000ms` | Mueve un dispositivo: `main`, `all`, o un nombre o `id` de la lista. `M3-10s`, `mode/3`, `pattern/WAVE`, `part/c2/10` y `stop` funcionan igual |
| `/API/programs` | Lista de programas |
| `/API/run/NOMBRE`, `/API/end/NOMBRE` | Ejecuta o termina un programa |

La duración máxima es de 10 minutos. Se rechazan las llamadas de páginas web abiertas en un navegador.

En los ajustes, «Destino de la API HTTP» elige adónde van las llamadas que no indican dispositivo, por separado para intensidad, ritmos y patrones: el principal, un dispositivo añadido, todos o un programa. Al principio es el principal, como antes. Un programa se ejecuta una vez por llamada y no usa la duración. Una llamada con intensidad 0 detiene el destino. Si el destino no está disponible, la respuesta es `409` y no se mueve nada. Con `--headless` no hay destinos ni programas, solo el principal.

En versiones anteriores, la «intensidad 0» enviaba en realidad la vibración más débil. Ahora para de verdad y los niveles 1–9 coinciden con la app oficial, por lo que todo se nota **un nivel más suave que antes**.

## Opciones de inicio

| Opción | Significado |
| --- | --- |
| `--headless` | Solo la API, sin ventana. Si en este PC aún no se ha aceptado el aviso legal, primero se abre la ventana y nada se mueve hasta aceptarlo |
| `--port 4545` | Puerto de la API |
| `--host 0.0.0.0` | Acepta también llamadas de otros equipos. No hay autenticación: úsalo solo en una red de confianza |
| `--pattern-dir FOLDER` | Carpeta de los patrones |
| `--channel 1` | Qué mueven los ritmos: 1 = función 1, 2 = función 2, 0 = todo. **En algunos juguetes, 0 y 2 producen estimulación eléctrica** |
| `--lang en` | Idioma: `es`, `en`, `ja`, `zh`, `ko`, `tl` |
| `--parent PID` | Con `--headless`: para y se cierra cuando termina ese proceso |
| `--toy NAME` | Busca y conecta un juguete de otra marca cuyo nombre contenga este texto |
| `--toy-extras` | Con `--toy`: usa también funciones además de la vibración |
| `--dry-run` | No envía nada, solo lo registra |
| `--verbose` | Registro detallado |

## Minecraft

Hay un mod (Fabric / NeoForge / Forge) y un plugin de servidor (Spigot / Paper) que hacen vibrar el juguete cuando recibes daño. Instalación y versiones en la [guía de Minecraft](minecraft/README.es.md).

## Juguetes de otras marcas

La app sigue arrancando en modo Love Spouse. En la pestaña «Juguete», pulsa «Buscar» y elige el tuyo para conectarlo. Antes, desconéctalo de la app oficial.

| Tipo | Marcas y modelos |
| --- | --- |
| Sobre todo vibradores | Joyhub, Lovense, Svakom (y marcas hermanas), We-Vibe, Satisfyer, Magic Motion, DG-Lab Opossum (dos vibradores) y Leoprage Wand, OhMiBod, MysteryVibe, Kiiroo Pearl y otros |
| Masturbadores y vaivén | Kiiroo KEON / Onyx 2 / Onyx+ / Titan / PowerBlow, Fleshlight Launch, The Handy, LOOB, Vorze A10 Piston SA / Cyclone SA, OSR2 / SR6 (ESP32), Melody |
| Electroestimuladores | DG-Lab Coyote 2.0 y 3.0, ElectraStim Linx (requiere el número de serie del aparato) |

- En los de vaivén, la intensidad cambia la velocidad. El inicio y el fin del recorrido y la posición fijan dónde se mueve. **Antes de ponértelo, comprueba el movimiento con la intensidad más baja**
- PowerBlow alterna succión y liberación. Al parar, deja entrar el aire
- **La electroestimulación sigue apagada hasta que lees el aviso y mantienes pulsado el botón 5 segundos**, en cada conexión. Solo se desbloquea en la ventana, no con `--headless`, la API ni los invitados. Después, sube los canales desde 0; el control de intensidad y los patrones dan forma a la salida. El Linx puede seguir activo si se corta la conexión: apágalo
- No compatibles: juguetes que solo funcionan por Wi-Fi o el servidor del fabricante, Enjox y la primera generación de Kiiroo
- Los juguetes Love Spouse también pueden usar calor, voz, niveles de intensidad y estimulación eléctrica o golpeteo si el modelo los tiene (pestaña del juguete). Los modelos que necesitan conexión Bluetooth aparecen al buscar. No son compatibles los modelos cifrados que requieren una cuenta en la aplicación oficial
- La intensidad, los patrones, los ritmos, el enlace y la API HTTP funcionan con la vibración
- Los ritmos imitan a Love Spouse. **Pueden moverse de otra forma según el modelo**
- Succión, apriete, empuje, rotación, calor, luces, etc. requieren «Usar funciones además de la vibración». Un juguete sin vibración no se mueve hasta activarlo
- Los invitados necesitan además permiso en la pestaña «Compartir». Con el bloqueo de parada solo funciona la vibración
- Los modelos desconocidos se conectan suponiendo solo vibración. Prueba el resto con «Añadir funciones a mano»
- Perder la conexión cuenta como parada. La app intenta reconectar durante un minuto aproximadamente y nunca empieza a moverse sola. **Que el juguete desconectado se pare solo depende del modelo; si no lo hace, apágalo**
- **Aún no se ha probado con juguetes reales**

### Aplicaciones oficiales compatibles

Se pueden controlar los juguetes que se usan con estas aplicaciones. En algunos modelos pueden faltar funciones. HapticDeck no ejecuta las aplicaciones oficiales ni se conecta a sus cuentas.

| Aplicación | Juguetes |
| --- | --- |
| Love Spouse | Love Spouse |
| Joyhub | Joyhub |
| Lovense Remote | Lovense |
| DG-LAB | DG-Lab Coyote / Opossum / Pawprints / Civet |
| SVAKOM | Svakom |
| We-Vibe | We-Vibe |
| Magic Motion | Magic Motion |
| Haptics Connect | Kiiroo |
| FeelConnect 3.0 | Kiiroo |
| OhMiBod Remote 2.0 | OhMiBod |
| MV Health | MysteryVibe |
| Loob Connect | LOOB |
| Satisfyer Connect | Satisfyer |

No compatible: Enjox Remote. Sin comprobar: SatisfiMe, VibeMate

## Automatización

![Editor de bloques](docs/editor-es.png)

La pestaña “Auto” conecta varios juguetes y sensores y los controla con programas hechos de bloques.

- **Dispositivos**: el de la pestaña Juguete es “Principal”. “Añadir un dispositivo” suma hasta 10 juguetes y sensores más. Los Love Spouse solo pueden ser el principal. Los añadidos siguen en la lista al reiniciar; pulsa “Conectar” para conectarlos
- **Sensores**: DG-Lab Pawprints 1.0 / 1.1 (botón, movimiento, inclinación), Civet (presión) y los botones y la inclinación del Opossum
- **Pawprints 2.0 y la caja de llaves (Key Box)**: solo conexión, batería y la reacción “mensaje recibido”. No se conocen sus mensajes, así que **no se puede abrir ni cerrar la caja**
- **Bloques**: intensidad, funciones, ritmos, patrones, esperar, repetir, esperar o repetir hasta que reaccione un sensor, si, dos cosas a la vez, variables y ejecutar otro programa. Las condiciones admiten sensores, variables, tiempo transcurrido, hora y probabilidad
- **Botones**: cada programa puede ser un botón con su nombre y color, y también funcionar solo mientras se pulsa
- Al acabar un programa, pulsar Detener (`Esc`) o perderse un dispositivo que usa, se detiene todo lo que ese programa movía. **Un dispositivo sin conexión no recibe la parada.** Si sigue en marcha, apágalo a mano
- Confirmar las funciones distintas de la vibración y mantener pulsado 5 segundos para la electroestimulación es necesario en cada dispositivo. Los programas no pueden desbloquearlas ni cambiar la intensidad de un canal eléctrico

## VRChat (SPS)

Los dispositivos pueden seguir lo que entra en el SPS (VRCFury) de tu avatar de VRChat o lo toca.

1. En el menú de acciones de VRChat activa Options → OSC → Enabled
2. En los ajustes activa «Enlazar con VRChat»
3. Elige para cada dispositivo las zonas (sockets, plugs, zonas táctiles o una sola), cómo reacciona y el rango de intensidad

- **Reacción**: «Profundidad» sube cuanto más profundo; «Movimiento», cuanto más rápido. Los modelos que admiten una posición ofrecen también «Posición según la profundidad»
- **Automatización**: el sensor de bloques «VRChat» da la profundidad, el contacto, la velocidad y el valor de cada zona
- **Parada**: tras pulsar Detener, nada se mueve hasta que pulses «Reanudar VRChat». También se detiene al cambiar de avatar, al cerrarse VRChat o tras 15 segundos sin recibir nada
- **Atención**: otras personas del mismo mundo pueden mover tus dispositivos. Tu límite de intensidad también vale aquí
- **Conexión**: solo se recibe dentro de este PC. La opción automática (OSCQuery) funciona junto a otras aplicaciones OSC. Para que VRChat la encuentre, se anuncia el nombre «OSCApp-número» en la red local. Si no encuentra VRChat, prueba «Puerto 9001»
- Admite los parámetros SPS antiguos y nuevos (`OGB/…`, `VFH/Zone/…`). No admite avatares solo con TPS (`TPS_Internal/…`) ni `--headless`

## Modo desarrollador

En «Ajustes», abajo a la derecha, puedes cambiar los valores de protección: cuánto tardan las funciones en pararse solas, cuánto tarda en parar al cortarse la conexión de un invitado, la duración máxima del bloqueo y del enlace, etc. Lee la explicación y mantén pulsado el botón 5 segundos.

**Alargar o quitar las paradas automáticas puede causar falta de circulación, hematomas, quemaduras o la rotura del juguete.** Los valores siguen activos al reiniciar, también con `--headless`. Al salir del modo vuelven todos a su valor inicial. Ni la API HTTP ni los invitados pueden cambiarlos.

## Juguetes con dos funciones

«Función», en la pestaña Ritmos, elige qué mueven los ritmos. La app siempre empieza con la función 1.

**En algunos juguetes la función 2 es estimulación eléctrica.** La app pide confirmación antes de pasar a la función 2 o a «Todo»; consulta antes el manual. Si tu juguete tiene una sola función y los ritmos no hacen nada, elige «Todo». El ajuste también vale para las líneas `M` de los patrones, la API y los ritmos de los invitados.

## Desarrollo

Hace falta el SDK de .NET 8 o posterior.

```powershell
.\build.ps1             # crea dist\HDVC-release-V3.exe
.\build.ps1 -Test       # ejecuta antes las pruebas
.\minecraft\build.ps1   # crea los jar de Minecraft (JDK 17 o posterior)
```

| Archivo (`src/HapticDeck/`) | Función |
| --- | --- |
| `Protocol.cs` | Prepara los datos que se envían al juguete |
| `Engine.cs` | Decide qué se ejecuta y lo envía. Solo se envía la orden más reciente |
| `Bluetooth.cs` | Envío por Bluetooth |
| `Toys.cs` | Modelos y órdenes de Joyhub y Lovense (tabla de modelos: `toys/joyhub.txt`) |
| `TableToys.cs` | Modelos y órdenes de las demás marcas y el vaivén (tablas: `toys/others.txt`, `svakom.txt`, `satisfyer.txt`) |
| `Shock.cs` | Electroestimuladores |
| `DgLab.cs` | Vibradores de DG-Lab |
| `Sensors.cs` | Sensores y caja de llaves |
| `ToyHub.cs` | Búsqueda, conexión y reconexión |
| `ToyDriver.cs` | Envío al juguete conectado |
| `Rack.cs` | Dispositivos añadidos para los programas |
| `Automation.cs` | Guarda y ejecuta los programas de bloques |
| `ApiRoutes.cs` | Destino de la API HTTP |
| `Sps.cs` | Calcula la profundidad y el contacto a partir de SPS |
| `VrchatLink.cs` | Comunicación con VRChat y manejo de los dispositivos |
| `Safety.cs` | Valores de protección y modo desarrollador |
| `Gatt.cs` | Conexión Bluetooth |
| `Pattern.cs` | Lectura de patrones |
| `LocalApi.cs` | API HTTP |
| `Remote.cs` / `Tunnel.cs` | Enlace para compartir |
| `Backdrop.cs` | Transparencia de la ventana |
| `MainForm.cs` / `web/` | La ventana (HTML / CSS / JavaScript) |
| `web/auto.js` | La pestaña Auto y el editor de bloques |
| `web/i18n.json` | Traducciones, con el texto japonés como clave: inglés, chino, coreano, español y tagalo |

## Licencia

HapticDeck es de dominio público ([Unlicense](LICENSE)). Incluye partes del SDK de Microsoft WebView2 y datos de dispositivos de [Buttplug](https://github.com/buttplugio/buttplug), que conservan sus propias licencias: [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). En la app se ven en «Comprobación y aviso».
