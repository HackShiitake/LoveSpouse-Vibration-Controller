package com.lovespouse.damagebuzz.forge12;

import com.lovespouse.damagebuzz.DamageBuzz;
import net.minecraftforge.fml.common.Mod;

@Mod(modid = "damagebuzz", name = "DamageBuzz", version = "@VERSION@", clientSideOnly = true, acceptableRemoteVersions = "*")
public final class Forge12Entry {
    public Forge12Entry() {
        DamageBuzz.start();
    }
}
