package net.minecraft.client;

/** Stands in for the game, with the names of Forge 1.12.2 and 1.16.5. */
public class Minecraft {
    public static class Entity {
        public float health = 20;

        public float func_110143_aJ() {
            return health;
        }
    }

    public static Minecraft current;
    public Entity field_71439_g;

    public static Minecraft func_71410_x() {
        return current;
    }

    public void func_152344_a(Runnable task) {
        task.run();
    }
}
