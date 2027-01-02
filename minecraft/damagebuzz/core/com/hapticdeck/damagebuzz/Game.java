package com.hapticdeck.damagebuzz;

import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.util.concurrent.Executor;

/**
 * The only contact with Minecraft's own code: "who is the player, and how much health do they have".
 *
 * <p>These few members have kept one fixed name per mapping since 1.12, so looking them up by name
 * lets a single jar cover many versions. The names, in order: Mojang (Forge 1.20.6+, NeoForge,
 * everything from 26.1), Fabric up to 1.21.11, Forge 1.17 to 1.20.4, Forge 1.16.5 and older.
 */
final class Game {
    private static final String[] MINECRAFT = {"net.minecraft.client.Minecraft", "net.minecraft.class_310"};
    private static final String[] INSTANCE = {"getInstance", "method_1551", "m_91087_", "func_71410_x"};
    private static final String[] PLAYER = {"player", "field_1724", "f_91074_", "field_71439_g"};
    private static final String[] HEALTH = {"getHealth", "method_6032", "m_21223_", "func_110143_aJ"};
    private static final String SCHEDULE_1_12 = "func_152344_a";

    private final Method instance, health;
    private final Field player;

    private Game(Method instance, Field player, Method health) {
        this.instance = instance;
        this.player = player;
        this.health = health;
    }

    /** @return null on a dedicated server, which has no client classes */
    static Game find(ClassLoader loader) throws ReflectiveOperationException {
        Class<?> minecraft = null;
        for (String name : MINECRAFT) {
            try {
                minecraft = Class.forName(name, false, loader);
                break;
            } catch (ClassNotFoundException | RuntimeException | LinkageError e) {
                // Not this mapping. Forge throws RuntimeException for client classes on a server.
            }
        }
        if (minecraft == null) return null;
        Field player = null;
        for (String name : PLAYER) {
            try {
                player = minecraft.getField(name);
                break;
            } catch (NoSuchFieldException e) {
                // try the next mapping
            }
        }
        if (player == null) throw new NoSuchFieldException("player");
        return new Game(method(minecraft, INSTANCE), player, method(player.getType(), HEALTH));
    }

    private static Method method(Class<?> owner, String[] names) throws NoSuchMethodException {
        for (String name : names) {
            try {
                return owner.getMethod(name);
            } catch (NoSuchMethodException e) {
                // try the next mapping
            }
        }
        throw new NoSuchMethodException(owner.getName() + "." + names[0]);
    }

    /** Runs a task on the game thread. @return false while the game is still starting */
    boolean onGameThread(Runnable task) throws ReflectiveOperationException {
        Object minecraft = instance.invoke(null);
        if (minecraft == null) return false;
        if (minecraft instanceof Executor) ((Executor) minecraft).execute(task); // 1.14 and newer
        else minecraft.getClass().getMethod(SCHEDULE_1_12, Runnable.class).invoke(minecraft, task);
        return true;
    }

    /** Call on the game thread. @return null outside a world */
    Object player() throws ReflectiveOperationException {
        return player.get(instance.invoke(null));
    }

    float health(Object player) throws ReflectiveOperationException {
        return (Float) health.invoke(player);
    }
}
