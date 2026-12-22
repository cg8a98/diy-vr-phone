package com.diyvr.appwindows.shell;

import android.content.Context;
import android.os.Binder;
import android.os.Build;
import android.os.IBinder;
import android.os.Parcel;
import android.os.RemoteException;
import android.os.SystemClock;
import android.view.KeyEvent;
import android.view.Surface;

import com.diyvr.appwindows.Proto;
import com.diyvr.appwindows.Wire;

/**
 * Ticket 6.1 "Big screen": one 1920x1080 virtual display with one streaming app, and one virtual gamepad tied to it.
 * Same rules as {@link WindowsService}: only our uid ({@link CallerGate}), bounded values only, and everything is
 * released when the app's token dies or Shizuku destroys the service. The gamepad also goes away by itself when the app
 * stops talking for {@link #SILENCE_MS}, so it never outlives a frozen or cut-off app.
 */
public final class BigScreenService extends Binder {
    static final int WIDTH = 1920, HEIGHT = 1080, DPI = 320;
    static final long SILENCE_MS = 3000;
    /** Touches on this screen must not take the real controller's focus away from our app (Android 15+, hidden flag). */
    private static final int STEAL_TOP_FOCUS_DISABLED = 1 << 16;

    private final Context shell;
    private final CallerGate gate;
    private VirtualDisplayMaker display;
    private InputInjector input;
    private UhidPad pad;
    private IBinder owner;
    private long heard;
    private Thread watchdog;
    private final IBinder.DeathRecipient ownerDeath = new IBinder.DeathRecipient() {
        @Override public void binderDied() { release(); }
    };

    public BigScreenService(Context context) {
        gate = new CallerGate(context);
        Context base = context;
        try {
            if (base == null) base = ShellContext.systemContext();
        } catch (Throwable t) {
            base = null;
        }
        shell = base == null ? null : new ShellContext(base);
    }

    public BigScreenService() { this(null); }

    @Override
    protected boolean onTransact(int code, Parcel data, Parcel reply, int flags) throws RemoteException {
        if (code == Proto.DESTROY) {
            gate.requireOwnerOrSystem();
            release();
            System.exit(0);
            return true;
        }
        if (code < Proto.B_OPEN || code > Proto.B_PROBE) return super.onTransact(code, data, reply, flags);
        data.enforceInterface(Proto.BIG_DESCRIPTOR);
        gate.requireOwner();
        String result;
        try {
            switch (code) {
                case Proto.B_OPEN: {
                    Surface s = Surface.CREATOR.createFromParcel(data);
                    result = open(s, data.readStrongBinder());
                    break;
                }
                case Proto.B_START: result = start(data.readString()); break;
                case Proto.B_TOUCH: result = touch(data.readInt(), data.readFloat(), data.readFloat()); break;
                case Proto.B_BACK: result = back(); break;
                case Proto.B_PAD_OPEN: result = padOpen(); break;
                case Proto.B_PAD_REPORT:
                    result = padReport(data.readInt(), data.readInt(), data.readInt(), data.readInt(), data.readInt(),
                            data.readInt(), data.readInt(), data.readInt());
                    break;
                case Proto.B_PAD_CLOSE: padClose(); result = Wire.ok(7, "pad closed"); break;
                case Proto.B_CLOSE: release(); result = Wire.ok(4, "closed"); break;
                default: result = probe(); break;
            }
        } catch (Throwable t) {
            result = Wire.fail(4, Wire.describe(t));
        }
        if (reply != null) { // null for one-way calls
            reply.writeNoException();
            reply.writeString(result);
        }
        return true;
    }

    private synchronized String open(Surface s, IBinder token) {
        try {
            if (shell == null) return Wire.fail(4, "the service has no system context");
            release();
            try {
                int extra = Build.VERSION.SDK_INT >= 35 ? STEAL_TOP_FOCUS_DISABLED : 0;
                display = VirtualDisplayMaker.create(shell, "DiyVR big screen", WIDTH, HEIGHT, DPI, s, extra);
            } catch (Throwable t) {
                return Wire.fail(4, "could not create the virtual screen on Android " + Build.VERSION.SDK_INT + ": " + Wire.describe(t));
            }
        } finally {
            s.release(); // the display holds its own reference
        }
        try { input = new InputInjector(shell); } catch (Throwable ignored) { input = null; }
        if (token != null) {
            try { token.linkToDeath(ownerDeath, 0); owner = token; }
            catch (RemoteException e) { release(); return Wire.fail(4, "the app is already gone"); }
        }
        return Wire.ok(4, "open " + display.flagSet);
    }

