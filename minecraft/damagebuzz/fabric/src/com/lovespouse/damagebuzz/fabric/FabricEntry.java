package com.lovespouse.damagebuzz.fabric;

import com.lovespouse.damagebuzz.DamageBuzz;
import net.fabricmc.api.ClientModInitializer;

public final class FabricEntry implements ClientModInitializer {
    @Override
    public void onInitializeClient() {
        DamageBuzz.start();
    }
}
