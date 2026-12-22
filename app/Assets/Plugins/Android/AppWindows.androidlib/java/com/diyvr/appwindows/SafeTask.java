package com.diyvr.appwindows;

/**
 * A background task that can never take the app down: an uncaught exception on an executor thread kills the whole
 * process, so everything is caught and handed to {@link #failed}. No android imports (checked with plain javac).
 */
abstract class SafeTask implements Runnable {
    abstract void work() throws Exception;

    /** Answer the caller with a failure result. */
    abstract void failed(Throwable t);

    @Override public final void run() {
        try {
            work();
        } catch (Throwable t) {
            try { failed(t); } catch (Throwable ignored) { /* nothing more we can do, but stay alive */ }
        }
    }
}
