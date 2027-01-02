# Minecraft integration

**English** | [日本語](README.ja.md) | [简体中文](README.zh-CN.md) | [한국어](README.ko.md) | [Español](README.es.md) | [Tagalog](README.tl.md)

Your toy vibrates when you take damage.

| | Where it goes | When to use it |
| --- | --- | --- |
| **DamageBuzz** (mod) | your own Minecraft’s `mods` | The usual choice. Works in single player and on any server |
| **DamageCurl** (plugin) | the server’s `plugins` | The server chooses which players trigger it |

With both installed, each hit counts twice.

Get the jars from [Releases](https://github.com/HackShiitake/HapticDeck-Vibration-Controller/releases) (3.1.0 or later), or [build them](#building) into `dist\minecraft`.

## DamageBuzz

Install exactly one jar, the one for your loader. No other mods are needed, not even Fabric API.

| File | Versions | Actually launched on |
| --- | --- | --- |
| `DamageBuzz-3.2.1-fabric.jar` | 1.14 and later | 26.1.2 |
| `DamageBuzz-3.2.1-neoforge.jar` | 1.20.5 and later | 1.21.1, 26.3 |
| `DamageBuzz-3.2.1-forge.jar` | 1.16.5 and later | 1.16.5, 1.20.1, 26.3 |
| `DamageBuzz-3.2.1-forge-1.12.2.jar` | 1.12.2 | 1.12.2 |

If HapticDeck is not running, it is started without a window and closes with the game (Windows only). Open the HapticDeck window first if you want to use that instead.

The first time, the HapticDeck window opens with the disclaimer. Nothing moves until you accept it (18 or over only).

Settings are in `config/damagebuzz.properties`, created with explanations on first start. Changes apply while the game is running. Settings of the old 1.12.2 mod are taken over. The explanations are written in your PC’s language (English, Japanese, Chinese, Korean, Spanish or Tagalog).

## DamageCurl

One jar for Spigot / Paper / Folia 1.8.8 and later.

At first it reacts to nobody. Players opt in themselves with `/damagecurl on`.

| Command (or `/dc`) | Meaning |
| --- | --- |
| `on` / `off` | Whether your own damage triggers it |
| `player <name> <true\|false>` | The same for someone else |
| `power <1-10>` / `time <seconds>` | Strength / length |
| `mode <fixed\|scaled>` | Always the same strength / more damage, more strength |
| `url <address>` | The PC running HapticDeck |
| `test` / `status` / `reload` | Try strength 1 / current settings / read `config.yml` again |

Replies appear in the language of the player’s game (English, Japanese, Chinese, Korean, Spanish or Tagalog). Everything except `on` and `off` needs the `damagecurl.admin` permission (OP by default).

If the server and HapticDeck run on different PCs, start HapticDeck with `--host 0.0.0.0` and set `url` to `http://<that PC’s IP>:4545/API/`. The API has no authentication, so use it only on a network you trust.

## Building

Only a JDK 17 or later is needed, no Gradle.

```powershell
..\build.ps1        # build HDVC-release-V3.exe first (it is bundled in the mods)
.\build.ps1 -Test   # writes the jars to dist\minecraft
```

The mod touches almost nothing inside Minecraft (only the four names in `damagebuzz/core/.../Game.java`), which is why one jar covers many versions.
