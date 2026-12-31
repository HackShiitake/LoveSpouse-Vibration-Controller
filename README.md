# LoveSpouse Controller

**English** | [日本語](README.ja.md) | [简体中文](README.zh-CN.md) | [한국어](README.ko.md) | [Español](README.es.md) | [Tagalog](README.tl.md)

![Screenshot](docs/screenshot-en.png)

Control Love Spouse style Bluetooth toys from Windows.

- **One file**: a single exe of about 1 MB. Nothing else to install (Windows 10 / 11)
- **Strength 0–10**: the same steps as the official app
- **Built-in rhythms 1–9**: Heartbeat, Wave, Leap, Entwine, Climax, Sea wave, Dance, Surge, Cha-cha (order follows the official app’s dial)
- **`.vibepattern`**: plays patterns you write yourself
- **Share link**: someone far away can take control from a browser. No port forwarding
- **HTTP API**: control it from Minecraft or scripts
- **6 languages**: English, Japanese, Simplified Chinese, Korean, Spanish and Tagalog. Switch with 🌐 at the bottom right. Guests see the page in their browser’s language

## Getting started

1. Turn on Bluetooth on your PC
2. Get `LSVC-release-V3.exe` from [Releases](https://github.com/HackShiitake/LoveSpouse-Vibration-Controller/releases) (3.0.3 or later) or [build it](#development), then open it
3. Use the slider, a rhythm or a pattern

On Windows 11 (22H2 or later) the blurred desktop shows through the window, unless “Transparency effects” is off in Windows settings.

`Esc` or the Stop button stops at once (except while the stop lock is on). Keys `1`–`9` set the strength and `0` stops.

Closing the window keeps the app running in the system tray, including the vibration, the share link and the API. Click the tray icon to bring the window back, or right-click it for Stop and Exit. Exiting stops the toy.

## Disclaimer

The first start checks your PC (Windows, CPU, memory, Bluetooth and a trial transmission) and shows this disclaimer. Nothing can be controlled until you accept it. You can open the page again from the bottom right.

- This software comes with no warranty. To the extent permitted by law, the author accepts no liability for injury, ill health, damage to your toy or PC, or any other loss resulting from its use
- It is unofficial and not connected with the toy maker or the official app
- Use it at your own risk, also when you let others take control through a share link or use the Minecraft mod or plugin
- **If you feel pain or anything unusual, turn off the toy’s own power at once**
- If you use a pacemaker or another medical device, are pregnant, or have health concerns, ask a doctor first
- For adults aged 18 or over only

## Share link

Choose the duration and strength limit on the Share tab, then press “Create link”.

- The first time, the relay program `cloudflared` (about 55 MB) is downloaded from Cloudflare’s official source and its hash is checked
- It can take about 2 minutes until the link works
- **Anyone who has the link can take control.** Send it only to people you trust
- Allow 1 to 10 guests. With several guests, the latest action wins
- Guests enter a name when they connect. Everyone sees who is in control
- You can require a password. Five wrong tries block entry for 30 seconds
- After you stop, guests cannot do anything until you press “Let guests continue”
- If a guest’s connection drops for about 8 seconds, whatever they started stops by itself
- The link stops working when time runs out or you press “End sharing”
- The guest strength limit and the rhythm permission can be changed while sharing
- The strength limit does not apply to built-in rhythms, so guests may not use them unless you allow it

### Stop lock

While a guest is connected, you can agree to give up your own ability to stop, for 3 to 30 minutes.

- **While locked, the only way to stop it yourself is the toy’s own power button.** The app has no emergency stop. Test the power button first
- When time runs out or every guest disconnects, it stops and unlocks. Guests can also unlock it
- The HTTP API answers `423` while locked, and rhythms are fixed to function 1
- Keep the toy’s power button within reach at all times. Do not use this with electric-stimulation toys, when unwell, after drinking, or while restrained

Only the guest page can be reached from outside. Traffic goes through Cloudflare. It uses their free quick tunnel, so availability is not guaranteed.

## Pattern files

Put `.vibepattern` files in the `pattern` folder next to the exe and press “Reload”.

```text
{"name": "Waves", "author": "me"}
3-500ms
7-1.5s
M2-10s
0-2s
```

The first line holds the name (optional). Every other line is `strength-duration`. `M2-10s` means built-in rhythm 2 for 10 seconds. Units: `ms`, `s`, `m`, `h`.

## HTTP API

While the app is open it listens on `http://127.0.0.1:4545/API/`.

| URL | Action |
| --- | --- |
| `/API/5-1000ms` | Strength 5 for 1 second, then back to what was running |
| `/API/M3-10s` | Built-in rhythm 3 for 10 seconds |
| `/API/mode/3` | Built-in rhythm 3 until stopped |
| `/API/pattern/WAVE` | Plays a pattern (file name without extension) |
| `/API/stop` | Stops (`/API/0-50ms` works too) |

The longest duration is 10 minutes. Calls from web pages open in a browser are refused.

In older versions “strength 0” actually sent the weakest vibration. It now really stops, and strengths 1–9 match the official app, so everything feels **one step weaker than before**.

## Command-line options

| Option | Meaning |
| --- | --- |
| `--headless` | Run only the API, without a window |
| `--port 4545` | API port |
| `--host 0.0.0.0` | Also accept API calls from other PCs. There is no authentication, so use it only on a network you trust |
| `--pattern-dir FOLDER` | Where the patterns are |
| `--channel 1` | What rhythms drive: 1 = function 1, 2 = function 2, 0 = all. **0 and 2 give electric stimulation on some toys** |
| `--lang en` | Display language: `en`, `ja`, `zh`, `ko`, `es`, `tl` |
| `--parent PID` | With `--headless`: stop and exit when that process ends |
| `--dry-run` | Send nothing, only log it |
| `--verbose` | Detailed log |

## Minecraft

A mod (Fabric / NeoForge / Forge) and a server plugin (Spigot / Paper) make the toy vibrate when you take damage. See the [Minecraft guide](minecraft/README.md) for installation and versions.

## Toys with two functions

“Function” on the Rhythms tab chooses what the rhythms drive. The app always starts with function 1.

**On some toys function 2 is electric stimulation.** The app asks before switching to function 2 or “All”; check the manual first. If your toy has one function and rhythms do nothing, choose “All”. The setting also applies to `M` lines in patterns, the API and guests’ rhythms.

## Development

Needs the .NET SDK 8 or later.

```powershell
.\build.ps1             # builds dist\LSVC-release-V3.exe
.\build.ps1 -Test       # runs the tests first
.\minecraft\build.ps1   # builds the Minecraft jars (JDK 17 or later)
```

| File (`src/LoveSpouse/`) | Role |
| --- | --- |
| `Protocol.cs` | Builds the data sent to the toy |
| `Engine.cs` | Decides what runs now and sends it. Only the newest command is sent |
| `Bluetooth.cs` | Bluetooth output |
| `Pattern.cs` | Reads patterns |
| `LocalApi.cs` | HTTP API |
| `Remote.cs` / `Tunnel.cs` | Share link |
| `Backdrop.cs` | Window transparency |
| `MainForm.cs` / `web/` | The window (HTML / CSS / JavaScript) |
| `web/i18n.json` | Translations, keyed by the Japanese text: English, Chinese, Korean, Spanish, Tagalog |
