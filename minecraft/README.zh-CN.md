# Minecraft 联动

[English](README.md) | [日本語](README.ja.md) | **简体中文** | [한국어](README.ko.md) | [Español](README.es.md) | [Tagalog](README.tl.md)

受到伤害时，HapticDeck 玩具会振动。

| | 安装位置 | 适用场景 |
| --- | --- | --- |
| **DamageBuzz** (Mod) | 自己的 Minecraft 的 `mods` | 通常选择这个。单人游戏和任何服务器都能使用 |
| **DamageCurl** (插件) | 服务器的 `plugins` | 由服务器选择对哪些玩家作出反应 |

如果两个都安装，每次受伤会反应两次。

从 [Releases](https://github.com/HackShiitake/HapticDeck-Vibration-Controller/releases)（3.1.0 或更高版本）下载 jar，或[自行构建](#构建)到 `dist\minecraft`。

## DamageBuzz

只安装一个与加载器对应的 jar。不需要其他前置 Mod（也不需要 Fabric API）。

| 文件 | 支持版本 | 已实际启动确认的版本 |
| --- | --- | --- |
| `DamageBuzz-3.1.2-fabric.jar` | 1.14 及以后 | 26.1.2 |
| `DamageBuzz-3.1.2-neoforge.jar` | 1.20.5 及以后 | 1.21.1, 26.3 |
| `DamageBuzz-3.1.2-forge.jar` | 1.16.5 及以后 | 1.16.5, 1.20.1, 26.3 |
| `DamageBuzz-3.1.2-forge-1.12.2.jar` | 1.12.2 | 1.12.2 |

如果 HapticDeck 未运行，会在后台自动启动，并随游戏一起结束（仅限 Windows）。如果先打开 HapticDeck 窗口，则会使用该窗口。

首次使用时，会打开 HapticDeck 窗口并显示免责声明。同意之前玩具不会动作（仅限年满18岁）。

设置文件是 `config/damagebuzz.properties`，首次启动时会连同说明一起生成，游戏运行时修改也会生效。会继承 1.12.2 旧版的设置。 说明使用电脑的语言（中、英、日、韩、西、他加禄语）。

## DamageCurl

一个 jar 支持 Spigot / Paper / Folia 1.8.8 及以后。

默认不对任何人作出反应。玩家自己输入 `/damagecurl on` 后才会启用。

| 命令（也可用 `/dc`） | 内容 |
| --- | --- |
| `on` / `off` | 是否对自己受到的伤害作出反应 |
| `player <名字> <true\|false>` | 设置其他人 |
| `power <1-10>` / `time <秒>` | 强度 / 时长 |
| `mode <fixed\|scaled>` | 强度固定 / 伤害越大越强 |
| `url <地址>` | 运行 HapticDeck 的电脑 |
| `test` / `status` / `reload` | 以强度 1 测试 / 当前设置 / 重新读取 `config.yml` |

回复使用玩家游戏的语言（中、英、日、韩、西、他加禄语）。除 `on` 和 `off` 外都需要 `damagecurl.admin` 权限（默认为 OP）。

如果服务器和 HapticDeck 在不同的电脑上，请用 `--host 0.0.0.0` 启动 HapticDeck，并将 `url` 设为 `http://该电脑的IP:4545/API/`。API 没有身份验证，请仅在可信网络中使用。

## 构建

只需要 JDK 17 或更高版本，不需要 Gradle。

```powershell
..\build.ps1        # 先生成 HDVC-release-V3.exe（会内置到 Mod 中）
.\build.ps1 -Test   # 在 dist\minecraft 生成 jar
```

Mod 几乎不访问 Minecraft 的内部（只有 `damagebuzz/core/.../Game.java` 中的 4 个名称），因此一个 jar 就能支持许多版本。
