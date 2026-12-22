package com.diyvr.appwindows;

import android.os.Handler;
import android.os.Looper;
import android.view.Surface;

import com.diyvr.cinema.GlBlitter;

/** One window's picture: a render source for Unity's render thread, drawing a virtual display's Surface into a texture. */
public final class WindowSurface {
    private final GlBlitter blitter = new GlBlitter();
    private final Handler main = new Handler(Looper.getMainLooper());
    private final int width, height;
    private volatile boolean ready;
    private volatile String error = "";
    private volatile int frames;

    public WindowSurface(int width, int height) {
        this.width = width;
        this.height = height;
    }

    public void renderInit() {
        try {
            String problem = blitter.init(main);
            if (problem != null) { error = problem; return; }
            blitter.setOutputSize(width, height);
            ready = true;
        } catch (Throwable t) {
            error = "render thread setup failed: " + t;
        }
    }

    public void renderUpdate() {
        try {
            if (ready && blitter.drawIfNewFrame()) frames++;
        } catch (Throwable t) {
            error = "render thread update failed: " + t;
        }
    }

    public void renderRelease() {
        ready = false;
        try { blitter.release(); } catch (Throwable t) { error = "render thread release failed: " + t; }
    }

    public boolean isReady() { return ready; }
    public String getError() { return error; }
    public int getFrames() { return frames; }
    public int getTextureId() { return blitter.getOutTexture(); }
    Surface surface() { return ready ? blitter.getSurface() : null; }
}
