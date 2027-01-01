# Integrasyon sa Minecraft

[English](README.md) | [日本語](README.ja.md) | [简体中文](README.zh-CN.md) | [한국어](README.ko.md) | [Español](README.es.md) | **Tagalog**

Nagva-vibrate ang HapticDeck na laruan mo kapag nakatanggap ka ng damage.

| | Saan ilalagay | Kailan gagamitin |
| --- | --- | --- |
| **DamageBuzz** (mod) | `mods` ng sarili mong Minecraft | Ang karaniwang pinipili. Gumagana sa single player at sa kahit anong server |
| **DamageCurl** (plugin) | `plugins` ng server | Ang server ang pumipili kung kaninong damage ang tutugunan |

Kapag parehong naka-install, dalawang beses ang tugon sa bawat damage.

Kunin ang mga jar sa [Releases](https://github.com/HackShiitake/HapticDeck-Vibration-Controller/releases) (3.1.0 pataas), o [i-build ang mga ito](#pag-build) sa `dist\minecraft`.

## DamageBuzz

Mag-install ng isang jar lang, ang para sa loader mo. Walang ibang mod na kailangan, kahit Fabric API.

| File | Mga bersyon | Talagang nasubukang buksan sa |
| --- | --- | --- |
| `DamageBuzz-3.1.2-fabric.jar` | 1.14 pataas | 26.1.2 |
| `DamageBuzz-3.1.2-neoforge.jar` | 1.20.5 pataas | 1.21.1, 26.3 |
| `DamageBuzz-3.1.2-forge.jar` | 1.16.5 pataas | 1.16.5, 1.20.1, 26.3 |
| `DamageBuzz-3.1.2-forge-1.12.2.jar` | 1.12.2 | 1.12.2 |

Kung hindi tumatakbo ang HapticDeck, bubuksan ito nang walang window at magsasara kasabay ng laro (Windows lang). Kung mas gusto mong gamitin ang window, buksan muna ang HapticDeck.

Sa unang gamit, bubukas ang window ng HapticDeck na may disclaimer. Walang gagalaw hangga’t hindi mo ito tinatanggap (18 taong gulang pataas lang).

Nasa `config/damagebuzz.properties` ang mga setting, na ginagawa kasama ng mga paliwanag sa unang pagbukas. Nagkakabisa ang mga pagbabago kahit bukas ang laro. Kinukuha rin ang mga setting ng lumang mod para sa 1.12.2. Nakasulat ang mga paliwanag sa wika ng PC mo (Tagalog, Ingles, Hapon, Tsino, Koreano o Espanyol).

## DamageCurl

Isang jar para sa Spigot / Paper / Folia 1.8.8 pataas.

Sa simula, wala itong tinutugunan. Ang mga manlalaro mismo ang nag-o-on gamit ang `/damagecurl on`.

| Command (o `/dc`) | Kahulugan |
| --- | --- |
| `on` / `off` | Kung tutugon sa sarili mong damage |
| `player <pangalan> <true\|false>` | Ganoon din para sa ibang tao |
| `power <1-10>` / `time <segundo>` | Lakas / tagal |
| `mode <fixed\|scaled>` | Laging parehong lakas / mas malaking damage, mas malakas |
| `url <address>` | Ang PC kung saan tumatakbo ang HapticDeck |
| `test` / `status` / `reload` | Subukan ang lakas 1 / kasalukuyang mga setting / basahin ulit ang `config.yml` |

Lumalabas ang mga sagot sa wika ng laro ng manlalaro (Tagalog, Ingles, Hapon, Tsino, Koreano o Espanyol). Maliban sa `on` at `off`, kailangan ang permission na `damagecurl.admin` (OP ang default).

Kung magkaibang PC ang server at ang HapticDeck, buksan ang HapticDeck gamit ang `--host 0.0.0.0` at itakda ang `url` sa `http://<IP ng PC na iyon>:4545/API/`. Walang authentication ang API, kaya gamitin lang ito sa network na pinagkakatiwalaan mo.

## Pag-build

JDK 17 pataas lang ang kailangan, walang Gradle.

```powershell
..\build.ps1        # gawin muna ang HDVC-release-V3.exe (kasama ito sa mga mod)
.\build.ps1 -Test   # inilalagay ang mga jar sa dist\minecraft
```

Halos walang ginagalaw ang mod sa loob ng Minecraft (ang apat na pangalan lang sa `damagebuzz/core/.../Game.java`), kaya sapat ang isang jar para sa maraming bersyon.
