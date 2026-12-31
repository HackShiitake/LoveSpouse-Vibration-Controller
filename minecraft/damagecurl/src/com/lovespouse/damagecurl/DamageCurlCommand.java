package com.lovespouse.damagecurl;

import com.lovespouse.common.Texts;
import com.lovespouse.common.VibrationApi;
import org.bukkit.command.Command;
import org.bukkit.command.CommandSender;
import org.bukkit.command.TabExecutor;
import org.bukkit.entity.Player;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Locale;

final class DamageCurlCommand implements TabExecutor {
    private static final String PREFIX = "§d[DamageCurl]§r ", ADMIN = "damagecurl.admin";
    private static final List<String> OWN = Arrays.asList("on", "off"),
        ALL = Arrays.asList("on", "off", "player", "power", "time", "mode", "url", "test", "status", "reload");

    private final Settings settings;
    private final VibrationApi api;
    private final Runnable reload;

    DamageCurlCommand(Settings settings, VibrationApi api, Runnable reload) {
        this.settings = settings;
        this.api = api;
        this.reload = reload;
    }

    @Override
    public boolean onCommand(CommandSender sender, Command command, String label, String[] args) {
        sender.sendMessage(PREFIX + run(sender, args));
        return true;
    }

    private String run(CommandSender sender, String[] args) {
        String action = args.length == 0 ? "" : args[0].toLowerCase(Locale.ROOT);
        String value = args.length > 1 ? args[1] : null;
        boolean admin = sender.hasPermission(ADMIN);

        // "player <own name> true|false" is how 2.0 let players choose for themselves.
        boolean self = action.equals("player") && args.length == 3 && args[1].equalsIgnoreCase(sender.getName());
        if (OWN.contains(action)) {
            if (!(sender instanceof Player)) return text(sender,
                    "ゲーム内で使ってください。コンソールでは: player <名前> <true|false>",
                    "Use this in the game. In the console: player <name> <true|false>",
                    "请在游戏内使用。控制台请用: player <名字> <true|false>",
                    "게임 안에서 사용하세요. 콘솔에서는: player <이름> <true|false>",
                    "Úsalo dentro del juego. En la consola: player <nombre> <true|false>", "Gamitin ito sa loob ng laro. Sa console: player <pangalan> <true|false>");
            return enable(sender, sender.getName(), action.equals("on"));
        }
        if (!admin && !(self && sender instanceof Player)) return text(sender,
                    "/damagecurl on か off で、自分のダメージに反応させるか選べます。",
                    "Use /damagecurl on or off to choose whether your damage triggers it.",
                    "使用 /damagecurl on 或 off 选择是否对自己受到的伤害作出反应。",
                    "/damagecurl on 또는 off로 내 피해에 반응할지 선택할 수 있습니다.",
                    "Usa /damagecurl on u off para elegir si reacciona a tu daño.", "Gamitin ang /damagecurl on o off para piliin kung tutugon ito sa damage mo.");

        try {
            switch (action) {
                case "player":
                    if (args.length != 3 || !args[2].matches("(?i)true|false")) return text(sender,
                    "使い方: player <名前> <true|false>",
                    "Usage: player <name> <true|false>",
                    "用法: player <名字> <true|false>",
                    "사용법: player <이름> <true|false>",
                    "Uso: player <nombre> <true|false>", "Paggamit: player <pangalan> <true|false>");
                    return enable(sender, args[1], Boolean.parseBoolean(args[2]));
                case "power":
                    if (value == null) return text(sender,
                    "使い方: power <1-10>",
                    "Usage: power <1-10>",
                    "用法: power <1-10>",
                    "사용법: power <1-10>",
                    "Uso: power <1-10>", "Paggamit: power <1-10>");
                    settings.setPower(Integer.parseInt(value));
                    return text(sender,
                    "強さを{}にしました。",
                    "Strength set to {}.",
                    "强度已设为 {}。",
                    "세기를 {}(으)로 설정했습니다.",
                    "Intensidad: {}.", "Itinakda ang lakas sa {}.").replace("{}", String.valueOf(settings.power()));
                case "time":
                    if (value == null) return text(sender,
                    "使い方: time <秒>",
                    "Usage: time <seconds>",
                    "用法: time <秒>",
                    "사용법: time <초>",
                    "Uso: time <segundos>", "Paggamit: time <segundo>");
                    settings.setSeconds(Double.parseDouble(value));
                    return text(sender,
                    "長さを{}秒にしました。",
                    "Length set to {} s.",
                    "时长已设为 {} 秒。",
                    "길이를 {}초로 설정했습니다.",
                    "Duración: {} s.", "Itinakda ang tagal sa {} s.").replace("{}", String.valueOf(settings.seconds()));
                case "mode":
                    if (value == null || !value.matches("(?i)fixed|scaled")) return text(sender,
                    "使い方: mode <fixed|scaled>（scaledはダメージが大きいほど強くなります）",
                    "Usage: mode <fixed|scaled> (scaled: more damage, more strength)",
                    "用法: mode <fixed|scaled>（scaled 表示伤害越大越强）",
                    "사용법: mode <fixed|scaled>(scaled는 피해가 클수록 강해집니다)",
                    "Uso: mode <fixed|scaled> (scaled: a más daño, más intensidad)", "Paggamit: mode <fixed|scaled> (scaled: mas malaking damage, mas malakas)");
                    settings.setScaled(value.equalsIgnoreCase("scaled"));
                    return settings.scaled() ? text(sender,
                    "ダメージが大きいほど強くします。",
                    "More damage now means more strength.",
                    "伤害越大，强度越高。",
                    "피해가 클수록 강해집니다.",
                    "A más daño, más intensidad.", "Mas malakas na ngayon kapag mas malaki ang damage.") : text(sender,
                    "いつも同じ強さにします。",
                    "The strength is now always the same.",
                    "强度将保持不变。",
                    "항상 같은 세기로 작동합니다.",
                    "La intensidad será siempre la misma.", "Laging pareho na ang lakas.");
                case "url":
                    if (value == null || !settings.setUrl(value)) return text(sender,
                    "使い方: url <http://…/API/>",
                    "Usage: url <http://…/API/>",
                    "用法: url <http://…/API/>",
                    "사용법: url <http://…/API/>",
                    "Uso: url <http://…/API/>", "Paggamit: url <http://…/API/>");
                    return text(sender,
                    "送信先を{}にしました。",
                    "Now sending to {}.",
                    "发送目标已设为 {}。",
                    "전송 대상을 {}(으)로 설정했습니다.",
                    "Ahora se envía a {}.", "Ipapadala na ngayon sa {}.").replace("{}", String.valueOf(settings.url()));
                case "test":
                    api.pulse(1, settings.seconds());
                    return text(sender,
                    "強さ1を送りました。届かないときはサーバーのログに理由が出ます。",
                    "Sent strength 1. If nothing happens, the server log says why.",
                    "已发送强度1。如无反应，请查看服务器日志中的原因。",
                    "세기 1을 보냈습니다. 반응이 없으면 서버 로그에 이유가 나옵니다.",
                    "Enviada intensidad 1. Si no pasa nada, el registro del servidor dice por qué.", "Ipinadala ang lakas 1. Kung walang nangyari, nasa log ng server ang dahilan.");
                case "reload":
                    reload.run();
                    return text(sender,
                    "設定を読み込み直しました。",
                    "Settings reloaded.",
                    "设置已重新加载。",
                    "설정을 다시 불러왔습니다.",
                    "Ajustes recargados.", "Na-reload ang mga setting.");
                case "status":
                    return settings.describe() + text(sender, "\n有効: ", "\nEnabled for: ", "\n已启用: ", "\n사용 중: ", "\nActivado para: ", "\nNaka-on para kay: ")
                        + (settings.players().isEmpty() ? "-" : String.join(", ", settings.players()));
                default:
                    return text(sender, "使い方", "Usage", "用法", "사용법", "Uso", "Paggamit") + ": /damagecurl <" + String.join("|", ALL) + ">";
            }
        } catch (NumberFormatException e) {
            return text(sender,
                    "数字を入れてください。",
                    "Enter a number.",
                    "请输入数字。",
                    "숫자를 입력하세요.",
                    "Escribe un número.", "Maglagay ng numero.");
        }
    }

