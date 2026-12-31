package com.lovespouse.damagecurl;

import com.lovespouse.common.Strength;
import com.lovespouse.common.VibrationApi;
import org.bukkit.command.PluginCommand;
import org.bukkit.entity.Player;
import org.bukkit.event.EventHandler;
import org.bukkit.event.EventPriority;
import org.bukkit.event.Listener;
import org.bukkit.event.entity.EntityDamageEvent;
import org.bukkit.plugin.java.JavaPlugin;

/** Uses only Bukkit API that is the same from 1.8.8 to current versions, so one jar fits all. */
public final class DamageCurlPlugin extends JavaPlugin {
    private VibrationApi api;

    @Override
    public void onEnable() {
        saveDefaultConfig();
        Settings settings = new Settings(getConfig(), this::saveConfig);
        api = new VibrationApi(settings::url, getLogger()::warning);
        getServer().getPluginManager().registerEvents(new DamageListener(settings, api), this);
        DamageCurlCommand handler = new DamageCurlCommand(settings, api, () -> {
            reloadConfig();
            settings.read(getConfig());
        });
        PluginCommand command = getCommand("damagecurl");
        command.setExecutor(handler);
        command.setTabCompleter(handler);
    }

    @Override
    public void onDisable() {
        if (api != null) api.close();
    }

    static final class DamageListener implements Listener {
        private final Settings settings;
        private final VibrationApi api;
        private long lastHit = Long.MIN_VALUE / 2;

        DamageListener(Settings settings, VibrationApi api) {
            this.settings = settings;
            this.api = api;
        }

        @EventHandler(priority = EventPriority.MONITOR, ignoreCancelled = true)
        public void onDamage(EntityDamageEvent event) {
            if (!(event.getEntity() instanceof Player)) return;
            double damage = event.getFinalDamage();
            if (damage <= 0 || !settings.isEnabled(event.getEntity().getName())) return;
            synchronized (this) { // Folia calls this from several threads
                long now = System.nanoTime() / 1_000_000;
                if (now - lastHit < settings.cooldownMs()) return;
                lastHit = now;
            }
            int power = settings.scaled()
                ? Strength.scaled(damage, 1, settings.power(), settings.damageForMax())
                : settings.power();
            api.pulse(power, settings.seconds());
        }
    }
}
