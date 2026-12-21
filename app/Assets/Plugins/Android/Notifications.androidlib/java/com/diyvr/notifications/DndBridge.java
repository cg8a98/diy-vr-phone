package com.diyvr.notifications;

import android.app.Activity;
import android.app.NotificationManager;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.net.Uri;
import android.os.Build;
import android.provider.Settings;

/**
 * Do Not Disturb and settings-page helpers (ticket VH.1). The decisions (when to switch it on and off, what to
 * remember) live in C# (DndStateMachine); this class only does what Android allows. The small record the C# side keeps
 * so a crash can be undone is stored in SharedPreferences (a few numbers, no notification content).
 *
 * Android 15 (API 35): setInterruptionFilter by an app no longer changes the phone-wide setting. The system makes an
 * app-owned rule that is on while we ask for it and off when we ask for ALL. Before 35 it changes the phone-wide filter.
 * The same calls work in both cases; isPerAppRule() tells C# which one it is.
 */
public final class DndBridge {
    private static final String PREFS = "diyvr_dnd";
    private static volatile boolean appInFront = false;

    private DndBridge() { }

    public static boolean hasAccess(Context ctx) {
        try {
            NotificationManager nm = (NotificationManager) ctx.getSystemService(Context.NOTIFICATION_SERVICE);
            return nm != null && nm.isNotificationPolicyAccessGranted();
        } catch (Throwable t) {
            return false;
        }
    }

    /** NotificationManager.INTERRUPTION_FILTER_*: 0 unknown, 1 all, 2 priority, 3 none, 4 alarms. */
    public static int getFilter(Context ctx) {
        try {
            NotificationManager nm = (NotificationManager) ctx.getSystemService(Context.NOTIFICATION_SERVICE);
            return nm == null ? 0 : nm.getCurrentInterruptionFilter();
        } catch (Throwable t) {
            return 0;
        }
    }

    public static boolean setFilter(Context ctx, int filter) {
        try {
            NotificationManager nm = (NotificationManager) ctx.getSystemService(Context.NOTIFICATION_SERVICE);
            if (nm == null || !nm.isNotificationPolicyAccessGranted()) return false;
            nm.setInterruptionFilter(filter);
            return true;
        } catch (Throwable t) {
            return false;
        }
    }

    public static boolean isPerAppRule() {
        return Build.VERSION.SDK_INT >= 35;
    }

    public static int sdk() {
        return Build.VERSION.SDK_INT;
    }

    public static void setAppInFront(boolean front) {
        appInFront = front;
    }

    // ---- the small record that lets a crash be undone: engaged (0/1), previous filter, filter we applied

    public static void saveRecord(Context ctx, boolean engaged, int previous, int applied) {
        SharedPreferences.Editor e = ctx.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit();
        e.putBoolean("engaged", engaged).putInt("previous", previous).putInt("applied", applied);
        e.commit(); // synchronous on purpose: this must survive an immediate crash
    }

    /** Returns {engaged (0/1), previous, applied}. */
    public static int[] loadRecord(Context ctx) {
        SharedPreferences p = ctx.getSharedPreferences(PREFS, Context.MODE_PRIVATE);
        return new int[] { p.getBoolean("engaged", false) ? 1 : 0, p.getInt("previous", 1), p.getInt("applied", 2) };
    }

    public static void clearRecord(Context ctx) {
        ctx.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit().clear().commit();
    }

    /**
     * Called by the listener service when it connects after the app process died while Do Not Disturb was ours.
     * Same rule as the C# side: only touch the setting if it is still the one we applied (or, on Android 15, always
     * switch our own rule off).
     */
    static void recoverIfStale(Context ctx) {
        if (appInFront) return;
        int[] r = loadRecord(ctx);
        if (r[0] == 0) return;
        int cur = getFilter(ctx);
        boolean ok = true;
        if (isPerAppRule()) ok = setFilter(ctx, 1);
        else if (cur == r[2]) ok = setFilter(ctx, r[1] == 0 ? 1 : r[1]);
        if (ok) clearRecord(ctx);
    }

    // ---- settings pages

    public static boolean openListenerSettings(Activity a) {
        try {
            Intent i;
            if (Build.VERSION.SDK_INT >= 30) {
                i = new Intent(Settings.ACTION_NOTIFICATION_LISTENER_DETAIL_SETTINGS);
                i.putExtra(Settings.EXTRA_NOTIFICATION_LISTENER_COMPONENT_NAME,
                        new ComponentName(a, VrNotificationListener.class).flattenToString());
            } else {
                i = new Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS);
            }
            a.startActivity(i);
            return true;
        } catch (Throwable t) {
            try {
                a.startActivity(new Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS));
                return true;
            } catch (Throwable t2) {
                return false;
            }
        }
    }

    public static boolean openDndSettings(Activity a) {
        try {
            Intent i = new Intent(Settings.ACTION_NOTIFICATION_POLICY_ACCESS_SETTINGS);
            a.startActivity(i);
            return true;
        } catch (Throwable t) {
            return false;
        }
    }

    /** The app's own info page (where Samsung hides "Allow restricted settings" in the three-dot menu). */
    public static boolean openAppInfo(Activity a) {
        try {
            Intent i = new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:" + a.getPackageName()));
            a.startActivity(i);
            return true;
        } catch (Throwable t) {
            return false;
        }
    }
}
