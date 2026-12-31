package com.lovespouse.damagebuzz.forge;

import com.lovespouse.damagebuzz.DamageBuzz;
import net.minecraftforge.fml.common.Mod;

@Mod("damagebuzz")
public final class ForgeEntry {
    public ForgeEntry() {
        DamageBuzz.start();
    }
}
