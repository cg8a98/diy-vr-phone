package com.diyvr.appwindows;

import android.app.Activity;
import android.content.ComponentName;
import android.content.ServiceConnection;
import android.os.Binder;
import android.os.IBinder;
import android.os.Parcel;
import android.view.Surface;

import com.diyvr.appwindows.shell.WindowsService;

import java.util.concurrent.ConcurrentLinkedQueue;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

import rikka.shizuku.Shizuku;

/**
 * The app side of the windows (ticket VH.3). Every call to the shell service runs on a background thread; answers come
 * back through {@link #pollResult()} as "window|op|text". Probes have their own thread so they never delay touches.
 */
public final class WindowsHost {
    private final Activity activity;
    private final ShizukuGate gate;
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private final ExecutorService prober = Executors.newSingleThreadExecutor();
    private final ConcurrentLinkedQueue<String> results = new ConcurrentLinkedQueue<>();
    private final Binder ownerToken = new Binder();
    private volatile IBinder service;
    private volatile String serviceState = "none";
    private boolean bound;
    private Shizuku.UserServiceArgs args;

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

    public WindowsHost(Activity activity) {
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
            args = new Shizuku.UserServiceArgs(new ComponentName(activity.getPackageName(), WindowsService.class.getName()))
                    .processNameSuffix("windows").tag("diyvr-windows").version(1).daemon(false).debuggable(false);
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

    public void open(final int id, final WindowSurface target, final int w, final int h, final int dpi) {
        worker.execute(new Task(id, "open", 4) {
            @Override void work() {
                // Read once: the render thread may release the surface at any moment.
                Surface surface = target.surface();
                if (surface == null) { results.add(id + "|open|" + Wire.fail(4, "the picture surface is not ready")); return; }
                Parcel d = start(id);
                surface.writeToParcel(d, 0);
                d.writeInt(w); d.writeInt(h); d.writeInt(dpi);
                d.writeStrongBinder(ownerToken);
                results.add(id + "|open|" + call(Proto.W_OPEN, d));
            }
        });
    }

    public void startApp(final int id, final String pkg) {
        worker.execute(new Task(id, "start", 5) {
            @Override void work() {
                Parcel d = start(id);
                d.writeString(pkg);
                results.add(id + "|start|" + call(Proto.W_START, d));
            }
        });
    }

    public void touch(final int id, final int action, final float x, final float y) {
        worker.execute(new Task(id, "input", 7) {
            @Override void work() {
                Parcel d = start(id);
                d.writeInt(action); d.writeFloat(x); d.writeFloat(y);
                report(id, call(Proto.W_TOUCH, d));
            }
        });
    }

    public void key(final int id, final int keyCode) {
        worker.execute(new Task(id, "input", 7) {
            @Override void work() {
                Parcel d = start(id);
                d.writeInt(keyCode);
                report(id, call(Proto.W_KEY, d));
            }
        });
    }

    public void text(final int id, final String text) {
        worker.execute(new Task(id, "input", 7) {
            @Override void work() {
                Parcel d = start(id);
                d.writeString(text);
                report(id, call(Proto.W_TEXT, d));
            }
        });
    }

    public void close(final int id) {
        worker.execute(new Task(id, "close", 4) {
            @Override void work() {
                call(Proto.W_CLOSE, start(id));
            }
        });
    }

    public void probe(final int id) {
        prober.execute(new Task(id, "probe", 4) {
            @Override void work() {
                results.add(id + "|probe|" + call(Proto.W_PROBE, start(id)));
            }
        });
    }

    /** A task whose failure comes back as an ordinary answer, "window|op|step:fail:why". */
    private abstract class Task extends SafeTask {
        private final int id, step;
        private final String op;

        Task(int id, String op, int step) { this.id = id; this.op = op; this.step = step; }

        @Override void failed(Throwable t) { results.add(id + "|" + op + "|" + Wire.fail(step, Wire.describe(t))); }
    }

    private void report(int id, String r) {
        if (r != null && r.contains(":fail:")) results.add(id + "|input|" + r);
    }

    private static Parcel start(int id) {
        Parcel d = Parcel.obtain();
        d.writeInterfaceToken(Proto.WINDOWS_DESCRIPTOR);
        d.writeInt(id);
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
