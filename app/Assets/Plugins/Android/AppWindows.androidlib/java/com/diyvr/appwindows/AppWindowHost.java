package com.diyvr.appwindows;

import android.app.Activity;
import android.content.ComponentName;
import android.content.ServiceConnection;
import android.os.Binder;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.Parcel;
import android.view.Surface;

import com.diyvr.appwindows.shell.AppWindowService;
import com.diyvr.cinema.GlBlitter;

import java.util.concurrent.ConcurrentLinkedQueue;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.atomic.AtomicInteger;

import rikka.shizuku.Shizuku;

/**
 * The app side of the trial. Unity creates one of these (AndroidJavaObject) and
 *  - calls the begin... methods, which run on a background thread and put a {@link Wire} string in the result queue
 *    (the Unity main thread never waits for the shell service);
 *  - registers it as a render source: renderInit / renderUpdate / renderRelease run on Unity's render thread, where
 *    {@link GlBlitter} draws the virtual screen's Surface into a Unity texture.
 */
public final class AppWindowHost {
    private final Activity activity;
    public final ShizukuGate gate;
    private final GlBlitter blitter = new GlBlitter();
    private final Handler main = new Handler(Looper.getMainLooper());
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private final ConcurrentLinkedQueue<String> results = new ConcurrentLinkedQueue<>();
    private final Binder ownerToken = new Binder(); // the service watches this one; when the app dies it releases the display
    private final AtomicInteger frames = new AtomicInteger();
    private volatile IBinder service;
    private volatile String serviceState = "none"; // none, binding, connected, lost
    private volatile boolean glReady;
    private volatile String glError = "";
    private volatile int wantW = 1280, wantH = 800;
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

    public AppWindowHost(Activity activity) {
        this.activity = activity;
        this.gate = new ShizukuGate(activity);
    }

    // ---- Shizuku state (cheap, call every second or so) ------------------------------------------------------
    public String shizukuState() { return gate.state(); }
    public void requestPermission() { gate.requestPermission(); }
    public String serviceState() { return serviceState; }
    public String pollResult() { String r = results.poll(); return r == null ? "" : r; }
    public int framesDrawn() { return frames.get(); }

    // ---- the service ---------------------------------------------------------------------------------------------
    /** Starts (binds) the shell service. Needs Shizuku permission. The answer arrives through serviceState(). */
    public synchronized void bindService() {
        if (bound) return;
        try {
            args = new Shizuku.UserServiceArgs(new ComponentName(activity.getPackageName(), AppWindowService.class.getName()))
                    .processNameSuffix("appwin").tag("diyvr-appwin").version(1).daemon(false).debuggable(false);
            serviceState = "binding";
            Shizuku.bindUserService(args, connection);
            bound = true;
        } catch (Throwable t) {
            serviceState = "lost";
            results.add(Wire.fail(4, "could not start the shell service: " + Wire.describe(t)));
        }
    }

    public synchronized void unbindService() {
        releaseDisplay();
        if (bound) {
            try { Shizuku.unbindUserService(args, connection, true); } catch (Throwable ignored) { /* Shizuku already gone */ }
            bound = false;
        }
        service = null;
        serviceState = "none";
    }

    /** Step 4. Needs the render thread to have run renderInit (isGlReady). */
    public void beginCreateDisplay(final int w, final int h, final int dpi) {
        wantW = w;
        wantH = h;
        worker.execute(new Task(4) {
            @Override void work() {
                Surface s = blitter.getSurface();
                if (!glReady || s == null) { results.add(Wire.fail(4, "the picture surface is not ready: " + glError)); return; }
                Parcel data = Parcel.obtain();
                data.writeInterfaceToken(Proto.DESCRIPTOR);
                s.writeToParcel(data, 0);
                data.writeInt(w); data.writeInt(h); data.writeInt(dpi);
                data.writeStrongBinder(ownerToken);
                results.add(call(Proto.CREATE_DISPLAY, data, 4));
            }
        });
    }

