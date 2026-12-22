package com.diyvr.appwindows.shell;

import java.io.ByteArrayOutputStream;
import java.io.InputStream;

/**
 * Starts an app on the virtual screen. Uses the shell's own "cmd package" and "am start --display N", the same
 * thing an adb shell would do (scrcpy uses the ActivityManager hidden API for this; the command line is the same
 * system call but needs no hidden classes). Only package names and system messages pass through here.
 */
final class AppLauncher {
    private AppLauncher() {}

    /** The launcher activity of a package ("pkg/.Activity"), or null when it is not installed / has no launcher activity. */
    static String resolve(String pkg) throws Exception {
        if (!pkg.matches("[A-Za-z0-9_.]+")) return null;
        String out = run(10000, "cmd", "package", "resolve-activity", "--brief", "-c", "android.intent.category.LAUNCHER", pkg);
        String found = null;
        for (String line : out.split("\n")) {
            line = line.trim();
            if (line.startsWith(pkg + "/")) found = line;
        }
        return found;
    }

    /** Starts the component on the display. Returns null on success or the system's error text. */
    static String start(String component, int displayId) throws Exception {
        String out = run(15000, "am", "start", "--display", String.valueOf(displayId), "-n", component);
        String low = out.toLowerCase(java.util.Locale.ROOT);
        if (low.contains("error") || low.contains("exception") || low.contains("warning: activity not started")) {
            return out.trim();
        }
        return null;
    }

    private static String run(final long timeoutMs, String... cmd) throws Exception {
        final Process p = new ProcessBuilder(cmd).redirectErrorStream(true).start();
        Thread watchdog = new Thread(new Runnable() {
            @Override public void run() {
                try { Thread.sleep(timeoutMs); p.destroy(); } catch (InterruptedException ignored) { /* finished in time */ }
            }
        });
        watchdog.setDaemon(true);
        watchdog.start();
        try {
            InputStream in = p.getInputStream();
            ByteArrayOutputStream buf = new ByteArrayOutputStream();
            byte[] b = new byte[2048];
            int n;
            while ((n = in.read(b)) > 0) buf.write(b, 0, n);
            p.waitFor();
            return buf.toString("UTF-8");
        } finally {
            watchdog.interrupt();
            p.destroy();
        }
    }
}
