package com.diyvr.appwindows.shell;

import android.content.Context;
import android.os.Binder;
import android.os.Build;
import android.os.IBinder;
import android.os.Parcel;
import android.os.Process;
import android.os.RemoteException;
import android.view.KeyEvent;
import android.view.Surface;

import com.diyvr.appwindows.Proto;
import com.diyvr.appwindows.Wire;

/**
 * Runs as the shell user inside Shizuku's "user service" process (no root). Owns the virtual display and everything on
 * it. When the app that owns it dies (its token binder dies), or the Shizuku connection goes, the display is released,
 * and because the display is created with "destroy content on removal" the apps on it close too: nothing is left behind.
 * Every method answers with a Wire string naming the step and the reason on failure.
 */
public final class AppWindowService extends Binder {
    private final Context shell;
    private final CallerGate gate;
    private VirtualDisplayMaker display;
    private InputInjector input;
    private IBinder owner;
    private final IBinder.DeathRecipient ownerDeath = new IBinder.DeathRecipient() {
        @Override public void binderDied() { release(); }
    };

    /** Shizuku 13+ calls this one first. */
    public AppWindowService(Context context) {
        gate = new CallerGate(context);
        Context base = context;
        try {
            if (base == null) base = ShellContext.systemContext();
        } catch (Throwable t) {
            base = null;
        }
        shell = base == null ? null : new ShellContext(base);
    }

    /** Older Shizuku versions. */
    public AppWindowService() { this(null); }

    @Override
    protected boolean onTransact(int code, Parcel data, Parcel reply, int flags) throws RemoteException {
        if (code == Proto.DESTROY) {
            gate.requireOwnerOrSystem();
            release();
            System.exit(0);
            return true;
        }
        if (code < Proto.CREATE_DISPLAY || code > Proto.INFO) return super.onTransact(code, data, reply, flags);
        data.enforceInterface(Proto.DESCRIPTOR);
        gate.requireOwner();
        String result;
        try {
            switch (code) {
                case Proto.CREATE_DISPLAY: {
                    Surface s = Surface.CREATOR.createFromParcel(data);
                    int w = data.readInt(), h = data.readInt(), dpi = data.readInt();
                    result = createDisplay(s, w, h, dpi, data.readStrongBinder());
                    break;
                }
                case Proto.START_APP: result = startApp(data.readString()); break;
                case Proto.TOUCH: result = touch(data.readInt(), data.readFloat(), data.readFloat()); break;
                case Proto.KEY: result = key(data.readInt()); break;
                case Proto.RESIZE: result = resize(data.readInt(), data.readInt(), data.readInt()); break;
                case Proto.RELEASE: release(); result = Wire.ok(4, "released"); break;
                default: result = "android=" + Build.VERSION.SDK_INT + ";uid=" + Process.myUid(); break;
            }
        } catch (Throwable t) {
            result = Wire.fail(code == Proto.START_APP ? 5 : code == Proto.TOUCH || code == Proto.KEY ? 7 : 4, Wire.describe(t));
        }
        reply.writeNoException();
        reply.writeString(result);
        return true;
    }

    private synchronized String createDisplay(Surface s, int w, int h, int dpi, IBinder token) {
        if (shell == null) return Wire.fail(4, "the service has no system context (Shizuku gave none and ActivityThread has none)");
        if (!Limits.size(w, h, dpi)) { s.release(); return Wire.fail(4, "bad window size"); }
        if (display != null) release();
        try {
            display = VirtualDisplayMaker.create(shell, "DiyVR app window", w, h, dpi, s);
        } catch (Throwable t) {
            return Wire.fail(4, "could not create the virtual screen on Android " + Build.VERSION.SDK_INT + ": " + Wire.describe(t));
        } finally {
            s.release(); // our copy of the Surface; the display holds its own reference
        }
        try {
            input = new InputInjector(shell);
        } catch (Throwable t) {
            input = null; // step 7 will say so; the picture can still work
        }
        owner = token;
        if (token != null) {
            try { token.linkToDeath(ownerDeath, 0); } catch (RemoteException e) { release(); return Wire.fail(4, "the app is already gone"); }
        }
        return Wire.ok(4, "display " + display.displayId + " " + w + "x" + h + " (" + display.flagSet + " flags)");
    }

    private synchronized String startApp(String csv) {
        if (display == null) return Wire.fail(5, "no virtual screen yet");
        StringBuilder tried = new StringBuilder();
        for (String pkg : csv.split(",")) {
            pkg = pkg.trim();
            if (pkg.isEmpty()) continue;
            try {
                String component = AppLauncher.resolve(pkg);
                if (component == null) { tried.append(pkg).append(": not installed; "); continue; }
                String error = AppLauncher.start(component, display.displayId);
                if (error == null) return Wire.ok(5, pkg);
                tried.append(pkg).append(": ").append(error).append("; ");
            } catch (Throwable t) {
                tried.append(pkg).append(": ").append(Wire.describe(t)).append("; ");
            }
        }
        return Wire.fail(5, tried.length() == 0 ? "the app list was empty" : tried.toString());
    }

    private synchronized String touch(int action, float x, float y) {
        if (display == null) return Wire.fail(7, "no virtual screen yet");
        if (input == null) return Wire.fail(7, "the input service could not be opened");
        if (!Limits.touch(action, x, y)) return Wire.fail(7, "bad touch");
        try {
            input.touch(display.displayId, action, x, y);
            return Wire.ok(7, "touch " + action);
        } catch (Throwable t) {
            return Wire.fail(7, Wire.describe(t));
        }
    }

    private synchronized String key(int keyCode) {
        if (display == null) return Wire.fail(7, "no virtual screen yet");
        if (input == null) return Wire.fail(7, "the input service could not be opened");
        if (!Limits.key(keyCode)) return Wire.fail(7, "that key is not allowed");
        try {
            input.key(display.displayId, keyCode);
            return Wire.ok(7, "key " + KeyEvent.keyCodeToString(keyCode));
        } catch (Throwable t) {
            return Wire.fail(7, Wire.describe(t));
        }
    }

    private synchronized String resize(int w, int h, int dpi) {
        if (display == null) return Wire.fail(4, "no virtual screen yet");
        if (!Limits.size(w, h, dpi)) return Wire.fail(4, "bad window size");
        try {
            display.display.resize(w, h, dpi);
            return Wire.ok(4, "resized to " + w + "x" + h);
        } catch (Throwable t) {
            return Wire.fail(4, "resize: " + Wire.describe(t));
        }
    }

    private synchronized void release() {
        if (owner != null) {
            try { owner.unlinkToDeath(ownerDeath, 0); } catch (Throwable ignored) { /* already dead */ }
            owner = null;
        }
        if (display != null) {
            try { display.display.release(); } catch (Throwable ignored) { /* nothing more to do */ }
            display = null;
        }
        input = null;
    }
}
