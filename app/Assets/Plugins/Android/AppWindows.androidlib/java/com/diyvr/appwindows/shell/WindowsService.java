package com.diyvr.appwindows.shell;

import android.content.Context;
import android.os.Binder;
import android.os.Build;
import android.os.IBinder;
import android.os.Parcel;
import android.os.RemoteException;
import android.os.SystemClock;
import android.view.InputDevice;
import android.view.KeyCharacterMap;
import android.view.KeyEvent;
import android.view.Surface;

import com.diyvr.appwindows.Proto;
import com.diyvr.appwindows.Wire;

/**
 * Ticket VH.3: up to three virtual displays, run as the shell user in a Shizuku user service. Only typed operations
 * cross the binder, each with bounds ({@link Limits}); only our app's uid may call ({@link CallerGate}). All displays
 * are released when the app's token binder dies or Shizuku destroys the service, and the apps on them close with them.
 */
public final class WindowsService extends Binder {
    private final Context shell;
    private final CallerGate gate;
    private final VirtualDisplayMaker[] displays = new VirtualDisplayMaker[Limits.MAX_WINDOWS];
    private InputInjector input;
    private IBinder owner;
    private final IBinder.DeathRecipient ownerDeath = new IBinder.DeathRecipient() {
        @Override public void binderDied() { releaseAll(); }
    };

    public WindowsService(Context context) {
        gate = new CallerGate(context);
        Context base = context;
        try {
            if (base == null) base = ShellContext.systemContext();
        } catch (Throwable t) {
            base = null;
        }
        shell = base == null ? null : new ShellContext(base);
    }

    public WindowsService() { this(null); }

    @Override
    protected boolean onTransact(int code, Parcel data, Parcel reply, int flags) throws RemoteException {
        if (code == Proto.DESTROY) {
            gate.requireOwnerOrSystem();
            releaseAll();
            System.exit(0);
            return true;
        }
        if (code < Proto.W_OPEN || code > Proto.W_PROBE) return super.onTransact(code, data, reply, flags);
        data.enforceInterface(Proto.WINDOWS_DESCRIPTOR);
        gate.requireOwner();
        String result;
        try {
            int id = data.readInt();
            if (id < 0 || id >= Limits.MAX_WINDOWS) result = Wire.fail(4, "bad window number");
            else switch (code) {
                case Proto.W_OPEN: {
                    Surface s = Surface.CREATOR.createFromParcel(data);
                    int w = data.readInt(), h = data.readInt(), dpi = data.readInt();
                    result = open(id, s, w, h, dpi, data.readStrongBinder());
                    break;
                }
                case Proto.W_START: result = start(id, data.readString()); break;
                case Proto.W_TOUCH: result = touch(id, data.readInt(), data.readFloat(), data.readFloat()); break;
                case Proto.W_KEY: result = key(id, data.readInt()); break;
                case Proto.W_TEXT: result = text(id, data.readString()); break;
                case Proto.W_CLOSE: close(id); result = Wire.ok(4, "closed"); break;
                default: result = probe(id); break;
            }
        } catch (Throwable t) {
            result = Wire.fail(4, Wire.describe(t));
        }
        reply.writeNoException();
        reply.writeString(result);
        return true;
    }

    private synchronized String open(int id, Surface s, int w, int h, int dpi, IBinder token) {
        try {
            if (!Limits.size(w, h, dpi)) return Wire.fail(4, "bad window size");
            if (shell == null) return Wire.fail(4, "the service has no system context");
            close(id);
            try {
                displays[id] = VirtualDisplayMaker.create(shell, "DiyVR window " + id, w, h, dpi, s);
            } catch (Throwable t) {
                return Wire.fail(4, "could not create the virtual screen on Android " + Build.VERSION.SDK_INT + ": " + Wire.describe(t));
            }
        } finally {
            s.release(); // the display holds its own reference
        }
        if (input == null) {
            try { input = new InputInjector(shell); } catch (Throwable ignored) { /* touch will say so */ }
        }
        if (owner == null && token != null) {
            try { token.linkToDeath(ownerDeath, 0); owner = token; }
            catch (RemoteException e) { releaseAll(); return Wire.fail(4, "the app is already gone"); }
        }
        return Wire.ok(4, "open");
    }

    private synchronized String start(int id, String pkg) throws Exception {
        if (!Limits.packageName(pkg)) return Wire.fail(5, "that is not an app name");
        if (displays[id] == null) return Wire.fail(5, "no virtual screen");
        String component = AppLauncher.resolve(pkg);
        if (component == null) return Wire.fail(5, "the app is not installed");
        String error = AppLauncher.start(component, displays[id].displayId);
        return error == null ? Wire.ok(5, "started") : Wire.fail(5, error);
    }

    private synchronized String touch(int id, int action, float x, float y) throws Exception {
        if (!Limits.touch(action, x, y)) return Wire.fail(7, "bad touch");
        if (displays[id] == null || input == null) return Wire.fail(7, "no screen or no input service");
        input.touch(displays[id].displayId, action, x, y);
        return Wire.ok(7, "touch");
    }

    private synchronized String key(int id, int keyCode) throws Exception {
        if (!Limits.key(keyCode)) return Wire.fail(7, "that key is not allowed");
        if (displays[id] == null || input == null) return Wire.fail(7, "no screen or no input service");
        input.key(displays[id].displayId, keyCode);
        return Wire.ok(7, "key");
    }

    /** Typed as key presses of the virtual keyboard's layout. The text itself is never put into a reply or a log. */
    private synchronized String text(int id, String s) throws Exception {
        if (!Limits.text(s)) return Wire.fail(7, "only plain keyboard characters can be typed");
        if (displays[id] == null || input == null) return Wire.fail(7, "no screen or no input service");
        KeyEvent[] events = KeyCharacterMap.load(KeyCharacterMap.VIRTUAL_KEYBOARD).getEvents(s.toCharArray());
        if (events == null) return Wire.fail(7, "these characters have no key");
        long now = SystemClock.uptimeMillis();
        for (KeyEvent e : events) {
            input.send(new KeyEvent(now, now, e.getAction(), e.getKeyCode(), 0, e.getMetaState(), KeyCharacterMap.VIRTUAL_KEYBOARD,
                    0, 0, InputDevice.SOURCE_KEYBOARD), displays[id].displayId);
        }
        return Wire.ok(7, "typed");
    }

    /** "tasks=N;secure=N" for one display. Slow (runs system reports), so the lock is only held to read the display id. */
    private String probe(int id) throws Exception {
        int displayId;
        synchronized (this) {
            if (displays[id] == null) return "tasks=-1;secure=-1";
            displayId = displays[id].displayId;
        }
        int tasks = WindowProbe.tasks(AppLauncher.run(4000, "am", "stack", "list"), displayId);
        int secure = WindowProbe.secure(AppLauncher.run(4000, "dumpsys", "window", "windows"), displayId);
        return "tasks=" + tasks + ";secure=" + secure;
    }

    private synchronized void close(int id) {
        if (displays[id] == null) return;
        try { displays[id].display.release(); } catch (Throwable ignored) { /* nothing more to do */ }
        displays[id] = null;
    }

    private synchronized void releaseAll() {
        for (int i = 0; i < displays.length; i++) close(i);
        if (owner != null) {
            try { owner.unlinkToDeath(ownerDeath, 0); } catch (Throwable ignored) { /* already dead */ }
            owner = null;
        }
    }
}
