package com.lovespouse.damagecurl;

import org.bukkit.configuration.ConfigurationSection;
import org.bukkit.configuration.file.FileConfiguration;

import java.net.URI;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.Set;
import java.util.concurrent.ConcurrentSkipListSet;

/** config.yml, including the layouts of older versions. Damage events may read it from any thread. */
final class Settings {
    static final String DEFAULT_URL = "http://127.0.0.1:4545/API/";

    private final Runnable save;
    private FileConfiguration config;
    private final Set<String> players = new ConcurrentSkipListSet<>(String.CASE_INSENSITIVE_ORDER);
    private volatile String url;
    private volatile int power, cooldownMs;
    private volatile double seconds, damageForMax;
    private volatile boolean scaled;

    Settings(FileConfiguration config, Runnable save) {
        this.save = save;
        read(config);
        write();
    }

    void read(FileConfiguration from) {
        config = from;
        url = from.getString("server.url", from.getString("url", DEFAULT_URL));
        power = clamp(from.getInt("server.power", from.getInt("power", 9)));
        seconds = clampSeconds(from.getDouble("server.time", from.getDouble("time", 0.4)));
        scaled = "SCALED".equalsIgnoreCase(from.getString("server.mode", "FIXED"));
        damageForMax = Math.max(0.1, from.getDouble("server.damage-for-max", 20));
        cooldownMs = Math.max(0, from.getInt("server.cooldown-ms", 250));
        Set<String> found = new ConcurrentSkipListSet<>(String.CASE_INSENSITIVE_ORDER);
        found.addAll(from.getStringList("enabled-players"));
        ConfigurationSection old = from.getConfigurationSection("players"); // 2.0: "players: {Steve: true}"
        if (old != null) for (String name : old.getKeys(false)) if (old.getBoolean(name)) found.add(name);
        players.retainAll(found);
        players.addAll(found);
    }

    private void write() {
        config.set("server.url", url);
        config.set("server.mode", scaled ? "SCALED" : "FIXED");
        config.set("server.power", power);
        config.set("server.damage-for-max", damageForMax);
        config.set("server.time", seconds);
        config.set("server.cooldown-ms", cooldownMs);
        config.set("enabled-players", new ArrayList<>(players));
        for (String old : new String[] {"players", "url", "power", "time"}) config.set(old, null);
        save.run();
    }

    boolean isEnabled(String player) {
        return players.contains(player);
    }

    void setEnabled(String player, boolean enabled) {
        if (enabled) players.add(player);
        else players.remove(player);
        write();
    }

    List<String> players() {
        return new ArrayList<>(players);
    }

    String url() {
        return url;
    }

    /** @return false when it is not an http address */
    boolean setUrl(String value) {
        try {
            URI uri = URI.create(value);
            if (uri.getHost() == null || !("http".equals(uri.getScheme()) || "https".equals(uri.getScheme()))) return false;
        } catch (IllegalArgumentException e) {
            return false;
        }
        url = value.endsWith("/") ? value : value + "/";
        write();
        return true;
    }

    int power() {
        return power;
    }

    void setPower(int value) {
        power = clamp(value);
        write();
    }

    double seconds() {
        return seconds;
    }

    void setSeconds(double value) {
        seconds = clampSeconds(value);
        write();
    }

    boolean scaled() {
        return scaled;
    }

    void setScaled(boolean value) {
        scaled = value;
        write();
    }

    double damageForMax() {
        return damageForMax;
    }

    int cooldownMs() {
        return cooldownMs;
    }

    String describe() {
        return String.format(Locale.ROOT, "%s  %s%d/10  %.2f s", url, scaled ? "1-" : "", power, seconds);
    }

    private static int clamp(int value) {
        return Math.max(1, Math.min(10, value));
    }

    private static double clampSeconds(double value) {
        return Double.isNaN(value) ? 0.4 : Math.max(0.05, Math.min(60, value));
    }
}
