package com.hapticdeck.damagebuzz.fabric;

import com.hapticdeck.damagebuzz.DamageBuzz;
import net.fabricmc.api.ClientModInitializer;

public final class FabricEntry implements ClientModInitializer {
    @Override
    public void onInitializeClient() {
        DamageBuzz.start();
    }
}
