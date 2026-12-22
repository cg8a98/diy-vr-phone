package com.diyvr.appwindows.shell;

import android.content.Context;
import android.hardware.display.DisplayManager;
import android.hardware.display.VirtualDisplay;
import android.os.Build;
import android.view.Surface;

import java.lang.reflect.Constructor;

/**
 * Creates the virtual screen (the "second display" the phone app runs on). Hidden API: the DisplayManager constructor
 * that takes a Context, so the shell identity can be used. The flag set follows what scrcpy's "--new-display" uses
 * (Apache 2.0, https://github.com/Genymobile/scrcpy), re-written here; flags are numeric because the constants are hidden.
 */
final class VirtualDisplayMaker {
    private static final int PUBLIC = 1 << 0;
    private static final int PRESENTATION = 1 << 1;
    private static final int OWN_CONTENT_ONLY = 1 << 3;
    private static final int SUPPORTS_TOUCH = 1 << 6;
    private static final int ROTATES_WITH_CONTENT = 1 << 7;
    private static final int DESTROY_CONTENT_ON_REMOVAL = 1 << 8; // the apps on it close when the display goes away
    private static final int TRUSTED = 1 << 10;                   // Android 13+
    private static final int OWN_DISPLAY_GROUP = 1 << 11;
    private static final int ALWAYS_UNLOCKED = 1 << 12;
    private static final int TOUCH_FEEDBACK_DISABLED = 1 << 13;
    private static final int OWN_FOCUS = 1 << 14;                 // Android 14+: its own focus, so the keyboard focus of the phone is not stolen
    private static final int DEVICE_DISPLAY_GROUP = 1 << 15;

    final VirtualDisplay display;
    final int displayId;
    final String flagSet;

    private VirtualDisplayMaker(VirtualDisplay d, String flagSet) {
        display = d;
        displayId = d.getDisplay().getDisplayId();
        this.flagSet = flagSet;
    }

    /** Tries the full flag set first, then smaller ones. Throws an Exception whose message lists every failed attempt. */
    static VirtualDisplayMaker create(Context shell, String name, int w, int h, int dpi, Surface surface) throws Exception {
        return create(shell, name, w, h, dpi, surface, 0);
    }

    /** extra: flags added to the full set only. */
    static VirtualDisplayMaker create(Context shell, String name, int w, int h, int dpi, Surface surface, int extra) throws Exception {
        int basic = PUBLIC | PRESENTATION | OWN_CONTENT_ONLY | SUPPORTS_TOUCH | ROTATES_WITH_CONTENT | DESTROY_CONTENT_ON_REMOVAL;
        int full = basic;
        if (Build.VERSION.SDK_INT >= 33) full |= TRUSTED | OWN_DISPLAY_GROUP | ALWAYS_UNLOCKED | TOUCH_FEEDBACK_DISABLED;
        if (Build.VERSION.SDK_INT >= 34) full |= OWN_FOCUS | DEVICE_DISPLAY_GROUP;
        int[] sets = full == basic ? new int[] {basic} : new int[] {full, basic};
        String[] names = full == basic ? new String[] {"basic"} : new String[] {"full", "basic"};
        if (extra != 0 && full != basic) {
            sets = new int[] {full | extra, full, basic};
            names = new String[] {"full+", "full", "basic"};
        }

        Constructor<DisplayManager> ctor = DisplayManager.class.getDeclaredConstructor(Context.class);
        ctor.setAccessible(true);
        DisplayManager dm = ctor.newInstance(shell);

        StringBuilder errors = new StringBuilder();
        for (int i = 0; i < sets.length; i++) {
            try {
                VirtualDisplay vd = dm.createVirtualDisplay(name, w, h, dpi, surface, sets[i]);
                if (vd == null) throw new IllegalStateException("createVirtualDisplay returned null");
                return new VirtualDisplayMaker(vd, names[i]);
            } catch (Exception e) {
                errors.append(names[i]).append(" flags: ").append(com.diyvr.appwindows.Wire.describe(e)).append("; ");
            }
        }
        throw new IllegalStateException(errors.toString());
    }
}
