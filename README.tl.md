# HapticDeck

[English](README.md) | [日本語](README.ja.md) | [简体中文](README.zh-CN.md) | [한국어](README.ko.md) | [Español](README.es.md) | **Tagalog**

![Screenshot](docs/screenshot-tl.png)

Sabay-sabay na kontrolin mula sa Windows ang mga laruan at sensor ng Love Spouse, Lovense, Joyhub, DG-Lab at iba pa. Dating “LoveSpouse Controller”.

- **Isang file lang**: isang exe na mga 1.4 MB. Wala nang ibang kailangang i-install (Windows 10 / 11)
- **Ibang brand**: puwedeng ikonekta at gamitin ang Joyhub, Lovense, Svakom, We-Vibe, Satisfyer, Kiiroo, The Handy at iba pa, kasama ang mga stroker. Umaangkop ang window sa kaya ng modelo ([detalye](#mga-laruan-ng-ibang-brand))
- **Automation**: pagsamahin ang ilang laruan at sensor gamit ang mga block, at gumawa ng sariling button ([detalye](#automation))
- **VRChat (SPS)**: sumasabay ang mga device sa mga contact ng avatar mo ([detalye](#vrchat-sps))
- **Lakas 0–10**: kapareho ng mga antas sa opisyal na app
- **Mga built-in na ritmo 1–9**: Tibok ng puso, Wave, Talon, Yakap, Climax, Alon sa dagat, Sayaw, Daluyong, Cha-cha (ayon sa pagkakasunod sa dial ng opisyal na app)
- **`.vibepattern`**: pinapatugtog ang mga pattern na ikaw mismo ang gumawa
- **Share link**: makokontrol ito ng taong nasa malayo gamit ang browser, nang walang port forwarding
- **HTTP API**: kontrolin mula sa Minecraft o mga script
- **6 na wika**: Tagalog, Ingles, Hapon, Pinasimpleng Tsino, Koreano at Espanyol. Palitan sa 🌐 sa ibabang kanan. Makikita ng mga bisita ang page sa wika ng browser nila

## Pagsisimula

1. I-on ang Bluetooth ng PC
2. Kunin ang `HDVC-release-V3.exe` sa [Releases](https://github.com/HackShiitake/HapticDeck-Vibration-Controller/releases) (3.1.0 pataas) o [i-build ito](#development), pagkatapos ay buksan
3. Gamitin ang slider, isang ritmo o isang pattern

Sa Windows 11 (22H2 pataas), makikita ang malabong desktop sa likod ng window, maliban kung naka-off ang “Transparency effects” sa settings ng Windows.

Agad na humihinto sa `Esc` o sa button na “Ihinto” (maliban kapag naka-lock ang paghinto). Ang mga key na `1`–`9` ay para sa lakas at ang `0` ay para huminto.

Kapag isinara ang window, patuloy na tatakbo ang app sa system tray, pati ang vibration, share link at API. I-click ang icon sa tray para ibalik ang window, o i-right-click para sa “Ihinto” at “Lumabas”. Hihinto ang laruan kapag lumabas.

Kung galing sa lumang pangalan: isara ang lumang exe at buksan ang `HDVC-release-V3.exe`. Mananatili ang mga setting, program at idinagdag na device.

## Disclaimer

Sa unang pagbukas, sinusuri ang PC mo (Windows, CPU, memory, Bluetooth at pagsubok na pagpapadala) at ipinapakita ang disclaimer na ito. Walang makokontrol hangga’t hindi mo ito tinatanggap. Mabubuksan ulit ang page na ito mula sa ibabang kanan.

- Walang anumang warranty ang software na ito. Hanggang sa pinahihintulutan ng batas, walang pananagutan ang may-akda sa pinsala sa katawan, problema sa kalusugan, pagkasira ng laruan o PC, o anumang iba pang pinsalang dulot ng paggamit nito
- Hindi ito opisyal at walang kaugnayan sa gumawa ng laruan o sa opisyal na app
- Gamitin ito sa sarili mong pananagutan, pati kapag pinakontrol mo ito sa iba gamit ang share link o ginamit ang mod o plugin ng Minecraft
- **Kung makaramdam ng sakit o anumang kakaiba, patayin agad ang power ng laruan mismo**
- Kung gumagamit ka ng pacemaker o ibang medikal na device, buntis, o may alalahanin sa kalusugan, kumonsulta muna sa doktor
- Para lamang sa edad 18 pataas

## Share link

Piliin ang tagal at limitasyon ng lakas sa tab na “Ibahagi”, pagkatapos ay pindutin ang “Gumawa ng link”.

- Sa unang beses, ida-download ang relay program na `cloudflared` (mga 55 MB) mula sa opisyal na pinagmulan ng Cloudflare at susuriin ang hash nito
- Maaaring umabot ng mga 2 minuto bago gumana ang link
- **Makokontrol ito ng sinumang may link.** Ipadala lang ito sa mga taong pinagkakatiwalaan mo
- Maaaring 1 hanggang 10 bisita. Kapag marami, ang huling galaw ang masusunod
- Naglalagay ng pangalan ang mga bisita kapag kumokonekta. Makikita ng lahat kung sino ang kumokontrol
- Maaaring humingi ng password. Pagkatapos ng limang maling subok, hindi makakapasok nang 30 segundo
- Kapag huminto ka, walang magagawa ang mga bisita hanggang pindutin mo ang “Payagang magpatuloy ang mga bisita”
- Kapag naputol ang koneksyon ng bisita nang mga 8 segundo, kusang hihinto ang sinimulan niya
- Hindi na gagana ang link kapag naubos ang oras o pinindot ang “Itigil ang pagbabahagi”
- Mababago ang limitasyon ng lakas ng bisita at ang pahintulot sa mga ritmo habang nagbabahagi
- Hindi saklaw ng limitasyon ng lakas ang mga built-in na ritmo, kaya hindi ito pinapayagan sa simula
- Kapag naka-on ang “Payagan din ang mga idinagdag na device at pagpapatakbo ng program”, makokontrol ng mga bisita sa browser ang mga idinagdag na device, mapipindot ang mga button ng program at makikita ang mga sensor. Saklaw din ng limitasyon at pahintulot nila ang mga program na sinimulan nila, at hihinto ang mga ito kapag naputol ang koneksyon (hindi pa rin saklaw ang mga built-in na ritmo)
- Sa “Payagan din ang pag-edit ng program at setting ng API”, mae-edit din nila ang mga block. **Mananatili sa PC na ito ang mga program na ginawa ng bisita kahit tapos na ang pagbabahagi.** Kapag ikaw o ang API ang nagpatakbo, hindi umiiral ang limitasyon ng bisita
- Sa window lang ng PC na ito maaaring magdagdag at magkonekta ng device, at mag-unlock ng electric stimulation at iba pa. Habang naka-lock ang paghinto, hindi magagamit ang mga idinagdag na device at program

### Lock ng paghinto

Habang may nakakonektang bisita, maaari kang sumang-ayon na isuko ang sarili mong kakayahang huminto nang 3 hanggang 30 minuto.

- **Habang naka-lock, ang tanging paraan para ikaw mismo ang makapagpahinto ay ang power button ng laruan.** Walang emergency stop ang app. Subukan muna ang power button
- Kapag naubos ang oras o nadiskonekta ang lahat ng bisita, hihinto ito at maa-unlock. Maaari rin itong i-unlock ng mga bisita
- `423` ang sagot ng HTTP API habang naka-lock, at function 1 lang ang gagana sa mga ritmo
- Panatilihing abot-kamay ang power button ng laruan sa lahat ng oras. Huwag itong gamitin sa mga laruang may electric stimulation, kapag masama ang pakiramdam, kapag nakainom ng alak, o kapag nakagapos

Ang page lang para sa bisita ang maaabot mula sa labas. Dumadaan sa Cloudflare ang koneksyon. Libreng quick tunnel nila ang gamit, kaya walang garantiyang laging gagana ito.

## Mga pattern file

Ilagay ang mga `.vibepattern` file sa folder na `pattern` sa tabi ng exe at pindutin ang “I-reload”.

```text
{"name": "Alon", "author": "ako"}
3-500ms
7-1.5s
M2-10s
0-2s
```

Pangalan ang nasa unang linya (opsyonal). Ang bawat susunod na linya ay `lakas-tagal`. Ang `M2-10s` ay built-in na ritmo 2 nang 10 segundo. Mga unit: `ms`, `s`, `m`, `h`.

## HTTP API

Habang bukas ang app, tumatanggap ito sa `http://127.0.0.1:4545/API/`.

| URL | Aksyon |
| --- | --- |
| `/API/5-1000ms` | Lakas 5 nang 1 segundo, pagkatapos ay babalik sa dating tumatakbo |
| `/API/M3-10s` | Built-in na ritmo 3 nang 10 segundo |
| `/API/mode/3` | Built-in na ritmo 3 hanggang ihinto |
| `/API/pattern/WAVE` | Pinapatugtog ang pattern (pangalan ng file nang walang extension) |
| `/API/stop` | Humihinto (puwede rin ang `/API/0-50ms`) |
| `/API/parts` | Listahan ng mga function ng nakakonektang laruan |
| `/API/part/c2/10` | Itinatakda sa 10 ang function na `c2` (tingnan ang mga pangalan at maximum sa `/API/parts`) |
| `/API/devices` | Listahan ng mga device |
| `/API/device/PANGALAN/5-1000ms` | Isang device lang: `main`, `all`, o pangalan o `id` mula sa listahan. Ganoon din ang `M3-10s`, `mode/3`, `pattern/WAVE`, `part/c2/10` at `stop` |
| `/API/programs` | Listahan ng mga program |
| `/API/run/PANGALAN`, `/API/end/PANGALAN` | Pinapatakbo o tinatapos ang program |

10 minuto ang pinakamatagal. Tinatanggihan ang mga tawag mula sa mga web page na bukas sa browser.

Sa settings, pinipili ng “Saan pupunta ang HTTP API” ang pupuntahan ng mga tawag na walang tinukoy na device, hiwalay para sa lakas, ritmo at pattern: Main, idinagdag na device, lahat ng device o isang program. Main ito sa simula, gaya ng dati. Isang beses tumatakbo ang program sa bawat tawag at hindi ginagamit ang tagal. Hinihinto ng tawag na may lakas na 0 ang pinupuntahan. Kung hindi ito magagamit, `409` ang sagot at walang gagalaw. Sa `--headless`, walang mapipiling pupuntahan o program; Main lang.

Sa mga lumang bersyon, ang “lakas 0” ay nagpapadala pala ng pinakamahinang vibration. Ngayon ay talagang humihinto na ito, at tugma na sa opisyal na app ang lakas 1–9, kaya **mas mahina nang isang antas kaysa dati** ang pakiramdam.

## Mga option sa pagbukas

| Option | Kahulugan |
| --- | --- |
| `--headless` | API lang ang patakbuhin, walang window. Kung wala pang tumanggap sa disclaimer sa PC na ito, bubukas muna ang window at walang gagalaw hangga’t hindi ito tinatanggap |
| `--port 4545` | Port ng API |
| `--host 0.0.0.0` | Tumanggap din ng tawag sa API mula sa ibang PC. Walang authentication, kaya gamitin lang sa network na pinagkakatiwalaan mo |
| `--pattern-dir FOLDER` | Lokasyon ng mga pattern |
| `--channel 1` | Ano ang pinapagana ng mga ritmo: 1 = function 1, 2 = function 2, 0 = lahat. **Sa ilang laruan, electric stimulation ang 0 at 2** |
| `--lang tl` | Wika: `tl`, `en`, `ja`, `zh`, `ko`, `es` |
| `--parent PID` | Kasama ng `--headless`: hihinto at lalabas kapag natapos ang process na iyon |
| `--toy NAME` | Hanapin at ikonekta ang laruan ng ibang brand na may ganitong teksto sa pangalan |
| `--toy-extras` | Kasama ng `--toy`: gamitin din ang mga function bukod sa vibration |
| `--dry-run` | Walang ipapadala, ila-log lang |
| `--verbose` | Detalyadong log |

## Minecraft

May mod (Fabric / NeoForge / Forge) at plugin para sa server (Spigot / Paper) na nagpapa-vibrate sa laruan kapag nakatanggap ka ng damage. Tingnan ang [gabay sa Minecraft](minecraft/README.tl.md) para sa pag-install at mga bersyon.

## Mga laruan ng ibang brand

Love Spouse mode pa rin ang app sa pagbukas. Sa tab na “Laruan”, pindutin ang “Maghanap” at piliin ang laruan para kumonekta. Idiskonekta muna ito sa opisyal na app.

| Uri | Mga brand at modelo |
| --- | --- |
| Karaniwang vibrator | Joyhub, Lovense, Svakom (at mga kapatid na brand), We-Vibe, Satisfyer, Magic Motion, DG-Lab Opossum (dalawang vibrator) at Leoprage Wand, OhMiBod, MysteryVibe, Kiiroo Pearl at iba pa |
| Mga stroker at sleeve | Kiiroo KEON / Onyx 2 / Onyx+ / Titan / PowerBlow, Fleshlight Launch, The Handy, LOOB, Vorze A10 Piston SA / Cyclone SA, OSR2 / SR6 (ESP32), Melody |
| Mga electric stimulator | DG-Lab Coyote 2.0 at 3.0, ElectraStim Linx (kailangan ang serial number sa device) |

- Sa mga stroker, ang lakas ang bilis ng pagtaas-baba. Itinatakda ng simula at dulo ng stroke at ng posisyon kung saan ito gagalaw. **Subukan muna ang galaw sa pinakamahina bago isuot**
- Paulit-ulit na humihigop at bumibitaw ang PowerBlow. Pinapapasok nito ang hangin kapag itinigil
- **Nakapatay ang electric stimulation hangga’t hindi mo nababasa ang babala at napipindot nang 5 segundo ang button**, sa bawat koneksyon. Sa window lang ito maa-unlock, hindi sa `--headless`, API o mga bisita. Pagkatapos, itaas ang mga channel mula 0; ang slider ng lakas at mga pattern ang humuhubog sa output. Maaaring tuloy pa rin ang Linx kapag naputol ang koneksyon: patayin ito
- Hindi suportado: mga laruang sa Wi-Fi o server lang ng gumawa gumagana, Enjox, at unang henerasyon ng Kiiroo
- Magagamit din sa mga laruang Love Spouse ang pagpapainit, boses, antas ng lakas, at kuryenteng pampasigla o pagtapik kung mayroon nito ang modelo (tab ng laruan). Lalabas sa paghahanap ang mga modelong kailangang ikonekta sa Bluetooth. Hindi suportado ang mga naka-encrypt na modelong nangangailangan ng account sa opisyal na app
- Gumagana sa vibration ang lakas, mga pattern, mga ritmo, share link at HTTP API
- Ginagaya ng mga ritmo ang Love Spouse. **Maaaring iba ang galaw depende sa modelo**
- Kailangan ang “Gamitin ang mga function bukod sa vibration” para sa paghigop, pagpisil, pag-ulos, pag-ikot, pagpapainit, ilaw at iba pa. Hindi gagalaw ang laruang walang vibration hangga’t hindi ito nakabukas
- Kailangan din ng mga bisita ang pahintulot sa tab na “Ibahagi”. Vibration lang ang gumagana habang naka-lock ang paghinto
- Ikinokonekta ang mga hindi kilalang modelo na parang vibration lang ang mayroon. Subukan ang iba sa “Manwal na magdagdag ng function”
- Itinuturing na paghinto ang naputol na koneksyon. Susubukang kumonekta muli nang mga isang minuto at hindi ito kusang gagalaw. **Depende sa modelo kung kusang hihinto ang naputol na laruan; kung hindi, patayin ang power nito**
- **Hindi pa nasusubukan sa totoong laruan**

### Mga suportadong opisyal na app

Makokontrol ang mga laruang ginagamit sa mga app na ito. Maaaring may kulang na function sa ilang modelo. Hindi pinapatakbo ng HapticDeck ang mga opisyal na app at hindi ito kumokonekta sa mga account nila.

| App | Laruan |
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

Hindi suportado: Enjox Remote. Hindi pa nasusuri: SatisfiMe, VibeMate

## Automation

![Editor ng mga block](docs/editor-tl.png)

Sa tab na “Auto”, maikokonekta ang ilang laruan at sensor at mapapagana ang mga ito gamit ang mga program na gawa sa block.

- **Mga device**: ang device sa tab na Laruan ang “Main”. Sa “Magdagdag ng device”, hanggang 10 pang laruan at sensor ang maidaragdag. Main lang ang puwede para sa Love Spouse. Nananatili sa listahan ang mga idinagdag pagka-restart; pindutin ang “Ikonekta”
- **Mga sensor**: DG-Lab Pawprints 1.0 / 1.1 (button, galaw, hilig), Civet (pressure), at ang mga button at hilig ng Opossum
- **Pawprints 2.0 at Key Box**: koneksyon, baterya at reaksyong “may natanggap” lang. Hindi alam ang laman ng mga mensahe, kaya **hindi maila-lock o mabubuksan ang kahon**
- **Mga block**: lakas, function, ritmo, pattern, maghintay, ulitin, maghintay o ulitin hanggang mag-react ang sensor, kung, dalawang bagay nang sabay, variable, pagpapatakbo ng ibang program. Magagamit sa kondisyon ang sensor, variable, lumipas na oras, orasan at tsansa
- **Mga button**: puwedeng maging button ang bawat program na may sariling pangalan at kulay, at puwede ring tumakbo lang habang nakapindot
- Kapag natapos ang program, pinindot ang Stop (`Esc`) o naputol ang device na ginagamit nito, hihinto ang lahat ng pinagana ng program. **Hindi matatanggap ng naputol na device ang paghinto.** Patayin ito kung tuloy pa rin
- Kailangan sa bawat device ang pagkumpirma ng mga function bukod sa vibration at ang 5 segundong pagpindot para sa electric stimulation. Hindi ito maa-unlock ng mga program, at hindi nila mababago ang lakas ng electric channel

## VRChat (SPS)

Puwedeng sumabay ang mga device sa pumapasok o humahawak sa SPS (VRCFury) ng VRChat avatar mo.

1. Sa action menu ng VRChat, i-on ang Options → OSC → Enabled
2. Sa settings, i-on ang “I-link sa VRChat”
3. Para sa bawat device, piliin ang mga zone (socket, plug, touch zone o isa lang), paraan ng pagtugon at saklaw ng lakas

- **Pagtugon**: lumalakas ang “Lalim” habang lumalalim, at ang “Galaw” habang bumibilis. May “Posisyon ayon sa lalim” din ang mga modelong kayang pumunta sa posisyon
- **Automation**: ibinibigay ng sensor na “VRChat” sa mga block ang lalim, haplos, bilis ng galaw at halaga ng bawat zone
- **Paghinto**: pagkatapos ng Stop, walang gagalaw hanggang pindutin ang “Ituloy ang VRChat”. Hihinto rin kapag nagpalit ng avatar, nagsara ang VRChat, o 15 segundong walang natanggap
- **Paalala**: mapapagalaw ng mga tao sa parehong world ang mga device mo. Umiiral din dito ang limitasyon mo sa lakas
- **Koneksyon**: sa loob lang ng PC na ito tumatanggap. Gumagana ang awtomatiko (OSCQuery) kasabay ng ibang OSC app. Para makita ito ng VRChat, inaanunsyo sa local network ang pangalang “OSCApp-numero”. Kung hindi makita ang VRChat, subukan ang “Port 9001”
- Suportado ang luma at bagong SPS parameter (`OGB/…`, `VFH/Zone/…`). Hindi suportado ang avatar na TPS lang (`TPS_Internal/…`) at ang `--headless`

## Developer mode

Sa “Settings” sa kanang ibaba, mababago ang mga value ng proteksyon: tagal bago kusang huminto ang mga function, tagal bago huminto kapag naputol ang bisita, pinakamahabang lock at share link, at iba pa. Basahin ang paliwanag at pindutin ang button nang 5 segundo.

**Ang pagpapahaba o pag-alis ng awtomatikong paghinto ay maaaring humantong sa pagbara ng sirkulasyon, pasa, paso o pagputok ng laruan.** May bisa pa rin ang mga value pagkabukas muli, pati sa `--headless`. Babalik lahat sa default kapag tinapos ang mode. Hindi ito mababago ng HTTP API o ng mga bisita.

## Mga laruang may dalawang function

Sa “Function” sa tab na “Ritmo” pinipili kung ano ang pinapagana ng mga ritmo. Laging function 1 ang simula ng app.

**Sa ilang laruan, electric stimulation ang function 2.** Nagtatanong muna ang app bago lumipat sa function 2 o “Lahat”; tingnan muna ang manual. Kung iisa ang function ng laruan at hindi gumagana ang mga ritmo, piliin ang “Lahat”. Saklaw din ng setting na ito ang mga linyang `M` sa pattern, ang API at ang mga ritmo ng bisita.

## Development

Kailangan ang .NET SDK 8 pataas.

```powershell
.\build.ps1             # ginagawa ang dist\HDVC-release-V3.exe
.\build.ps1 -Test       # pinapatakbo muna ang mga test
.\minecraft\build.ps1   # ginagawa ang mga jar para sa Minecraft (JDK 17 pataas)
```

| File (`src/HapticDeck/`) | Gamit |
| --- | --- |
| `Protocol.cs` | Bumubuo ng data na ipinapadala sa laruan |
| `Engine.cs` | Nagpapasya kung ano ang tatakbo at ipinapadala ito. Ang pinakabagong utos lang ang ipinapadala |
| `Bluetooth.cs` | Pagpapadala sa Bluetooth |
| `Toys.cs` | Mga modelo at utos ng Joyhub at Lovense (talahanayan: `toys/joyhub.txt`) |
| `TableToys.cs` | Mga modelo at utos ng ibang brand, at ang pagtaas-baba (talahanayan: `toys/others.txt`, `svakom.txt`, `satisfyer.txt`) |
| `Shock.cs` | Mga electric stimulator |
| `DgLab.cs` | Mga vibrator ng DG-Lab |
| `Sensors.cs` | Mga sensor at Key Box |
| `ToyHub.cs` | Paghahanap, pagkonekta at muling pagkonekta |
| `ToyDriver.cs` | Pagpapadala sa nakakonektang laruan |
| `Rack.cs` | Mga device na idinagdag para sa program |
| `Automation.cs` | Nagse-save at nagpapatakbo ng mga block program |
| `ApiRoutes.cs` | Saan pupunta ang HTTP API |
| `Sps.cs` | Kinukuwenta ang lalim at haplos mula sa SPS |
| `VrchatLink.cs` | Komunikasyon sa VRChat at pagpapagalaw ng device |
| `Safety.cs` | Mga value ng proteksyon at developer mode |
| `Gatt.cs` | Koneksyon sa Bluetooth |
| `Pattern.cs` | Pagbasa ng mga pattern |
| `LocalApi.cs` | HTTP API |
| `Remote.cs` / `Tunnel.cs` | Share link |
| `Backdrop.cs` | Transparency ng window |
| `MainForm.cs` / `web/` | Ang window (HTML / CSS / JavaScript) |
| `web/auto.js` | Ang tab na Auto at ang block editor |
| `web/i18n.json` | Mga salin, na ang tekstong Hapon ang key: Ingles, Tsino, Koreano, Espanyol, Tagalog |

## Lisensya

Nasa public domain ang HapticDeck ([Unlicense](LICENSE)). May kasama itong mga bahagi ng Microsoft WebView2 SDK at datos ng device mula sa [Buttplug](https://github.com/buttplugio/buttplug), na may sariling lisensya: [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). Makikita ang mga ito sa app sa “Pagsusuri at disclaimer”.
