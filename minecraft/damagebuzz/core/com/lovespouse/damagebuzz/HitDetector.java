package com.lovespouse.damagebuzz;

/** Finds hits by watching the player's own health, so it works on every server. */
final class HitDetector {
    /** Joining a world or respawning first shows full health and then the real value; that is no hit. */
    static final long SETTLE_MS = 1500;

    private Object player;
    private float last;
    private long settledAt;

    /** @return the damage since the previous call, or 0 */
    float sample(Object currentPlayer, float health, long now) {
        if (currentPlayer != player) {
            player = currentPlayer;
            settledAt = now + SETTLE_MS;
            last = health;
            return 0;
        }
        float damage = last - health;
        last = health;
        return currentPlayer != null && now >= settledAt && damage > 0.01f ? damage : 0;
    }
}
