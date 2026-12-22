package com.diyvr.appwindows.shell;

import android.content.Context;
import android.os.Binder;
import android.os.Process;

/**
 * Only our own app may use the shell services. The uid is looked up by the service itself (never taken from a caller).
 * Shizuku's own "destroy" call comes from the shell (or root) user and is allowed for that one call only.
 * When our uid cannot be determined, every call is refused.
 */
final class CallerGate {
    static final String APP_PACKAGE = "com.cg8a98.diyvrphone";

    private final int ownerUid;

    CallerGate(Context base) {
        int uid = -1;
        try {
            Context c = base != null ? base : ShellContext.systemContext();
            uid = APP_PACKAGE.equals(c.getPackageName())
                    ? c.getApplicationInfo().uid
                    : c.getPackageManager().getPackageUid(APP_PACKAGE, 0);
        } catch (Throwable ignored) { /* stays -1: refuse everything */ }
        ownerUid = uid;
    }

    void requireOwner() {
        int caller = Binder.getCallingUid();
        if (ownerUid < 0 || caller != ownerUid) throw new SecurityException("only the DiyVR app may call this service");
    }

    void requireOwnerOrSystem() {
        int caller = Binder.getCallingUid();
        if (caller == Process.myUid() || caller == 0) return;
        requireOwner();
    }
}
