# Minecraft連携

[English](README.md) | **日本語** | [简体中文](README.zh-CN.md) | [한국어](README.ko.md) | [Español](README.es.md) | [Tagalog](README.tl.md)

ダメージを受けると、玩具が振動します。

| | どこに入れる | 使いどころ |
| --- | --- | --- |
| **DamageBuzz**（Mod） | 自分のMinecraftの`mods` | ふつうはこちら。1人用でも、どのサーバーでも動く |
| **DamageCurl**（プラグイン） | サーバーの`plugins` | サーバー側で、対象のプレイヤーを選んで動かす |

両方入れると、1回のダメージに2回反応します。

jarは[Releases](https://github.com/HackShiitake/HapticDeck-Vibration-Controller/releases)の3.1.0以降から入手するか、[ビルド](#ビルド)すると`dist\minecraft`にできます。

## DamageBuzz

自分のローダーに合うjarを1つだけ入れます。ほかの前提Modはいりません（Fabric APIも不要）。

| ファイル | 対応バージョン | 起動を確認した版 |
| --- | --- | --- |
| `DamageBuzz-3.1.2-fabric.jar` | 1.14 以降 | 26.1.2 |
| `DamageBuzz-3.1.2-neoforge.jar` | 1.20.5 以降 | 1.21.1、26.3 |
| `DamageBuzz-3.1.2-forge.jar` | 1.16.5 以降 | 1.16.5、1.20.1、26.3 |
| `DamageBuzz-3.1.2-forge-1.12.2.jar` | 1.12.2 | 1.12.2 |

HapticDeckが起動していなければ、画面なしで自動的に起動し、ゲームと一緒に終わります（Windowsのみ）。先にHapticDeckの画面を開いておくと、そちらを使います。

初めて使うときは、HapticDeckの画面が開いて免責事項が表示されます。同意するまで玩具は動きません（18歳以上のみ）。

設定は`config/damagebuzz.properties`です。初回起動時に説明つきで作られ、ゲーム中に書き換えても反映されます。1.12.2の旧版の設定は引き継ぎます。説明はPCの言語（日・英・中・韓・西・タガログ語）で書かれます。

## DamageCurl

Spigot / Paper / Folia の 1.8.8 以降に、1つのjarで対応します。

最初は誰にも反応しません。プレイヤーが自分で`/damagecurl on`にすると反応します。

| コマンド（`/dc`でも可） | 内容 |
| --- | --- |
| `on` / `off` | 自分のダメージに反応させるか |
| `player <名前> <true\|false>` | ほかの人の設定 |
| `power <1-10>` / `time <秒>` | 強さ / 長さ |
| `mode <fixed\|scaled>` | いつも同じ強さ / ダメージが大きいほど強い |
| `url <アドレス>` | HapticDeckを開いているPC |
| `test` / `status` / `reload` | 強さ1で試す / 今の設定 / `config.yml`を読み直す |

返事は、プレイヤーのゲームの言語（日・英・中・韓・西・タガログ語）で表示されます。`on`と`off`以外には`damagecurl.admin`権限（初期設定はOP）が必要です。

サーバーとHapticDeckが別のPCのときは、HapticDeckを`--host 0.0.0.0`で起動し、`url`を`http://そのPCのIP:4545/API/`にします。APIには認証がないので、信頼できるネットワークだけで使ってください。

## ビルド

JDK 17以降だけで作れます。Gradleはいりません。

```powershell
..\build.ps1        # 先にHDVC-release-V3.exeを作る（Modに同梱される）
.\build.ps1 -Test   # dist\minecraft にjarを作る
```

Modは、Minecraftの内部をほとんど参照しません（`damagebuzz/core/.../Game.java`の4つの名前だけ）。そのため、1つのjarで多くのバージョンに対応できます。