    private String enable(CommandSender sender, String player, boolean enabled) {
        settings.setEnabled(player, enabled);
        return (enabled
            ? text(sender, "{}のダメージに反応します。", "Reacting to damage taken by {}.", "将对 {} 受到的伤害作出反应。", "{} 님의 피해에 반응합니다.", "Reacciona al daño de {}.", "Tutugon sa damage ni {}.")
            : text(sender, "{}のダメージには反応しません。", "No longer reacting to damage taken by {}.", "不再对 {} 受到的伤害作出反应。", "{} 님의 피해에 반응하지 않습니다.", "Ya no reacciona al daño de {}.", "Hindi na tutugon sa damage ni {}."))
            .replace("{}", player);
    }

    /** In the language of the player's game, or of the server for the console. */
    private static String text(CommandSender sender, String... translations) {
        String locale = Locale.getDefault().getLanguage();
        if (sender instanceof Player) {
            try {
                locale = (String) Player.class.getMethod("getLocale").invoke(sender); // 1.12 and newer
            } catch (ReflectiveOperationException | RuntimeException old) {
                try {
                    locale = ((Player) sender).spigot().getLocale();
                } catch (RuntimeException | LinkageError unknown) {
                    // keep the language of the server
                }
            }
        }
        return Texts.pick(locale, translations);
    }

    @Override
    public List<String> onTabComplete(CommandSender sender, Command command, String alias, String[] args) {
        boolean admin = sender.hasPermission(ADMIN);
        if (args.length == 1) return matching(admin ? ALL : OWN, args[0]);
        if (!admin) return Collections.emptyList();
        String action = args[0].toLowerCase(Locale.ROOT);
        if (args.length == 2) {
            switch (action) {
                case "player":
                    return null; // the server suggests online players
                case "power":
                    return matching(Arrays.asList("1", "2", "3", "4", "5", "6", "7", "8", "9", "10"), args[1]);
                case "time":
                    return matching(Arrays.asList("0.2", "0.4", "0.8", "1.5"), args[1]);
                case "mode":
                    return matching(Arrays.asList("fixed", "scaled"), args[1]);
                default:
                    return Collections.emptyList();
            }
        }
        return args.length == 3 && action.equals("player") ? matching(Arrays.asList("true", "false"), args[2]) : Collections.<String>emptyList();
    }

    private static List<String> matching(List<String> values, String typed) {
        List<String> found = new ArrayList<>();
        for (String value : values) if (value.startsWith(typed.toLowerCase(Locale.ROOT))) found.add(value);
        return found;
    }
}
