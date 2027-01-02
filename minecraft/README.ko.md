# Minecraft 연동

[English](README.md) | [日本語](README.ja.md) | [简体中文](README.zh-CN.md) | **한국어** | [Español](README.es.md) | [Tagalog](README.tl.md)

피해를 입으면 HapticDeck 장난감이 진동합니다.

| | 넣는 곳 | 용도 |
| --- | --- | --- |
| **DamageBuzz** (모드) | 내 Minecraft의 `mods` | 보통은 이쪽. 싱글 플레이와 모든 서버에서 작동 |
| **DamageCurl** (플러그인) | 서버의 `plugins` | 서버에서 대상 플레이어를 골라 작동 |

둘 다 넣으면 피해 한 번에 두 번 반응합니다.

jar는 [Releases](https://github.com/HackShiitake/HapticDeck-Vibration-Controller/releases)의 3.1.0 이상에서 받거나 [빌드](#빌드)하면 `dist\minecraft`에 만들어집니다.

## DamageBuzz

사용 중인 로더에 맞는 jar를 하나만 넣으세요. 다른 선행 모드는 필요 없습니다(Fabric API도 불필요).

| 파일 | 지원 버전 | 실제로 실행해 확인한 버전 |
| --- | --- | --- |
| `DamageBuzz-3.2.1-fabric.jar` | 1.14 이상 | 26.1.2 |
| `DamageBuzz-3.2.1-neoforge.jar` | 1.20.5 이상 | 1.21.1, 26.3 |
| `DamageBuzz-3.2.1-forge.jar` | 1.16.5 이상 | 1.16.5, 1.20.1, 26.3 |
| `DamageBuzz-3.2.1-forge-1.12.2.jar` | 1.12.2 | 1.12.2 |

HapticDeck가 실행 중이 아니면 창 없이 자동으로 실행되고 게임과 함께 종료됩니다(Windows만). 먼저 HapticDeck 창을 열어 두면 그쪽을 사용합니다.

처음 사용할 때는 HapticDeck 창이 열리고 면책 사항이 표시됩니다. 동의할 때까지 장난감은 움직이지 않습니다(만 18세 이상만).

설정은 `config/damagebuzz.properties`입니다. 처음 실행할 때 설명과 함께 만들어지며, 게임 중에 수정해도 반영됩니다. 1.12.2 구버전의 설정을 이어받습니다. 설명은 PC의 언어(한·영·일·중·서·타갈로그어)로 작성됩니다.

## DamageCurl

jar 하나로 Spigot / Paper / Folia 1.8.8 이상을 지원합니다.

처음에는 아무에게도 반응하지 않습니다. 플레이어가 직접 `/damagecurl on`을 입력하면 반응합니다.

| 명령어(`/dc`도 가능) | 내용 |
| --- | --- |
| `on` / `off` | 내 피해에 반응할지 여부 |
| `player <이름> <true\|false>` | 다른 사람의 설정 |
| `power <1-10>` / `time <초>` | 세기 / 길이 |
| `mode <fixed\|scaled>` | 항상 같은 세기 / 피해가 클수록 강하게 |
| `url <주소>` | HapticDeck가 실행 중인 PC |
| `test` / `status` / `reload` | 세기 1로 시험 / 현재 설정 / `config.yml` 다시 읽기 |

응답은 플레이어 게임의 언어(한·영·일·중·서·타갈로그어)로 표시됩니다. `on`과 `off` 외에는 `damagecurl.admin` 권한(기본값은 OP)이 필요합니다.

서버와 HapticDeck가 다른 PC에 있으면 HapticDeck를 `--host 0.0.0.0`으로 실행하고 `url`을 `http://그 PC의 IP:4545/API/`로 설정하세요. API에는 인증이 없으므로 믿을 수 있는 네트워크에서만 사용하세요.

## 빌드

JDK 17 이상만 있으면 됩니다. Gradle은 필요 없습니다.

```powershell
..\build.ps1        # 먼저 HDVC-release-V3.exe 생성 (모드에 포함됨)
.\build.ps1 -Test   # dist\minecraft에 jar 생성
```

모드는 Minecraft 내부를 거의 참조하지 않습니다(`damagebuzz/core/.../Game.java`의 이름 4개뿐). 그래서 jar 하나로 많은 버전을 지원합니다.
