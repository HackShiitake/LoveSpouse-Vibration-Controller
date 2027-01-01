package com.lovespouse.common;

import java.net.HttpURLConnection;
import java.net.URL;
import java.util.Locale;
import java.util.concurrent.ArrayBlockingQueue;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;
import java.util.function.Consumer;
import java.util.function.Supplier;

/**
 * Talks to HapticDeck's local HTTP API from one background thread, so the game never waits for it.
 * Only the newest request is kept while one is running: hits must not pile up and play late.
 */
public final class VibrationApi {
    private static final int TIMEOUT_MS = 1000;

    private final Supplier<String> baseUrl;
    private final Consumer<String> log;
    private final ThreadPoolExecutor worker;
    private volatile boolean failing;

    public VibrationApi(Supplier<String> baseUrl, Consumer<String> log) {
        this.baseUrl = baseUrl;
        this.log = log;
        this.worker = new ThreadPoolExecutor(1, 1, 0, TimeUnit.SECONDS, new ArrayBlockingQueue<>(1), task -> {
            Thread thread = new Thread(task, "lovespouse-http");
            thread.setDaemon(true);
            return thread;
        }, new ThreadPoolExecutor.DiscardOldestPolicy());
    }

    public void pulse(int strength, double seconds) {
        send(strength + "-" + millis(seconds));
    }

    public void rhythm(int number, double seconds) {
        send("M" + number + "-" + millis(seconds));
    }

    private static String millis(double seconds) {
        return String.format(Locale.ROOT, "%dms", Math.round(seconds * 1000));
    }

    private void send(String command) {
        worker.execute(() -> {
            String problem = get(command, TIMEOUT_MS);
            // One line when it breaks and one when it recovers, instead of one per hit.
            if (problem != null && !failing) log.accept("HapticDeck did not accept the command: " + problem);
            if (problem == null && failing) log.accept("HapticDeck is reachable again.");
            failing = problem != null;
        });
    }

    /** Blocks briefly. */
    public boolean isRunning() {
        return get("", 400) == null;
    }

    /** Blocks briefly; for use while shutting down. */
    public void stopNow() {
        get("stop", 400);
    }

    public void close() {
        worker.shutdownNow();
    }

    /** @return null when it worked, otherwise a short reason */
    private String get(String command, int timeoutMs) {
        HttpURLConnection connection = null;
        try {
            String base = baseUrl.get();
            connection = (HttpURLConnection) new URL(base.endsWith("/") ? base + command : base + "/" + command).openConnection();
            connection.setConnectTimeout(timeoutMs);
            connection.setReadTimeout(timeoutMs);
            int status = connection.getResponseCode();
            return status == 200 ? null : "HTTP " + status;
        } catch (Exception e) {
            return e.toString();
        } finally {
            if (connection != null) connection.disconnect();
        }
    }
}