    private synchronized String start(String pkg) throws Exception {
        if (!Limits.packageName(pkg)) return Wire.fail(5, "that is not an app name");
        if (display == null) return Wire.fail(5, "no virtual screen");
        String component = AppLauncher.resolve(pkg);
        if (component == null) return Wire.fail(5, "the app is not installed");
        String error = AppLauncher.start(component, display.displayId);
        return error == null ? Wire.ok(5, "started") : Wire.fail(5, error);
    }

    private synchronized String touch(int action, float x, float y) throws Exception {
        if (!Limits.touch(action, x, y)) return Wire.fail(7, "bad touch");
        if (display == null || input == null) return Wire.fail(7, "no screen or no input service");
        input.touch(display.displayId, action, x, y);
        return Wire.ok(7, "touch");
    }

    private synchronized String back() throws Exception {
        if (display == null || input == null) return Wire.fail(7, "no screen or no input service");
        input.key(display.displayId, KeyEvent.KEYCODE_BACK);
        return Wire.ok(7, "back");
    }

    private synchronized String padOpen() {
        if (display == null) return Wire.fail(7, "no virtual screen");
        if (Build.VERSION.SDK_INT < 35) return Wire.fail(7, "the controller needs Android 15 or newer");
        heard = SystemClock.uptimeMillis();
        if (pad != null) return Wire.ok(7, "pad");
        try {
            pad = UhidPad.open(shell, display.display.getDisplay());
        } catch (Throwable t) {
            return Wire.fail(7, "no virtual controller: " + Wire.describe(t));
        }
        startWatchdog();
        return Wire.ok(7, "pad");
    }

    private synchronized String padReport(int buttons, int hat, int lx, int ly, int rx, int ry, int lt, int rt) throws Exception {
        if (!PadReport.valid(buttons, hat, lx, ly, rx, ry, lt, rt)) return Wire.fail(7, "bad controller report");
        if (pad == null) return Wire.fail(7, "no virtual controller");
        heard = SystemClock.uptimeMillis();
        pad.write(PadReport.report(buttons, hat, lx, ly, rx, ry, lt, rt));
        return Wire.ok(7, "report");
    }

    private synchronized void padClose() {
        if (pad == null) return;
        try { pad.write(PadReport.report(0, 0, 0, 0, 0, 0, 0, 0)); } catch (Exception ignored) { /* closing anyway */ }
        pad.close();
        pad = null;
    }

    private void startWatchdog() {
        if (watchdog != null && watchdog.isAlive()) return;
        watchdog = new Thread(new Runnable() {
            @Override public void run() {
                while (true) {
                    try { Thread.sleep(500); } catch (InterruptedException e) { return; }
                    synchronized (BigScreenService.this) {
                        if (pad == null) { watchdog = null; return; }
                        if (SystemClock.uptimeMillis() - heard > SILENCE_MS) { padClose(); watchdog = null; return; }
                    }
                }
            }
        });
        watchdog.setDaemon(true);
        watchdog.start();
    }

    /** "tasks=N;secure=N;pad=0|1" for the display. Slow, so the lock is only held to read the state. */
    private String probe() throws Exception {
        int displayId, hasPad;
        synchronized (this) {
            if (display == null) return "tasks=-1;secure=-1;pad=0";
            displayId = display.displayId;
            hasPad = pad == null ? 0 : 1;
        }
        int tasks = WindowProbe.tasks(AppLauncher.run(4000, "am", "stack", "list"), displayId);
        int secure = WindowProbe.secure(AppLauncher.run(4000, "dumpsys", "window", "windows"), displayId);
        return "tasks=" + tasks + ";secure=" + secure + ";pad=" + hasPad;
    }

    private synchronized void release() {
        padClose(); // before the display it is tied to
        if (display != null) {
            try { display.display.release(); } catch (Throwable ignored) { /* nothing more to do */ }
            display = null;
        }
        input = null;
        if (owner != null) {
            try { owner.unlinkToDeath(ownerDeath, 0); } catch (Throwable ignored) { /* already dead */ }
            owner = null;
        }
    }
}
