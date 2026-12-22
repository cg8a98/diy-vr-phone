package com.diyvr.appwindows.shell;

/** Bounds on everything that crosses the binder. No android imports, so it can be checked with plain javac. */
final class Limits {
    private Limits() {}

    static final int MAX_WINDOWS = 3;
    static final int MAX_TEXT = 256;

    static boolean packageName(String s) {
        return s != null && s.length() <= 200 && s.matches("[A-Za-z][A-Za-z0-9_]*(\\.[A-Za-z][A-Za-z0-9_]*)+");
    }

    static boolean size(int w, int h, int dpi) {
        return w >= 320 && w <= 1920 && h >= 240 && h <= 1200 && dpi >= 120 && dpi <= 480;
    }

    static boolean touch(int action, float x, float y) {
        return action >= 0 && action <= 2 && x >= 0 && x <= 4096 && y >= 0 && y <= 4096; // false for NaN too
    }

    /** Typing and navigation keys only: never home, power, volume or recent apps. */
    static boolean key(int code) {
        return code == 4                       // back
                || (code >= 7 && code <= 16)   // digits
                || (code >= 19 && code <= 23)  // d-pad
                || (code >= 29 && code <= 56)  // letters, comma, period
                || (code >= 61 && code <= 62)  // tab, space
                || (code >= 66 && code <= 77)  // enter, delete, punctuation
                || code == 81 || code == 92 || code == 93 || code == 111 || code == 112 || code == 122 || code == 123;
    }

    /**
     * Length and no control characters except newline, tab and backspace. Which characters have a key is decided while
     * typing ({@link TextPlan}).
     */
    static boolean text(String s) {
        if (s == null || s.isEmpty() || s.length() > MAX_TEXT) return false;
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            if (Character.isISOControl(c) && c != '\n' && c != '\t' && c != '\b') return false;
        }
        return true;
    }
}
