package com.diyvr.appwindows;

import android.app.Activity;
import android.content.ComponentName;
import android.content.ServiceConnection;
import android.os.Binder;
import android.os.IBinder;
import android.os.Parcel;
import android.view.Surface;

import com.diyvr.appwindows.shell.BigScreenService;

import java.util.concurrent.ConcurrentLinkedQueue;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

import rikka.shizuku.Shizuku;

/**
 * The app side of ticket 6.1. Calls run on background threads; answers come back through {@link #pollResult()} as
 * "op|text". Controller reports are one-way binder calls, sent in order on their own thread.
 */
public final class BigScreenHost {
    private final Activity activity;
    private final ShizukuGate gate;
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private final ExecutorService padWorker = Executors.newSingleThreadExecutor();
    private final ExecutorService prober = Executors.newSingleThreadExecutor();
    private final ConcurrentLinkedQueue<String> results = new ConcurrentLinkedQueue<>();
    private final Binder ownerToken = new Binder();
    private volatile IBinder service;
    private volatile String serviceState = "none";
    private boolean bound;
    private Shizuku.UserServiceArgs args;

    // The newest controller state; an unsent older one is replaced.
    private final int[] next = new int[8];
    private boolean queued;
    private final Runnable sendPad = new SafeTask() {
        @Override void work() {
            Parcel d = start();
            synchronized (next) {
                queued = false;
                for (int v : next) d.writeInt(v);
            }
            IBinder b = service;
            try {
                if (b != null) b.transact(Proto.B_PAD_REPORT, d, null, IBinder.FLAG_ONEWAY);
            } catch (Throwable ignored) { /* the state check notices a dead helper */ } finally {
                d.recycle();
            }
        }
        @Override void failed(Throwable t) { results.add("pad|" + Wire.fail(7, Wire.describe(t))); }
    };

    private final ServiceConnection connection = new ServiceConnection() {
        @Override public void onServiceConnected(ComponentName name, IBinder binder) {
            service = binder;
            serviceState = binder != null && binder.pingBinder() ? "connected" : "lost";
        }
        @Override public void onServiceDisconnected(ComponentName name) {
            service = null;
            serviceState = "lost";
        }
    };

    public BigScreenHost(Activity activity) {
        this.activity = activity;
        this.gate = new ShizukuGate(activity);
    }

    public String shizukuState() { return gate.state(); }
    public void requestPermission() { gate.requestPermission(); }
    public String pollResult() { String r = results.poll(); return r == null ? "" : r; }

    public String serviceState() {
        IBinder b = service;
        if (b != null && !b.isBinderAlive()) { service = null; serviceState = "lost"; }
        return serviceState;
    }

    public synchronized void bindService() {
        if (bound) return;
        try {
            args = new Shizuku.UserServiceArgs(new ComponentName(activity.getPackageName(), BigScreenService.class.getName()))
                    .processNameSuffix("bigscreen").tag("diyvr-bigscreen").version(1).daemon(false).debuggable(false);
            serviceState = "binding";
            Shizuku.bindUserService(args, connection);
            bound = true;
        } catch (Throwable t) {
            serviceState = "lost";
        }
    }

    public synchronized void unbindService() {
        if (bound) {
            try { Shizuku.unbindUserService(args, connection, true); } catch (Throwable ignored) { /* Shizuku already gone */ }
            bound = false;
        }
        service = null;
        serviceState = "none";
    }

    public void open(final WindowSurface target) {
        worker.execute(new Task("open", 4) {
            @Override void work() {
                Surface surface = target.surface();
                if (surface == null) { results.add("open|" + Wire.fail(4, "the picture surface is not ready")); return; }
                Parcel d = start();
                surface.writeToParcel(d, 0);
                d.writeStrongBinder(ownerToken);
                results.add("open|" + call(Proto.B_OPEN, d));
            }
        });
    }

    public void startApp(final String pkg) {
        worker.execute(new Task("start", 5) {
            @Override void work() {
                Parcel d = start();
                d.writeString(pkg);
                results.add("start|" + call(Proto.B_START, d));
            }
        });
    }

    public void touch(final int action, final float x, final float y) {
        worker.execute(new Task("input", 7) {
            @Override void work() {
                Parcel d = start();
                d.writeInt(action); d.writeFloat(x); d.writeFloat(y);
                report(call(Proto.B_TOUCH, d));
            }
        });
    }

    public void back() {
        worker.execute(new Task("input", 7) {
            @Override void work() { report(call(Proto.B_BACK, start())); }
        });
    }

    public void padOpen() {
        padWorker.execute(new Task("pad", 7) {
            @Override void work() { results.add("pad|" + call(Proto.B_PAD_OPEN, start())); }
        });
    }

    public void pad(int buttons, int hat, int lx, int ly, int rx, int ry, int lt, int rt) {
        synchronized (next) {
            next[0] = buttons; next[1] = hat; next[2] = lx; next[3] = ly;
            next[4] = rx; next[5] = ry; next[6] = lt; next[7] = rt;
            if (queued) return;
            queued = true;
        }
        padWorker.execute(sendPad);
    }

    public void padClose() {
        padWorker.execute(new Task("padclose", 7) {
            @Override void work() { call(Proto.B_PAD_CLOSE, start()); }
        });
    }

    public void probe() {
        prober.execute(new Task("probe", 4) {
            @Override void work() { results.add("probe|" + call(Proto.B_PROBE, start())); }
        });
    }

    /** Closes the gamepad, the screen and the app on it, then lets the helper process go. */
    public void close() {
        worker.execute(new Task("close", 4) {
            @Override void work() {
                call(Proto.B_CLOSE, start());
                unbindService();
            }
        });
    }

    private abstract class Task extends SafeTask {
        private final String op;
        private final int step;

        Task(String op, int step) { this.op = op; this.step = step; }

        @Override void failed(Throwable t) { results.add(op + "|" + Wire.fail(step, Wire.describe(t))); }
    }

    private void report(String r) {
        if (r != null && r.contains(":fail:")) results.add("input|" + r);
    }

    private static Parcel start() {
        Parcel d = Parcel.obtain();
        d.writeInterfaceToken(Proto.BIG_DESCRIPTOR);
        return d;
    }

    private String call(int code, Parcel data) {
        IBinder b = service;
        Parcel reply = Parcel.obtain();
        try {
            if (b == null) return Wire.fail(4, "the helper is not connected");
            b.transact(code, data, reply, 0);
            reply.readException();
            return reply.readString();
        } catch (Throwable t) {
            return Wire.fail(4, "call to the helper failed: " + Wire.describe(t));
        } finally {
            data.recycle();
            reply.recycle();
        }
    }
}
