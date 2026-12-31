# LoveSpouse Controller

[English](README.md) | [日本語](README.ja.md) | [简体中文](README.zh-CN.md) | [한국어](README.ko.md) | **Español** | [Tagalog](README.tl.md)

![Captura de pantalla](docs/screenshot-es.png)

Controla juguetes Bluetooth de tipo Love Spouse desde Windows.

- **Un solo archivo**: un exe de alrededor de 1 MB. No hay que instalar nada más (Windows 10 / 11)
- **Intensidad 0–10**: los mismos niveles que la app oficial
- **Ritmos integrados 1–9**: Latido, Onda, Salto, Abrazo, Clímax, Oleaje, Baile, Marea, Chachachá (en el orden del dial de la app oficial)
- **`.vibepattern`**: reproduce patrones escritos por ti
- **Enlace para compartir**: alguien a distancia puede controlar desde el navegador, sin abrir puertos
- **API HTTP**: contrólalo desde Minecraft o scripts
- **6 idiomas**: español, inglés, japonés, chino simplificado, coreano y tagalo. Se cambia con 🌐, abajo a la derecha. Los invitados ven la página en el idioma de su navegador

## Primeros pasos

1. Activa el Bluetooth del PC
2. Descarga `LSVC-release-V3.exe` de [Releases](https://github.com/HackShiitake/LoveSpouse-Vibration-Controller/releases) (3.0.3 o posterior) o [compílalo](#desarrollo), y ábrelo
3. Usa el control deslizante, un ritmo o un patrón

En Windows 11 (22H2 o posterior) el escritorio se ve difuminado a través de la ventana, salvo que los «Efectos de transparencia» estén desactivados en Windows.

`Esc` o el botón Parar lo detienen al instante (salvo con la parada bloqueada). Las teclas `1`–`9` cambian la intensidad y `0` para.

Al cerrar la ventana, la app sigue en marcha en la bandeja del sistema, con la vibración, el enlace y la API activos. Haz clic en el icono para recuperar la ventana, o clic derecho para Parar y Salir. Al salir, el juguete se detiene.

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

La duración máxima es de 10 minutos. Se rechazan las llamadas de páginas web abiertas en un navegador.

En versiones anteriores, la «intensidad 0» enviaba en realidad la vibración más débil. Ahora para de verdad y los niveles 1–9 coinciden con la app oficial, por lo que todo se nota **un nivel más suave que antes**.

## Opciones de inicio

| Opción | Significado |
| --- | --- |
| `--headless` | Solo la API, sin ventana |
| `--port 4545` | Puerto de la API |
| `--host 0.0.0.0` | Acepta también llamadas de otros equipos. No hay autenticación: úsalo solo en una red de confianza |
| `--pattern-dir FOLDER` | Carpeta de los patrones |
| `--channel 1` | Qué mueven los ritmos: 1 = función 1, 2 = función 2, 0 = todo. **En algunos juguetes, 0 y 2 producen estimulación eléctrica** |
| `--lang en` | Idioma: `es`, `en`, `ja`, `zh`, `ko`, `tl` |
| `--parent PID` | Con `--headless`: para y se cierra cuando termina ese proceso |
| `--dry-run` | No envía nada, solo lo registra |
| `--verbose` | Registro detallado |

## Minecraft

Hay un mod (Fabric / NeoForge / Forge) y un plugin de servidor (Spigot / Paper) que hacen vibrar el juguete cuando recibes daño. Instalación y versiones en la [guía de Minecraft](minecraft/README.es.md).

## Juguetes con dos funciones

«Función», en la pestaña Ritmos, elige qué mueven los ritmos. La app siempre empieza con la función 1.

**En algunos juguetes la función 2 es estimulación eléctrica.** La app pide confirmación antes de pasar a la función 2 o a «Todo»; consulta antes el manual. Si tu juguete tiene una sola función y los ritmos no hacen nada, elige «Todo». El ajuste también vale para las líneas `M` de los patrones, la API y los ritmos de los invitados.

## Desarrollo

Hace falta el SDK de .NET 8 o posterior.

```powershell
.\build.ps1             # crea dist\LSVC-release-V3.exe
.\build.ps1 -Test       # ejecuta antes las pruebas
.\minecraft\build.ps1   # crea los jar de Minecraft (JDK 17 o posterior)
```

| Archivo (`src/LoveSpouse/`) | Función |
| --- | --- |
| `Protocol.cs` | Prepara los datos que se envían al juguete |
| `Engine.cs` | Decide qué se ejecuta y lo envía. Solo se envía la orden más reciente |
| `Bluetooth.cs` | Envío por Bluetooth |
| `Pattern.cs` | Lectura de patrones |
| `LocalApi.cs` | API HTTP |
| `Remote.cs` / `Tunnel.cs` | Enlace para compartir |
| `Backdrop.cs` | Transparencia de la ventana |
| `MainForm.cs` / `web/` | La ventana (HTML / CSS / JavaScript) |
| `web/i18n.json` | Traducciones, con el texto japonés como clave: inglés, chino, coreano, español y tagalo |
