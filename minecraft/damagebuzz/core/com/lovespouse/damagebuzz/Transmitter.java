package com.lovespouse.damagebuzz;

import com.lovespouse.common.VibrationApi;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.lang.management.ManagementFactory;
import java.net.URL;
import java.nio.file.Files;
import java.util.Arrays;

/** Starts LoveSpouse without a window when it is not already open, and takes it down with the game. */
final class Transmitter {
    private Transmitter() {
    }

    static void startIfNeeded(Config config, File folder, VibrationApi api) throws IOException {
        if (!config.flag("autoStart") || !System.getProperty("os.name", "").startsWith("Windows")) return;
        URL url = new URL(config.text("url"));
        boolean here = url.getHost().equals("127.0.0.1") || url.getHost().equals("localhost");
        if (!here || api.isRunning()) return;

        File exe = executable(config, new File(folder, "damagebuzz"));
        if (exe == null) {
            DamageBuzz.log("LoveSpouse.exe was not found. Open it yourself or set transmitterPath.");
            return;
        }
        // The game's process id lets the transmitter stop and quit even if the game crashes.
        String pid = ManagementFactory.getRuntimeMXBean().getName().split("@")[0];
        int port = url.getPort() < 0 ? url.getDefaultPort() : url.getPort();
        Process process = new ProcessBuilder(exe.getAbsolutePath(), "--headless", "--port", String.valueOf(port), "--parent", pid)
            .directory(exe.getParentFile()).redirectErrorStream(true)
            .redirectOutput(new File(folder, "damagebuzz.log")).start();
        DamageBuzz.log("Started " + exe);
        Runtime.getRuntime().addShutdownHook(new Thread(() -> {
            api.stopNow();
            process.destroy();
        }, "damagebuzz-stop"));
    }

    private static File executable(Config config, File target) throws IOException {
        String path = config.text("transmitterPath");
        if (!path.isEmpty()) {
            File chosen = new File(path);
            return chosen.isFile() ? chosen.getAbsoluteFile() : null;
        }
        File exe = new File(target, "LoveSpouse.exe").getAbsoluteFile();
        try (InputStream in = Transmitter.class.getResourceAsStream("/LoveSpouse.exe")) {
            if (in == null) return exe.isFile() ? exe : null;
            ByteArrayOutputStream bytes = new ByteArrayOutputStream();
            byte[] buffer = new byte[1 << 16];
            for (int n; (n = in.read(buffer)) > 0; ) bytes.write(buffer, 0, n);
            if (!exe.isFile() || !Arrays.equals(Files.readAllBytes(exe.toPath()), bytes.toByteArray())) {
                Files.createDirectories(target.toPath());
                Files.write(exe.toPath(), bytes.toByteArray());
            }
        }
        return exe;
    }
}
