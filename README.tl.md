# LoveSpouse Controller

[English](README.md) | [日本語](README.ja.md) | [简体中文](README.zh-CN.md) | [한국어](README.ko.md) | [Español](README.es.md) | **Tagalog**

![Screenshot](docs/screenshot-tl.png)

Kontrolin mula sa Windows ang mga Bluetooth na laruang uri ng Love Spouse.

- **Isang file lang**: isang exe na mga 1 MB. Wala nang ibang kailangang i-install (Windows 10 / 11)
- **Lakas 0–10**: kapareho ng mga antas sa opisyal na app
- **Mga built-in na ritmo 1–9**: Tibok ng puso, Wave, Talon, Yakap, Climax, Alon sa dagat, Sayaw, Daluyong, Cha-cha (ayon sa pagkakasunod sa dial ng opisyal na app)
- **`.vibepattern`**: pinapatugtog ang mga pattern na ikaw mismo ang gumawa
- **Share link**: makokontrol ito ng taong nasa malayo gamit ang browser, nang walang port forwarding
- **HTTP API**: kontrolin mula sa Minecraft o mga script
- **6 na wika**: Tagalog, Ingles, Hapon, Pinasimpleng Tsino, Koreano at Espanyol. Palitan sa 🌐 sa ibabang kanan. Makikita ng mga bisita ang page sa wika ng browser nila

## Pagsisimula

1. I-on ang Bluetooth ng PC
2. Kunin ang `LSVC-release-V3.exe` sa [Releases](https://github.com/HackShiitake/LoveSpouse-Vibration-Controller/releases) (3.0.3 pataas) o [i-build ito](#development), pagkatapos ay buksan
3. Gamitin ang slider, isang ritmo o isang pattern

Sa Windows 11 (22H2 pataas), makikita ang malabong desktop sa likod ng window, maliban kung naka-off ang “Transparency effects” sa settings ng Windows.

Agad na humihinto sa `Esc` o sa button na “Ihinto” (maliban kapag naka-lock ang paghinto). Ang mga key na `1`–`9` ay para sa lakas at ang `0` ay para huminto.

Kapag isinara ang window, patuloy na tatakbo ang app sa system tray, pati ang vibration, share link at API. I-click ang icon sa tray para ibalik ang window, o i-right-click para sa “Ihinto” at “Lumabas”. Hihinto ang laruan kapag lumabas.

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

10 minuto ang pinakamatagal. Tinatanggihan ang mga tawag mula sa mga web page na bukas sa browser.

Sa mga lumang bersyon, ang “lakas 0” ay nagpapadala pala ng pinakamahinang vibration. Ngayon ay talagang humihinto na ito, at tugma na sa opisyal na app ang lakas 1–9, kaya **mas mahina nang isang antas kaysa dati** ang pakiramdam.

## Mga option sa pagbukas

| Option | Kahulugan |
| --- | --- |
| `--headless` | API lang ang patakbuhin, walang window |
| `--port 4545` | Port ng API |
| `--host 0.0.0.0` | Tumanggap din ng tawag sa API mula sa ibang PC. Walang authentication, kaya gamitin lang sa network na pinagkakatiwalaan mo |
| `--pattern-dir FOLDER` | Lokasyon ng mga pattern |
| `--channel 1` | Ano ang pinapagana ng mga ritmo: 1 = function 1, 2 = function 2, 0 = lahat. **Sa ilang laruan, electric stimulation ang 0 at 2** |
| `--lang tl` | Wika: `tl`, `en`, `ja`, `zh`, `ko`, `es` |
| `--parent PID` | Kasama ng `--headless`: hihinto at lalabas kapag natapos ang process na iyon |
| `--dry-run` | Walang ipapadala, ila-log lang |
| `--verbose` | Detalyadong log |

## Minecraft

May mod (Fabric / NeoForge / Forge) at plugin para sa server (Spigot / Paper) na nagpapa-vibrate sa laruan kapag nakatanggap ka ng damage. Tingnan ang [gabay sa Minecraft](minecraft/README.tl.md) para sa pag-install at mga bersyon.

## Mga laruang may dalawang function

Sa “Function” sa tab na “Ritmo” pinipili kung ano ang pinapagana ng mga ritmo. Laging function 1 ang simula ng app.

**Sa ilang laruan, electric stimulation ang function 2.** Nagtatanong muna ang app bago lumipat sa function 2 o “Lahat”; tingnan muna ang manual. Kung iisa ang function ng laruan at hindi gumagana ang mga ritmo, piliin ang “Lahat”. Saklaw din ng setting na ito ang mga linyang `M` sa pattern, ang API at ang mga ritmo ng bisita.

## Development

Kailangan ang .NET SDK 8 pataas.

```powershell
.\build.ps1             # ginagawa ang dist\LSVC-release-V3.exe
.\build.ps1 -Test       # pinapatakbo muna ang mga test
.\minecraft\build.ps1   # ginagawa ang mga jar para sa Minecraft (JDK 17 pataas)
```

| File (`src/LoveSpouse/`) | Gamit |
| --- | --- |
| `Protocol.cs` | Bumubuo ng data na ipinapadala sa laruan |
| `Engine.cs` | Nagpapasya kung ano ang tatakbo at ipinapadala ito. Ang pinakabagong utos lang ang ipinapadala |
| `Bluetooth.cs` | Pagpapadala sa Bluetooth |
| `Pattern.cs` | Pagbasa ng mga pattern |
| `LocalApi.cs` | HTTP API |
| `Remote.cs` / `Tunnel.cs` | Share link |
| `Backdrop.cs` | Transparency ng window |
| `MainForm.cs` / `web/` | Ang window (HTML / CSS / JavaScript) |
| `web/i18n.json` | Mga salin, na ang tekstong Hapon ang key: Ingles, Tsino, Koreano, Espanyol, Tagalog |
