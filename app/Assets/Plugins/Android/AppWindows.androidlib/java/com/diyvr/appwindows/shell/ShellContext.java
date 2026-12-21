package com.diyvr.appwindows.shell;

import android.content.AttributionSource;
import android.content.Context;
import android.content.ContextWrapper;
import android.os.Build;
import android.os.Process;

/**
 * A Context that tells the system "I am com.android.shell". The service process runs as the shell user (uid 2000), and
 * the display and input services check that the package name a caller gives belongs to the calling uid. Same idea as
 * scrcpy's FakeContext (Apache 2.0); written here from scratch, no scrcpy code is copied.
 */
final class ShellContext extends ContextWrapper {
    static final String PACKAGE = "com.android.shell";

    ShellContext(Context base) { super(base); }

    @Override public String getPackageName() { return PACKAGE; }
    @Override public String getOpPackageName() { return PACKAGE; }

    @Override
    public AttributionSource getAttributionSource() {
        if (Build.VERSION.SDK_INT < 31) return super.getAttributionSource();
        return new AttributionSource.Builder(Process.SHELL_UID).setPackageName(PACKAGE).build();
    }

    /** The process' system context, for when Shizuku gave the service no Context. Throws with a readable reason. */
    static Context systemContext() throws Exception {
        Class<?> at = Class.forName("android.app.ActivityThread");
        Object thread = at.getMethod("currentActivityThread").invoke(null);
        if (thread == null) {
            if (android.os.Looper.getMainLooper() == null) android.os.Looper.prepareMainLooper();
            thread = at.getMethod("systemMain").invoke(null);
        }
        Context c = (Context) at.getMethod("getSystemContext").invoke(thread);
        if (c == null) throw new IllegalStateException("ActivityThread has no system context");
        return c;
    }
}
