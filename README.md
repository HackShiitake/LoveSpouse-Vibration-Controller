# HapticDeck

**English** | [日本語](README.ja.md) | [简体中文](README.zh-CN.md) | [한국어](README.ko.md) | [Español](README.es.md) | [Tagalog](README.tl.md)

![Screenshot](docs/screenshot-en.png)

Control toys and sensors from Love Spouse, Lovense, Joyhub, DG-Lab and others together, from Windows. Formerly “LoveSpouse Controller”.

- **One file**: a single exe of about 1.4 MB. Nothing else to install (Windows 10 / 11)
- **Other makers**: connect and use Joyhub, Lovense, Svakom, We-Vibe, Satisfyer, Kiiroo, The Handy and more, including strokers. The window adapts to what the model can do ([details](#toys-of-other-makers))
- **Automation**: combine several toys and sensors with blocks, and make your own buttons ([details](#automation))
- **VRChat (SPS)**: devices follow your avatar’s contacts ([details](#vrchat-sps))
- **Strength 0–10**: the same steps as the official app
- **Built-in rhythms 1–9**: Heartbeat, Wave, Leap, Entwine, Climax, Sea wave, Dance, Surge, Cha-cha (order follows the official app’s dial)
- **`.vibepattern`**: plays patterns you write yourself
- **Share link**: someone far away can take control from a browser. No port forwarding
- **HTTP API**: control it from Minecraft or scripts
- **6 languages**: English, Japanese, Simplified Chinese, Korean, Spanish and Tagalog. Switch with 🌐 at the bottom right. Guests see the page in their browser’s language

## Getting started

1. Turn on Bluetooth on your PC
2. Get `HDVC-release-V3.exe` from [Releases](https://github.com/HackShiitake/HapticDeck-Vibration-Controller/releases) (3.1.0 or later) or [build it](#development), then open it
3. Use the slider, a rhythm or a pattern

On Windows 11 (22H2 or later) the blurred desktop shows through the window, unless “Transparency effects” is off in Windows settings.

`Esc` or the Stop button stops at once (except while the stop lock is on). Keys `1`–`9` set the strength and `0` stops.

Closing the window keeps the app running in the system tray, including the vibration, the share link and the API. Click the tray icon to bring the window back, or right-click it for Stop and Exit. Exiting stops the toy.

Updating from the old name: close the old exe and open `HDVC-release-V3.exe`. Settings, programs and added devices carry over.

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
- Turn on “Also allow added devices and running programs” to let guests drive added devices, press program buttons and see sensor values in their browser. The guest strength limit and permissions also apply to programs they start, which end if their connection drops (built-in rhythms still ignore the limit)
- “Also allow editing programs and API settings” lets them edit the blocks, too. **Programs made by guests stay on this PC after sharing ends.** When you or the API run them, the guest strength limit does not apply
- Adding and connecting devices, and unlocking electric stimulation and other functions, is only possible in the window on this PC. During a stop lock, added devices and programs cannot be used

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
| `/API/parts` | Lists the functions of the connected toy |
| `/API/part/c2/10` | Sets function `c2` to 10 (see `/API/parts` for names and maximums) |
| `/API/devices` | Lists the devices |
| `/API/device/NAME/5-1000ms` | Drives one device: `main`, `all`, or a name or `id` from the list. `M3-10s`, `mode/3`, `pattern/WAVE`, `part/c2/10` and `stop` work the same way |
| `/API/programs` | Lists the programs |
| `/API/run/NAME`, `/API/end/NAME` | Runs or ends a program |

The longest duration is 10 minutes. Calls from web pages open in a browser are refused.

“Where HTTP API calls go” in the settings chooses the target of calls that name no device, separately for strength, rhythms and patterns: Main, an added device, all devices or a program. It starts as Main, as before. A program runs once per call and ignores the duration. A call with strength 0 stops the target. If the target is not available, the answer is `409` and nothing moves. With `--headless` there are no targets or programs, only Main.

In older versions “strength 0” actually sent the weakest vibration. It now really stops, and strengths 1–9 match the official app, so everything feels **one step weaker than before**.

## Command-line options

| Option | Meaning |
| --- | --- |
| `--headless` | Run only the API, without a window. If nobody has accepted the disclaimer on this PC yet, the window opens first and nothing moves until it is accepted |
| `--port 4545` | API port |
| `--host 0.0.0.0` | Also accept API calls from other PCs. There is no authentication, so use it only on a network you trust |
| `--pattern-dir FOLDER` | Where the patterns are |
| `--channel 1` | What rhythms drive: 1 = function 1, 2 = function 2, 0 = all. **0 and 2 give electric stimulation on some toys** |
| `--lang en` | Display language: `en`, `ja`, `zh`, `ko`, `es`, `tl` |
| `--parent PID` | With `--headless`: stop and exit when that process ends |
| `--toy NAME` | Find and connect a toy of another maker whose name contains this |
| `--toy-extras` | With `--toy`: also use functions other than vibration |
| `--dry-run` | Send nothing, only log it |
| `--verbose` | Detailed log |

## Minecraft

A mod (Fabric / NeoForge / Forge) and a server plugin (Spigot / Paper) make the toy vibrate when you take damage. See the [Minecraft guide](minecraft/README.md) for installation and versions.

## Toys of other makers

The app still starts in Love Spouse mode. On the Toy tab press “Search” and pick your toy to connect. Disconnect it from the official app first.

| Kind | Makers and models |
| --- | --- |
| Mostly vibrators | Joyhub, Lovense, Svakom (and its sister brands), We-Vibe, Satisfyer, Magic Motion, DG-Lab Opossum (two vibrators) and Leoprage Wand, OhMiBod, MysteryVibe, Kiiroo Pearl and others |
| Strokers and sleeves | Kiiroo KEON / Onyx 2 / Onyx+ / Titan / PowerBlow, Fleshlight Launch, The Handy, LOOB, Vorze A10 Piston SA / Cyclone SA, OSR2 / SR6 (ESP32), Melody |
| Electro-stimulators | DG-Lab Coyote 2.0 and 3.0, ElectraStim Linx (needs the serial number on the device) |

- On strokers the strength changes the speed of the strokes. “Stroke start”, “Stroke end” and “Position” set where it moves. **Check the movement at the lowest strength before putting it on**
- PowerBlow repeats suction and release. Stopping lets the air back in
- **Electric stimulation stays off until you read the warning and hold the button for 5 seconds**, for every connection. It can only be unlocked in the window, not by `--headless`, the API or guests. Then raise the channels from 0; the strength slider and patterns shape the output. The Linx may keep going if the connection drops: turn it off
- Not supported: toys controlled only over Wi-Fi or the maker’s server, Enjox, and the first-generation Kiiroo models
- Love Spouse toys can also use heating, voice, intensity steps and electric stimulation or tapping if the model has them (“Toy” tab). Models that need a Bluetooth connection show up when you search. Encrypted models that need an account in the official app are not supported
- Strength, patterns, rhythms, the share link and the HTTP API all work for vibration
- Rhythms imitate Love Spouse. **They may feel different depending on the model**
- Suction, squeezing, thrusting, rotation, heating, lights and so on need “Use functions other than vibration”. A toy without vibration does not move until it is on
- Guests also need permission on the Share tab to use them. While the stop lock is on, only vibration works
- Unknown models connect with vibration as a guess. Try “Add functions by hand” for the rest
- A lost connection counts as a stop. The app tries to reconnect for about a minute and never starts moving by itself. **Whether a disconnected toy stops on its own depends on the model; if it does not, turn off its power**
- **Not yet tested on real toys**

### Supported official apps

Toys used with these apps can be controlled. Some functions may be missing on some models. HapticDeck does not run the official apps or connect to their accounts.

| App | Toys |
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

Not supported: Enjox Remote. Not checked: SatisfiMe, VibeMate

## Automation

![Block editor](docs/editor-en.png)

The “Auto” tab connects several toys and sensors and drives them with programs made of blocks.

- **Devices**: the device on the Toy tab is “Main”. “Add a device” adds up to 10 more toys and sensors. Love Spouse toys can only be Main. Added devices stay in the list after a restart; press “Connect” to connect them
- **Sensors**: DG-Lab Pawprints 1.0 / 1.1 (button, movement, tilt), Civet (pressure), and the buttons and tilt of the Opossum
- **Pawprints 2.0 and the Key Box**: only the connection, the battery and a “message received” reaction. Their messages are unknown, so **the box cannot be locked or unlocked**
- **Blocks**: strength, functions, rhythms, patterns, wait, repeat, wait or repeat until a sensor reacts, if, two things at once, variables, run another program. Conditions can use sensors, variables, time passed, the clock and chance
- **Buttons**: each program can be a button with its own name and colour, and can also run only while held
- When a program ends, Stop (`Esc`) is pressed or a device it uses is lost, everything that program moved is stopped. **A device that lost its connection cannot receive the stop.** Switch it off by hand if it keeps going
- Confirming functions other than vibration, and the 5-second hold for electric stimulation, are needed for each device. Programs cannot unlock them or change the strength of an electric channel

## VRChat (SPS)

Devices can follow what enters or touches the SPS (VRCFury) of your VRChat avatar.

1. In VRChat’s action menu, turn on Options → OSC → Enabled
2. In the settings, turn on “Link with VRChat”
3. For each device, choose the zones it reacts to (sockets, plugs, touch zones or a single one), how it reacts, and the strength range

- **Reaction**: “Depth” gets stronger the deeper it is, “Movement” the faster it moves. Models that can go to a position also offer “Position by depth”
- **Automation**: the block sensor “VRChat” gives depth, touch, movement speed and the value of each zone
- **Stopping**: after Stop, nothing moves until you press “Resume VRChat”. It also stops when the avatar changes, VRChat closes, or nothing arrives for 15 seconds
- **Note**: other people in the same world can make your devices move. Your strength limit applies here, too
- **Connection**: data is received only inside this PC. Automatic (OSCQuery) works alongside other OSC apps. So that VRChat can find it, the name “OSCApp-number” is announced on your local network. If VRChat is not found, try “Port 9001”
- Old and new SPS parameters (`OGB/…`, `VFH/Zone/…`) are supported. Avatars with only TPS (`TPS_Internal/…`) and `--headless` are not

## Developer mode

“Settings” at the bottom right lets you change the protective values: how long until functions stop by themselves, how long until the toy stops after a guest’s connection drops, the longest stop lock and share link, and more. Read the explanation and hold the button for 5 seconds to unlock it.

**Extending or disabling automatic stops can lead to cut-off circulation, bruising, burns or a burst toy.** The values still apply after a restart, also with `--headless`. Ending the mode restores every default. The HTTP API and guests cannot change them.

## Toys with two functions

“Function” on the Rhythms tab chooses what the rhythms drive. The app always starts with function 1.

**On some toys function 2 is electric stimulation.** The app asks before switching to function 2 or “All”; check the manual first. If your toy has one function and rhythms do nothing, choose “All”. The setting also applies to `M` lines in patterns, the API and guests’ rhythms.

## Development

Needs the .NET SDK 8 or later.

```powershell
.\build.ps1             # builds dist\HDVC-release-V3.exe
.\build.ps1 -Test       # runs the tests first
.\minecraft\build.ps1   # builds the Minecraft jars (JDK 17 or later)
```

| File (`src/HapticDeck/`) | Role |
| --- | --- |
| `Protocol.cs` | Builds the data sent to the toy |
| `Engine.cs` | Decides what runs now and sends it. Only the newest command is sent |
| `Bluetooth.cs` | Bluetooth output |
| `Toys.cs` | Joyhub and Lovense models and commands (model table: `toys/joyhub.txt`) |
| `TableToys.cs` | Models and commands of the other makers, and the stroke movement (tables: `toys/others.txt`, `svakom.txt`, `satisfyer.txt`) |
| `Shock.cs` | Electro-stimulators |
| `DgLab.cs` | DG-Lab vibrators |
| `Sensors.cs` | Sensors and the key box |
| `ToyHub.cs` | Finding, connecting and reconnecting toys |
| `ToyDriver.cs` | Output to a connected toy |
| `Rack.cs` | Devices added for programs |
| `Automation.cs` | Saves and runs the block programs |
| `ApiRoutes.cs` | Where HTTP API calls go |
| `Sps.cs` | Works out depth and touch from SPS values |
| `VrchatLink.cs` | Talks to VRChat and drives the devices |
| `Safety.cs` | Protective values and developer mode |
| `Gatt.cs` | Bluetooth connection |
| `Pattern.cs` | Reads patterns |
| `LocalApi.cs` | HTTP API |
| `Remote.cs` / `Tunnel.cs` | Share link |
| `Backdrop.cs` | Window transparency |
| `MainForm.cs` / `web/` | The window (HTML / CSS / JavaScript) |
| `web/auto.js` | The Auto tab and the block editor |
| `web/i18n.json` | Translations, keyed by the Japanese text: English, Chinese, Korean, Spanish, Tagalog |

## License

HapticDeck is in the public domain ([Unlicense](LICENSE)). It includes parts of the Microsoft WebView2 SDK and device data from [Buttplug](https://github.com/buttplugio/buttplug), which keep their own licenses: [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). The app shows them under “PC check & disclaimer”.
