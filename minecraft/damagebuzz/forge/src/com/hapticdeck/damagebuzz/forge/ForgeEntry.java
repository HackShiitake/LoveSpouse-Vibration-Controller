package com.hapticdeck.damagebuzz.forge;

import com.hapticdeck.damagebuzz.DamageBuzz;
import net.minecraftforge.fml.common.Mod;

@Mod("damagebuzz")
public final class ForgeEntry {
    public ForgeEntry() {
        DamageBuzz.start();
    }
}
