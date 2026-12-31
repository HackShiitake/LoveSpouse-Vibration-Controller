package com.lovespouse.damagebuzz.neoforge;

import com.lovespouse.damagebuzz.DamageBuzz;
import net.neoforged.fml.common.Mod;

@Mod("damagebuzz")
public final class NeoForgeEntry {
    public NeoForgeEntry() {
        DamageBuzz.start();
    }
}
