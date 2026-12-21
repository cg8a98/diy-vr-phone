package com.diyvr.notifications;

import android.app.Notification;
import android.content.ComponentName;
import android.content.Context;
import android.content.pm.ApplicationInfo;
import android.content.pm.PackageManager;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.Icon;
import android.os.Build;
import android.os.Bundle;
import android.service.notification.NotificationListenerService;
import android.service.notification.StatusBarNotification;

import java.nio.ByteBuffer;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.ConcurrentLinkedQueue;
import java.util.concurrent.atomic.AtomicInteger;

/**
 * Our own notification listener (ticket VH.1). It only passes notifications to the Unity side through an in-memory
 * queue that C# drains. Nothing is written to disk, logged or sent over the network.
 *
 * Event format (one string per event, fields split by U+001F): op, key, package, appName, title, text, postTimeMs,
 * flags, visibility. op is P (posted or updated), S (already there when we connected: history only) or R (removed).
 * C# decides what to show (filtering, private notifications); this class blanks title and text for SECRET notifications
 * only, as a second guard.
 */
public class VrNotificationListener extends NotificationListenerService {
    static final char FIELD = '\u001f';
    private static final int MAX_QUEUE = 200;
    private static final int MAX_ICON_PACKAGES = 64;
    private static final int ICON_SIZE = 32;

    private static final ConcurrentLinkedQueue<String> QUEUE = new ConcurrentLinkedQueue<String>();
    private static final AtomicInteger QUEUE_SIZE = new AtomicInteger();
    private static final ConcurrentHashMap<String, byte[]> ICONS = new ConcurrentHashMap<String, byte[]>();
    private static volatile boolean connected = false;

    // ---------------------------------------------------------------- listener callbacks

    @Override
    public void onListenerConnected() {
        super.onListenerConnected();
        connected = true;
        try {
            // Whatever is already in the shade goes to the history quietly (no toasts).
            StatusBarNotification[] active = getActiveNotifications();
            if (active != null) {
                int start = Math.max(0, active.length - 20);
                for (int i = start; i < active.length; i++) enqueue("S", active[i]);
            }
        } catch (Throwable ignored) {
            // A failure here must never take the service down.
        }
        try {
            // If the app died while Do Not Disturb was ours, give it back (only when the app is not in front).
            DndBridge.recoverIfStale(this);
        } catch (Throwable ignored) { }
    }

    @Override
    public void onListenerDisconnected() {
        connected = false;
        super.onListenerDisconnected();
        // The system can unbind us (low memory, access toggled, update). Ask to be bound again.
        try {
            if (Build.VERSION.SDK_INT >= 24) {
                NotificationListenerService.requestRebind(new ComponentName(this, VrNotificationListener.class));
            }
        } catch (Throwable ignored) { }
    }

    @Override
    public void onNotificationPosted(StatusBarNotification sbn) {
        enqueue("P", sbn);
    }

    @Override
    public void onNotificationRemoved(StatusBarNotification sbn) {
        if (sbn == null) return;
        offer("R" + FIELD + clean(sbn.getKey()));
    }

    // ---------------------------------------------------------------- building events

    private void enqueue(String op, StatusBarNotification sbn) {
        try {
            if (sbn == null || sbn.getNotification() == null) return;
            Notification n = sbn.getNotification();
            String pkg = sbn.getPackageName();
            if (pkg == null) return;
            // Our own notifications and the clearly useless kinds never leave this class.
            if (pkg.equals(getPackageName())) return;
            int flags = n.flags;
            // Only the wearer sees the headset, so PUBLIC and PRIVATE (the Android default) show their text; SECRET does not.
            boolean pub = n.visibility != Notification.VISIBILITY_SECRET;
            String title = "";
            String text = "";
            Bundle extras = n.extras;
            if (pub && extras != null) {
                title = clean(extras.getCharSequence(Notification.EXTRA_TITLE));
                CharSequence big = extras.getCharSequence(Notification.EXTRA_BIG_TEXT);
                CharSequence body = big != null ? big : extras.getCharSequence(Notification.EXTRA_TEXT);
                text = clean(body);
            }
            String appName = appName(pkg, extras);
            captureIcon(pkg, n);

            StringBuilder sb = new StringBuilder(160);
            sb.append(op).append(FIELD)
                    .append(clean(sbn.getKey())).append(FIELD)
                    .append(clean(pkg)).append(FIELD)
                    .append(appName).append(FIELD)
                    .append(title).append(FIELD)
                    .append(text).append(FIELD)
                    .append(sbn.getPostTime()).append(FIELD)
                    .append(flags).append(FIELD)
                    .append(n.visibility);
            offer(sb.toString());
        } catch (Throwable ignored) {
            // Never crash the listener over one odd notification.
        }
    }

