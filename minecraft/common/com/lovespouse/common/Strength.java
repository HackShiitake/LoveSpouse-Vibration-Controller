package com.lovespouse.common;

/** Turns damage (in health points, 2 = one heart) into a strength from 0 to 10. */
public final class Strength {
    private Strength() {
    }

    public static int scaled(double damage, int min, int max, double damageForMax) {
        int low = clamp(min), high = Math.max(low, clamp(max));
        double share = Math.max(0, Math.min(1, damage / Math.max(0.0001, damageForMax)));
        return (int) Math.round(low + (high - low) * share);
    }

    public static int clamp(int strength) {
        return Math.max(0, Math.min(10, strength));
    }
}
