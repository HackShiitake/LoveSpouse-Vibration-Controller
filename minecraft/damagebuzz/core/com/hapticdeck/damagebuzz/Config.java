package com.hapticdeck.damagebuzz;

import com.hapticdeck.common.Texts;

import java.io.File;
import java.io.IOException;
import java.io.Reader;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.Arrays;
import java.util.Locale;
import java.util.Properties;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** config/damagebuzz.properties. Edits are picked up while the game is running. */
final class Config {
    private static final String[][] ENTRIES = {
        {"enabled", "true", "falseにすると無効",
            "false turns the mod off", "false 表示禁用", "false이면 끔", "false desactiva el mod", "false = naka-off ang mod"},
        {"mode", "SCALED", "SCALED=ダメージが大きいほど強い / FIXED=いつも同じ強さ / RHYTHM=内蔵リズム",
            "SCALED = stronger with more damage / FIXED = always the same / RHYTHM = built-in rhythm", "SCALED=伤害越大越强 / FIXED=强度固定 / RHYTHM=内置节奏", "SCALED=피해가 클수록 강하게 / FIXED=항상 같은 세기 / RHYTHM=내장 리듬", "SCALED = más fuerte con más daño / FIXED = siempre igual / RHYTHM = ritmo integrado", "SCALED = mas malakas kapag mas malaki ang damage / FIXED = laging pareho / RHYTHM = built-in na ritmo"},
        {"minStrength", "2", "SCALED: いちばん弱い強さ（0-10）",
            "SCALED: weakest strength (0-10)", "SCALED: 最弱强度（0-10）", "SCALED: 가장 약한 세기(0-10)", "SCALED: intensidad mínima (0-10)", "SCALED: pinakamahinang lakas (0-10)"},
        {"maxStrength", "9", "SCALED: いちばん強い強さ（0-10）",
            "SCALED: strongest strength (0-10)", "SCALED: 最强强度（0-10）", "SCALED: 가장 강한 세기(0-10)", "SCALED: intensidad máxima (0-10)", "SCALED: pinakamalakas (0-10)"},
        {"damageForMax", "20.0", "SCALED: 最大の強さになるダメージ（2=ハート1個）",
            "SCALED: damage that gives the strongest strength (2 = one heart)", "SCALED: 达到最强强度所需的伤害（2=1颗心）", "SCALED: 최대 세기가 되는 피해량(2=하트 1개)", "SCALED: daño que da la intensidad máxima (2 = un corazón)", "SCALED: damage na katumbas ng pinakamalakas (2 = isang puso)"},
        {"fixedStrength", "6", "FIXED: 強さ（0-10）",
            "FIXED: strength (0-10)", "FIXED: 强度（0-10）", "FIXED: 세기(0-10)", "FIXED: intensidad (0-10)", "FIXED: lakas (0-10)"},
        {"rhythm", "1", "RHYTHM: 1=鼓動 2=ウェーブ 3=跳躍 4=絡みつき 5=クライマックス 6=海の波 7=ダンス 8=うねり 9=チャチャ（強さは変えられません）",
            "RHYTHM: 1=Heartbeat 2=Wave 3=Leap 4=Entwine 5=Climax 6=Sea wave 7=Dance 8=Surge 9=Cha-cha (strength cannot be changed)", "RHYTHM: 1=心跳 2=波动 3=跳跃 4=缠绕 5=高潮 6=海浪 7=舞动 8=涌动 9=恰恰（无法调节强度）", "RHYTHM: 1=심장 박동 2=웨이브 3=도약 4=휘감기 5=클라이맥스 6=파도 7=댄스 8=너울 9=차차(세기는 바꿀 수 없음)", "RHYTHM: 1=Latido 2=Onda 3=Salto 4=Abrazo 5=Clímax 6=Oleaje 7=Baile 8=Marea 9=Chachachá (la intensidad no se puede cambiar)", "RHYTHM: 1=Tibok ng puso 2=Wave 3=Talon 4=Yakap 5=Climax 6=Alon sa dagat 7=Sayaw 8=Daluyong 9=Cha-cha (hindi mababago ang lakas)"},
        {"seconds", "0.6", "1回の長さ（秒、0.05-60）",
            "length of one vibration (seconds, 0.05-60)", "每次振动的时长（秒，0.05-60）", "한 번의 길이(초, 0.05-60)", "duración de cada vibración (segundos, 0.05-60)", "tagal ng isang vibration (segundo, 0.05-60)"},
        {"cooldownMs", "250", "次に反応するまでの間隔（ミリ秒）",
            "pause before the next reaction (milliseconds)", "两次反应的最小间隔（毫秒）", "다음 반응까지의 간격(밀리초)", "pausa hasta la siguiente reacción (milisegundos)", "pagitan bago ang susunod na reaksyon (millisecond)"},
        {"url", "http://127.0.0.1:4545/API/", "HapticDeckのAPI",
            "HapticDeck API", "HapticDeck 的 API", "HapticDeck의 API", "API de HapticDeck", "API ng HapticDeck"},
        {"autoStart", "true", "HapticDeckが起動していなければ、画面なしで自動起動する",
            "start HapticDeck without a window when it is not running", "HapticDeck 未运行时，在后台自动启动", "HapticDeck가 실행 중이 아니면 창 없이 자동 실행", "iniciar HapticDeck sin ventana si no está abierto", "buksan ang HapticDeck nang walang window kapag hindi ito tumatakbo"},
        {"transmitterPath", "", "HapticDeck.exeの場所。空欄なら同梱のものを使う。区切りは / で書く",
            "path of HapticDeck.exe; empty = use the bundled one. Write / as the separator", "HapticDeck.exe 的位置。留空则使用内置版本。路径分隔符请写 /", "HapticDeck.exe의 위치. 비워 두면 포함된 것을 사용. 구분자는 /로 작성", "ruta de HapticDeck.exe; vacío = usar el incluido. Escribe / como separador", "lokasyon ng HapticDeck.exe; blangko = gamitin ang kasama. Gamitin ang / na pang-hiwalay"},
    };

