package com.lovespouse.damagebuzz;

import com.sun.net.httpserver.HttpServer;
import net.minecraft.client.Minecraft;

import java.io.File;
import java.net.InetSocketAddress;
import java.nio.file.Files;
import java.util.List;
import java.util.concurrent.BlockingQueue;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.TimeUnit;

public final class ModTest {
    static final BlockingQueue<String> SENT = new LinkedBlockingQueue<>();

    public static HttpServer server() throws Exception {
        HttpServer server = HttpServer.create(new InetSocketAddress("127.0.0.1", 0), 0);
        server.createContext("/", exchange -> {
            SENT.add(exchange.getRequestURI().getPath());
            exchange.sendResponseHeaders(200, -1);
            exchange.close();
        });
        server.start();
        return server;
    }

    static void same(Object expected, Object actual) {
        if (!expected.equals(actual)) throw new AssertionError("expected " + expected + " but got " + actual);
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
        File folder = Files.createTempDirectory("damagebuzz").toFile();
        HttpServer server = server();
        String url = "http://127.0.0.1:" + server.getAddress().getPort() + "/API/";

        // Settings of the old mod are taken over; edits apply without a restart.
        Files.write(new File(folder, "damagebuzz.cfg").toPath(), ("general {\n    S:backendUrl=" + url
            + "\n}\nstrength {\n    I:maxStrength=10\n    S:mode=SCALED\n    D:pulseSeconds=0.5\n}\ntransmitter {\n    S:path=C:\\a\\b.exe\n}\n").getBytes("UTF-8"));
        DamageBuzz mod = new DamageBuzz(folder);
        mod.loadConfig();
        Config config = new Config(folder);
        config.load();
        same(url, config.text("url"));
        same("C:/a/b.exe", config.text("transmitterPath"));
        same(2.0, config.number("minStrength", 0, 10));

        Object steve = new Object(), alex = new Object();
        mod.onHealth(steve, 20, 0);
        mod.onHealth(steve, 6, 1000);      // still joining: not a hit
        mod.onHealth(steve, 20, 1400);
        mod.onHealth(steve, 20, 2000);
        mod.onHealth(steve, 0.5f, 3000);   // 19.5 damage
        mod.onHealth(steve, 0.2f, 3100);   // within the cooldown
        mod.onHealth(alex, 20, 4000);      // respawned
        mod.onHealth(null, 0, 5000);
        mod.onHealth(alex, 1, 6000);
        same("/API/10-500ms", SENT.poll(5, TimeUnit.SECONDS));

        File file = new File(folder, "damagebuzz.properties");
        List<String> lines = Files.readAllLines(file.toPath());
        lines.replaceAll(l -> l.startsWith("mode=") ? "mode=rhythm" : l.startsWith("rhythm=") ? "rhythm=4" : l.startsWith("maxStrength=") ? "maxStrength=abc" : l);
        Files.write(file.toPath(), lines);
        file.setLastModified(System.currentTimeMillis() + 5000);
        config.reload();
        same(9.0, config.number("maxStrength", 0, 10)); // typo: default
        DamageBuzz second = new DamageBuzz(folder);
        second.loadConfig();
        second.onHealth(steve, 20, 0);
        second.onHealth(steve, 20, 2000);
        second.onHealth(steve, 19, 3000);
        same("/API/M4-500ms", SENT.poll(5, TimeUnit.SECONDS));
        same(true, SENT.isEmpty());

        // Finding the player by the names of a real version.
        Game game = Game.find(ModTest.class.getClassLoader());
        same(false, game.onGameThread(() -> { }));
        Minecraft.current = new Minecraft();
        Minecraft.current.field_71439_g = new Minecraft.Entity();
        float[] seen = {0};
        same(true, game.onGameThread(() -> {
            try {
                seen[0] = game.health(game.player());
            } catch (ReflectiveOperationException e) {
                throw new AssertionError(e);
            }
        }));
        same(20f, seen[0]);
        server.stop(0);
        String[] all = {"ja", "en", "zh", "ko", "es", "tl"};
        for (String[] x : new String[][] {{"ja_jp", "ja"}, {"zh_cn", "zh"}, {"fil_ph", "tl"}, {"tl", "tl"}, {"fi_fi", "en"}, {"", "en"}, {null, "en"}})
            same(x[1], com.lovespouse.common.Texts.pick(x[0], all));
        System.out.println("ModTest OK");
    }
}
