package com.diyvr.appwindows;

/**
 * The one text format every step result travels in, between the shell service, this app and the Unity side:
 * "step:state:text" with step 1..7 and state ok, fail or wait. The text may contain colons. No app content, no
 * screen content: only step names, Android version numbers and error texts.
 */
public final class Wire {
    private Wire() {}

    public static String ok(int step, String text) { return step + ":ok:" + clean(text); }
    public static String fail(int step, String text) { return step + ":fail:" + clean(text); }
    public static String wait(int step, String text) { return step + ":wait:" + clean(text); }

    /** One line, no newlines (the parser splits on the first two colons only). */
    static String clean(String s) {
        if (s == null) return "";
        s = s.replace('\n', ' ').replace('\r', ' ').trim();
        return s.length() > 300 ? s.substring(0, 300) : s;
    }

    /** "SecurityException: text" style short description of a failure, following the cause chain once. */
    public static String describe(Throwable t) {
        if (t instanceof java.lang.reflect.InvocationTargetException && t.getCause() != null) t = t.getCause();
        return t.getClass().getSimpleName() + ": " + t.getMessage();
    }
}
