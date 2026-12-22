package com.diyvr.eyecameras;

/** A background task that can never take the app down (same pattern as AppWindows' SafeTask). */
abstract class SafeTask implements Runnable {
    abstract void work() throws Exception;

    /** Report the failure. */
    abstract void failed(Throwable t);

    @Override public final void run() {
        try {
            work();
        } catch (Throwable t) {
            try { failed(t); } catch (Throwable ignored) { /* nothing more we can do, but stay alive */ }
        }
    }
}