    /** Step 5. packages: comma separated, tried in order. */
    public void beginStartApp(final String packages) {
        worker.execute(new Task(5) {
            @Override void work() {
                Parcel d = start();
                d.writeString(packages);
                results.add(call(Proto.START_APP, d, 5));
            }
        });
    }

    /** Step 7. action 0 down, 1 up, 2 move; x and y in display pixels. Only failures and "up" are reported back. */
    public void beginTouch(final int action, final float x, final float y) {
        worker.execute(new Task(7) {
            @Override void work() {
                Parcel d = start();
                d.writeInt(action); d.writeFloat(x); d.writeFloat(y);
                String r = call(Proto.TOUCH, d, 7);
                if (action == Proto.ACTION_UP || r.contains(":fail:")) results.add(r);
            }
        });
    }

    public void beginKey(final int keyCode) {
        worker.execute(new Task(7) {
            @Override void work() {
                Parcel d = start();
                d.writeInt(keyCode);
                results.add(call(Proto.KEY, d, 7));
            }
        });
    }

    public void beginResize(final int w, final int h, final int dpi) {
        wantW = w;
        wantH = h;
        worker.execute(new Task(4) {
            @Override void work() {
                Parcel d = start();
                d.writeInt(w); d.writeInt(h); d.writeInt(dpi);
                String r = call(Proto.RESIZE, d, 4);
                if (r.contains(":fail:")) results.add(r);
            }
        });
    }

    /** Closes the virtual screen (and with it the app on it). */
    public void releaseDisplay() {
        worker.execute(new Task(4) {
            @Override void work() { call(Proto.RELEASE, start(), 4); }
        });
    }

    /** What the shell side reports about itself: Android version and user id. */
    public String serviceInfo() {
        IBinder b = service;
        if (b == null) return "";
        Parcel d = start(), r = Parcel.obtain();
        try {
            b.transact(Proto.INFO, d, r, 0);
            r.readException();
            return r.readString();
        } catch (Throwable t) {
            return "";
        } finally {
            d.recycle(); r.recycle();
        }
    }

    /** A task whose failure comes back as an ordinary {@link Wire} result. */
    private abstract class Task extends SafeTask {
        private final int step;

        Task(int step) { this.step = step; }

        @Override void failed(Throwable t) { results.add(Wire.fail(step, Wire.describe(t))); }
    }

    private Parcel start() {
        Parcel d = Parcel.obtain();
        d.writeInterfaceToken(Proto.DESCRIPTOR);
        return d;
    }

    private String call(int code, Parcel data, int step) {
        IBinder b = service;
        Parcel reply = Parcel.obtain();
        try {
            if (b == null) return Wire.fail(step, "the shell service is not connected (" + serviceState + ")");
            b.transact(code, data, reply, 0);
            reply.readException();
            return reply.readString();
        } catch (Throwable t) {
            return Wire.fail(step, "call to the shell service failed: " + Wire.describe(t));
        } finally {
            data.recycle();
            reply.recycle();
        }
    }

    // ---- render thread (called through GL.IssuePluginEvent) --------------------------------------------------------
    public void renderInit() {
        try {
            String problem = blitter.init(main);
            if (problem != null) glError = problem; else { glReady = true; blitter.setOutputSize(wantW, wantH); }
        } catch (Throwable t) {
            glError = "render thread setup failed: " + t;
        }
    }

    public void renderUpdate() {
        try {
            if (!glReady) return;
            if (blitter.getOutWidth() != wantW || blitter.getOutHeight() != wantH) blitter.setOutputSize(wantW, wantH);
            if (blitter.drawIfNewFrame()) frames.incrementAndGet();
        } catch (Throwable t) {
            glError = "render thread update failed: " + t;
        }
    }

    public void renderRelease() {
        try { blitter.release(); } catch (Throwable t) { glError = "render thread release failed: " + t; }
        glReady = false;
    }

    public boolean isGlReady() { return glReady; }
    public String getGlError() { return glError; }
    public int getTextureId() { return blitter.getOutTexture(); }
    public int getTextureWidth() { return blitter.getOutWidth(); }
    public int getTextureHeight() { return blitter.getOutHeight(); }
    public int getTextureVersion() { return blitter.getTextureVersion(); }
}
