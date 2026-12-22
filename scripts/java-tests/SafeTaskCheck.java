package com.diyvr.appwindows;

/** A throwing background task must answer with a failure, never let the exception out. */
public final class SafeTaskCheck {
    private SafeTaskCheck() {}

    public static void run() {
        final String[] seen = new String[1];
        SafeTask task = new SafeTask() {
            @Override void work() { throw new IllegalStateException("released"); }
            @Override void failed(Throwable t) { seen[0] = t.getMessage(); throw new Error("even this"); }
        };
        task.run(); // would throw if anything escaped
        if (!"released".equals(seen[0])) throw new AssertionError("the failure was not reported");
    }
}
