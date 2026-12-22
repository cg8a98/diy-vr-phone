package com.diyvr.appwindows;

import android.content.Context;
import android.content.pm.PackageManager;

import rikka.shizuku.Shizuku;

/**
 * Shizuku's three gates: the Shizuku app is installed, it is running (started with wireless debugging after each
 * reboot), and our app has been given permission. Reading the state never asks for anything and never throws;
 * only {@link #requestPermission()} opens a dialog, and only when the owner has tapped the trial tile.
 */
public final class ShizukuGate {
    public static final String SHIZUKU_PACKAGE = "moe.shizuku.privileged.api";
    private static final int REQUEST_CODE = 4711;

    private final Context context;
    private volatile int lastResult = -2; // -2 nothing asked yet, PackageManager.PERMISSION_GRANTED / DENIED
    private boolean listening;
    private final Shizuku.OnRequestPermissionResultListener listener = new Shizuku.OnRequestPermissionResultListener() {
        @Override public void onRequestPermissionResult(int requestCode, int grantResult) { lastResult = grantResult; }
    };

    public ShizukuGate(Context context) { this.context = context.getApplicationContext(); }

    public boolean isInstalled() {
        try {
            context.getPackageManager().getPackageInfo(SHIZUKU_PACKAGE, 0);
            return true;
        } catch (Throwable t) {
            return false;
        }
    }

    public boolean isRunning() {
        try { return Shizuku.pingBinder(); } catch (Throwable t) { return false; }
    }

    /** 1 granted, 0 not yet / denied, -1 cannot tell (Shizuku not running). */
    public int permission() {
        if (!isRunning()) return -1;
        try {
            return Shizuku.checkSelfPermission() == PackageManager.PERMISSION_GRANTED ? 1 : 0;
        } catch (Throwable t) {
            return -1;
        }
    }

    /** True when the owner chose "deny and don't ask again": Shizuku will not show the dialog any more. */
    public boolean deniedForever() {
        try { return isRunning() && Shizuku.shouldShowRequestPermissionRationale(); } catch (Throwable t) { return false; }
    }

    public synchronized void requestPermission() {
        try {
            if (!listening) { Shizuku.addRequestPermissionResultListener(listener); listening = true; }
            lastResult = -2;
            Shizuku.requestPermission(REQUEST_CODE);
        } catch (Throwable t) {
            lastResult = PackageManager.PERMISSION_DENIED;
        }
    }

    /** "key=value;..." text for the Unity side. Contains versions only. */
    public String state() {
        boolean running = isRunning();
        int version = -1, uid = -1;
        boolean preV11 = false;
        if (running) {
            try { version = Shizuku.getVersion(); uid = Shizuku.getUid(); preV11 = Shizuku.isPreV11(); } catch (Throwable ignored) { /* reported as -1 */ }
        }
        return "installed=" + (isInstalled() ? 1 : 0) + ";running=" + (running ? 1 : 0) + ";permission=" + permission()
                + ";forever=" + (deniedForever() ? 1 : 0) + ";version=" + version + ";uid=" + uid + ";prev11=" + (preV11 ? 1 : 0)
                + ";asked=" + lastResult;
    }
}
