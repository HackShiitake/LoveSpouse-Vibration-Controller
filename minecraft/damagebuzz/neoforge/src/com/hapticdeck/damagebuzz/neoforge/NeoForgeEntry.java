package com.hapticdeck.damagebuzz.neoforge;

import com.hapticdeck.damagebuzz.DamageBuzz;
import net.neoforged.fml.common.Mod;

@Mod("damagebuzz")
public final class NeoForgeEntry {
    public NeoForgeEntry() {
        DamageBuzz.start();
    }
}
