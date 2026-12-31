package com.lovespouse.damagecurl;

import com.lovespouse.common.VibrationApi;
import com.sun.net.httpserver.HttpServer;
import org.bukkit.configuration.file.YamlConfiguration;
import org.bukkit.entity.Player;
import org.bukkit.event.entity.EntityDamageEvent;

import java.lang.reflect.Proxy;
import java.net.InetSocketAddress;
import java.util.Arrays;
import java.util.Collections;
import java.util.concurrent.BlockingQueue;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.TimeUnit;

/** Runs the plugin's own classes on whichever Bukkit API is on the class path. */
public final class PluginTest {
    static String said;

    static Player player(String name, boolean admin) {
        return (Player) Proxy.newProxyInstance(PluginTest.class.getClassLoader(), new Class<?>[] {Player.class}, (p, m, a) -> {
            switch (m.getName()) {
                case "getName": return name;
                case "hasPermission": return admin;
                case "getLocale": return "es_es"; // 1.12 and newer; older servers answer in their own language
                case "sendMessage": said = String.valueOf(a[0]); return null;
                default: throw new UnsupportedOperationException(m.toString());
            }
        });
    }

    static void same(Object expected, Object actual) {
        if (!expected.equals(actual)) throw new AssertionError("expected " + expected + " but got " + actual);
    }

    static EntityDamageEvent hit(Player player, double damage) throws Exception {
        try {
            return EntityDamageEvent.class.getConstructor(org.bukkit.entity.Entity.class, EntityDamageEvent.DamageCause.class, double.class)
                .newInstance(player, EntityDamageEvent.DamageCause.FALL, damage);
        } catch (ReflectiveOperationException e) { // newer servers want a damage source
            Class<?> source = Class.forName("org.bukkit.damage.DamageSource");
            return EntityDamageEvent.class.getConstructor(org.bukkit.entity.Entity.class, EntityDamageEvent.DamageCause.class, source, double.class)
                .newInstance(player, EntityDamageEvent.DamageCause.FALL,
                    Proxy.newProxyInstance(PluginTest.class.getClassLoader(), new Class<?>[] {source}, (p, m, a) -> null), damage);
        }
    }

    public static void main(String[] args) {
        try {
            run();
            System.exit(0);
        } catch (Throwable e) {
            e.printStackTrace();
            System.exit(1); // the test server's thread would keep the process alive
        }
    }

    static void run() throws Exception {
        BlockingQueue<String> sent = new LinkedBlockingQueue<>();
        HttpServer server = HttpServer.create(new InetSocketAddress("127.0.0.1", 0), 0);
        server.createContext("/", x -> {
            sent.add(x.getRequestURI().getPath());
            x.sendResponseHeaders(200, -1);
            x.close();
        });
        server.start();
        String url = "http://127.0.0.1:" + server.getAddress().getPort() + "/API";

        YamlConfiguration config = new YamlConfiguration(); // the layout of 2.0
        config.set("server.power", 6);
        config.set("server.time", 0.4);
        config.set("server.cooldown-ms", 0);
        config.set("players.Steve", true);
        config.set("players.Alex", false);
        Settings settings = new Settings(config, () -> { });
        VibrationApi api = new VibrationApi(settings::url, s -> { throw new AssertionError(s); });
        DamageCurlCommand command = new DamageCurlCommand(settings, api, () -> { });
        DamageCurlPlugin.DamageListener listener = new DamageCurlPlugin.DamageListener(settings, api);
        Player steve = player("Steve", false), alex = player("alex", false), op = player("Op", true);
        same(Collections.singletonList("Steve"), config.getStringList("enabled-players"));
        same(false, config.contains("players"));

        command.onCommand(op, null, "dc", new String[] {"url", "file:///etc"});
        same(Settings.DEFAULT_URL, settings.url());
        command.onCommand(alex, null, "dc", new String[] {"url", url});
        same(Settings.DEFAULT_URL, settings.url());
        command.onCommand(op, null, "dc", new String[] {"url", url});
        same(url + "/", settings.url());

        listener.onDamage(hit(steve, 3));
        same("/API/6-400ms", sent.poll(5, TimeUnit.SECONDS));
        listener.onDamage(hit(alex, 3));
        listener.onDamage(hit(steve, 0));
        command.onCommand(alex, null, "dc", new String[] {"player", "Steve", "false"});
        same(true, settings.isEnabled("Steve"));
        command.onCommand(alex, null, "dc", new String[] {"player", "Alex", "true"}); // 2.0 style, own name
        same(true, settings.isEnabled("ALEX"));
        command.onCommand(alex, null, "dc", new String[] {"off"});
        same(false, settings.isEnabled("alex"));
        command.onCommand(player(".Bedrock.Name", false), null, "dc", new String[] {"on"});
        same(true, config.getStringList("enabled-players").contains(".Bedrock.Name"));

        command.onCommand(op, null, "dc", new String[] {"mode", "scaled"});
        command.onCommand(op, null, "dc", new String[] {"power", "99"});
        command.onCommand(op, null, "dc", new String[] {"power", "x"});
        listener.onDamage(hit(steve, 20));
        same("/API/10-400ms", sent.poll(5, TimeUnit.SECONDS));
        command.onCommand(op, null, "dc", new String[] {"status"});
        same(true, said.contains("Steve"));
        boolean tellsLanguage = java.util.Arrays.stream(Player.class.getMethods()).anyMatch(m -> m.getName().equals("getLocale"));
        if (tellsLanguage) same(true, said.contains("Activado para"));
        same(Arrays.asList("on", "off"), command.onTabComplete(steve, null, "dc", new String[] {"o"}));
        same(Collections.emptyList(), command.onTabComplete(steve, null, "dc", new String[] {"url", ""}));
        same(true, sent.isEmpty());
        server.stop(0);
        api.close();
        System.out.println("PluginTest OK");
    }
}
