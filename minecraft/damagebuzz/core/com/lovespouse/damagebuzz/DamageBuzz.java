package com.lovespouse.damagebuzz;

import com.lovespouse.common.Strength;
import com.lovespouse.common.VibrationApi;

import java.io.File;
import java.util.concurrent.atomic.AtomicBoolean;

/** Vibrates when you take damage. Shared by every loader; each one only calls {@link #start}. */
public final class DamageBuzz {
    private static final int TICK_MS = 50;
    private static final AtomicBoolean STARTED = new AtomicBoolean();

    private final Config config;
    private final File folder;
    private final VibrationApi api;
    private final HitDetector detector = new HitDetector();
    private final AtomicBoolean waiting = new AtomicBoolean();
    private volatile boolean broken;
    private long lastHit = Long.MIN_VALUE / 2;

    DamageBuzz(File folder) {
        this.folder = folder;
        this.config = new Config(folder);
        this.api = new VibrationApi(() -> config.text("url"), DamageBuzz::log);
    }

    public static void start() {
        if (!STARTED.compareAndSet(false, true)) return;
        Thread thread = new Thread(() -> new DamageBuzz(new File("config")).run(), "damagebuzz");
        thread.setDaemon(true);
        thread.start();
    }

    static void log(String message) {
        System.out.println("[DamageBuzz] " + message);
    }

    private void run() {
        try {
            Game game = Game.find(DamageBuzz.class.getClassLoader());
            if (game == null) {
                log("This is a dedicated server; DamageBuzz only works on the client.");
                return;
            }
            config.load();
            Transmitter.startIfNeeded(config, folder, api);
            boolean ready = false;
            for (int tick = 0; !broken; tick++) {
                Thread.sleep(TICK_MS);
                if (tick % 20 == 0) reload();
                // At most one check is queued, however long the game thread is busy.
                if (!waiting.compareAndSet(false, true)) continue;
                boolean queued = game.onGameThread(() -> check(game));
                if (!queued) waiting.set(false);
                else if (!ready) {
                    ready = true;
                    log("Ready.");
                }
            }
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
        } catch (Exception | LinkageError e) {
            log("Stopped: " + e);
        }
    }

    private void reload() {
        try {
            config.reload();
        } catch (Exception e) {
            log("Keeping the previous settings: " + e);
        }
    }

    private void check(Game game) {
        try {
            Object player = game.player();
            onHealth(player, player == null ? 0 : game.health(player), System.nanoTime() / 1_000_000);
        } catch (Exception | LinkageError e) {
            broken = true;
            log("Stopped: " + e);
        } finally {
            waiting.set(false);
        }
    }

    void onHealth(Object player, float health, long now) {
        float damage = detector.sample(player, health, now);
        if (damage <= 0 || !config.flag("enabled") || now - lastHit < config.number("cooldownMs", 0, 60000)) return;
        lastHit = now;
        double seconds = config.number("seconds", 0.05, 60);
        switch (config.text("mode").toUpperCase(java.util.Locale.ROOT)) {
            case "RHYTHM":
                api.rhythm((int) config.number("rhythm", 1, 9), seconds);
                break;
            case "FIXED":
                pulse((int) config.number("fixedStrength", 0, 10), seconds);
                break;
            default:
                pulse(Strength.scaled(damage, (int) config.number("minStrength", 0, 10), (int) config.number("maxStrength", 0, 10),
                    config.number("damageForMax", 0.1, 10000)), seconds);
        }
    }

    private void pulse(int strength, double seconds) {
        if (strength > 0) api.pulse(strength, seconds); // 0 would stop whatever else is playing
    }

    void loadConfig() throws java.io.IOException {
        config.load();
    }
}