    private final File file;
    private long stamp = -1;
    private volatile Properties values = new Properties();

    Config(File folder) {
        file = new File(folder, "damagebuzz.properties");
    }

    /** Creates the file when missing, taking over the settings of the old 1.12.2 mod. */
    void load() throws IOException {
        if (!file.isFile()) {
            String language = Locale.getDefault().getLanguage();
            Properties old = readForgeCfg(new File(file.getParentFile(), "damagebuzz.cfg"));
            StringBuilder text = new StringBuilder("# ").append(Texts.pick(language,
                "DamageBuzz の設定。ゲーム中に書き換えても反映されます。",
                "DamageBuzz settings. Changes apply while the game is running.",
                "DamageBuzz 设置。游戏运行时修改也会生效。",
                "DamageBuzz 설정. 게임 중에 수정해도 반영됩니다.",
                "Ajustes de DamageBuzz. Los cambios se aplican con el juego abierto.",
                "Mga setting ng DamageBuzz. Nagkakabisa ang mga pagbabago kahit bukas ang laro.")).append('\n');
            for (String[] entry : ENTRIES) {
                text.append("\n# ").append(Texts.pick(language, Arrays.copyOfRange(entry, 2, entry.length))).append('\n')
                    .append(entry[0]).append('=').append(old.getProperty(entry[0], entry[1]).replace('\\', '/')).append('\n');
            }
            Files.createDirectories(file.getParentFile().toPath());
            Files.write(file.toPath(), text.toString().getBytes(StandardCharsets.UTF_8));
        }
        reload();
    }

    void reload() throws IOException {
        long now = file.lastModified();
        if (now == stamp || now == 0) return;
        Properties read = new Properties();
        try (Reader reader = Files.newBufferedReader(file.toPath(), StandardCharsets.UTF_8)) {
            read.load(reader);
        } catch (IllegalArgumentException e) {
            throw new IOException(e.getMessage(), e);
        }
        values = read;
        stamp = now;
    }

    private static Properties readForgeCfg(File cfg) throws IOException {
        Properties old = new Properties();
        if (!cfg.isFile()) return old;
        Pattern line = Pattern.compile("\\s*[BSDI]:\"?(\\w+)\"?=(.*)");
        for (String s : Files.readAllLines(cfg.toPath(), StandardCharsets.UTF_8)) {
            Matcher m = line.matcher(s);
            if (m.matches()) old.setProperty(m.group(1), m.group(2).trim());
        }
        rename(old, "backendUrl", "url");
        rename(old, "pulseSeconds", "seconds");
        rename(old, "path", "transmitterPath");
        return old;
    }

    private static void rename(Properties p, String from, String to) {
        if (p.getProperty(from) != null) p.setProperty(to, p.getProperty(from));
    }

    String text(String key) {
        String value = values.getProperty(key);
        if (value != null) return value.trim();
        for (String[] entry : ENTRIES) if (entry[0].equals(key)) return entry[1];
        throw new IllegalArgumentException(key);
    }

    boolean flag(String key) {
        return Boolean.parseBoolean(text(key));
    }

    /** A typo falls back to the default instead of breaking the game. */
    double number(String key, double min, double max) {
        double value;
        try {
            value = Double.parseDouble(text(key));
        } catch (NumberFormatException e) {
            value = Double.NaN;
        }
        if (Double.isNaN(value)) for (String[] entry : ENTRIES) if (entry[0].equals(key)) value = Double.parseDouble(entry[1]);
        return Math.max(min, Math.min(max, value));
    }
}