    private String appName(String pkg, Bundle extras) {
        try {
            PackageManager pm = getPackageManager();
            if (extras != null) {
                CharSequence sub = extras.getCharSequence("android.substName");
                if (sub != null && sub.length() > 0) return clean(sub);
                Object info = extras.get("android.appInfo");
                if (info instanceof ApplicationInfo) {
                    CharSequence l = pm.getApplicationLabel((ApplicationInfo) info);
                    if (l != null) return clean(l);
                }
            }
            // Android 11+ hides most other apps from us; this can fail, then we fall back to the package name.
            ApplicationInfo ai = pm.getApplicationInfo(pkg, 0);
            CharSequence l = pm.getApplicationLabel(ai);
            if (l != null) return clean(l);
        } catch (Throwable ignored) { }
        return clean(pkg);
    }

    /** Cheap small icon: the notification's own small icon drawn white at 32x32, kept once per app, in memory only. */
    private void captureIcon(String pkg, Notification n) {
        try {
            if (ICONS.containsKey(pkg) || ICONS.size() >= MAX_ICON_PACKAGES) return;
            Icon icon = n.getSmallIcon();
            if (icon == null) return;
            Drawable d = icon.loadDrawable(this);
            if (d == null) return;
            d.setTint(0xFFFFFFFF);
            Bitmap bmp = Bitmap.createBitmap(ICON_SIZE, ICON_SIZE, Bitmap.Config.ARGB_8888);
            Canvas c = new Canvas(bmp);
            d.setBounds(0, 0, ICON_SIZE, ICON_SIZE);
            d.draw(c);
            int[] px = new int[ICON_SIZE * ICON_SIZE];
            bmp.getPixels(px, 0, ICON_SIZE, 0, 0, ICON_SIZE, ICON_SIZE);
            bmp.recycle();
            ByteBuffer out = ByteBuffer.allocate(px.length * 4);
            // Unity Texture2D RGBA32 rows run bottom to top.
            for (int y = ICON_SIZE - 1; y >= 0; y--) {
                for (int x = 0; x < ICON_SIZE; x++) {
                    int p = px[y * ICON_SIZE + x];
                    out.put((byte) ((p >> 16) & 0xFF)).put((byte) ((p >> 8) & 0xFF)).put((byte) (p & 0xFF)).put((byte) ((p >>> 24) & 0xFF));
                }
            }
            ICONS.put(pkg, out.array());
        } catch (Throwable ignored) { }
    }

    /** Removes our separators and control characters so the wire format cannot be broken by a message. */
    static String clean(CharSequence s) {
        if (s == null) return "";
        StringBuilder sb = new StringBuilder(Math.min(s.length(), 600));
        int limit = Math.min(s.length(), 600);
        for (int i = 0; i < limit; i++) {
            char ch = s.charAt(i);
            if (ch == '\n' || ch == '\r' || ch == '\t') sb.append(' ');
            else if (ch < 0x20 || ch == 0x7f) continue;
            else sb.append(ch);
        }
        return sb.toString();
    }

    private static void offer(String ev) {
        QUEUE.add(ev);
        if (QUEUE_SIZE.incrementAndGet() > MAX_QUEUE) {
            if (QUEUE.poll() != null) QUEUE_SIZE.decrementAndGet();
        }
    }

    // ---------------------------------------------------------------- called from C# (see NotificationBridge.cs)

    /** All pending events joined with U+001E, or an empty string. */
    public static String drain() {
        StringBuilder sb = null;
        String ev;
        while ((ev = QUEUE.poll()) != null) {
            QUEUE_SIZE.decrementAndGet();
            if (sb == null) sb = new StringBuilder();
            else sb.append('\u001e');
            sb.append(ev);
        }
        return sb == null ? "" : sb.toString();
    }

    /** RGBA32 32x32 bytes (rows bottom to top), or null when no icon is known for this app. */
    public static byte[] getIcon(String pkg) {
        return pkg == null ? null : ICONS.get(pkg);
    }

    public static boolean isConnected() {
        return connected;
    }

    /** True when the user switched on notification access for this app. */
    public static boolean isAccessGranted(Context ctx) {
        try {
            String flat = android.provider.Settings.Secure.getString(ctx.getContentResolver(), "enabled_notification_listeners");
            if (flat == null) return false;
            String me = ctx.getPackageName();
            for (String part : flat.split(":")) {
                ComponentName cn = ComponentName.unflattenFromString(part);
                if (cn != null && me.equals(cn.getPackageName())) return true;
            }
        } catch (Throwable ignored) { }
        return false;
    }

    /** Asks the system to bind us again (used when access is on but the service is not connected). */
    public static void rebind(Context ctx) {
        try {
            if (Build.VERSION.SDK_INT >= 24) {
                NotificationListenerService.requestRebind(new ComponentName(ctx, VrNotificationListener.class));
            }
        } catch (Throwable ignored) { }
    }
}
