package com.diyvr.appwindows;

/** Binder protocol between the app and the shell service (hand-written, so no AIDL build step is needed). */
public final class Proto {
    private Proto() {}

    public static final String DESCRIPTOR = "com.diyvr.appwindows.IAppWindowService";
    public static final int CREATE_DISPLAY = 1; // Surface, int w, int h, int dpi, IBinder ownerToken -> wire string
    public static final int START_APP = 2;      // String comma-separated package names, tried in order -> wire string
    public static final int TOUCH = 3;          // int action, float x, float y -> wire string
    public static final int KEY = 4;            // int keyCode (action down + up) -> wire string
    public static final int RESIZE = 5;         // int w, int h, int dpi -> wire string
    public static final int RELEASE = 6;        // -> wire string
    public static final int INFO = 7;           // -> text: Android version and uid, nothing else
    /** Shizuku's reserved "destroy" transaction: the service process exits. */
    public static final int DESTROY = 16777115;

    // Ticket VH.3, the several-windows service (every call starts with the window number 0..2).
    public static final String WINDOWS_DESCRIPTOR = "com.diyvr.appwindows.IWindowsService";
    public static final int W_OPEN = 1;  // Surface, int w, int h, int dpi, IBinder ownerToken
    public static final int W_START = 2; // String one package name
    public static final int W_TOUCH = 3; // int action, float x, float y
    public static final int W_KEY = 4;   // int keyCode from the allowed list
    public static final int W_TEXT = 5;  // String plain ASCII, at most 256
    public static final int W_CLOSE = 6;
    public static final int W_PROBE = 7; // -> "tasks=N;secure=N"

    // Ticket 6.1, the big screen service.
    public static final String BIG_DESCRIPTOR = "com.diyvr.appwindows.IBigScreenService";
    public static final int B_OPEN = 1;       // Surface, IBinder ownerToken
    public static final int B_START = 2;      // String one package name
    public static final int B_TOUCH = 3;      // int action, float x, float y
    public static final int B_BACK = 4;
    public static final int B_PAD_OPEN = 5;
    public static final int B_PAD_REPORT = 6; // int buttons, hat, lx, ly, rx, ry, lt, rt (one-way)
    public static final int B_PAD_CLOSE = 7;
    public static final int B_CLOSE = 8;
    public static final int B_PROBE = 9;      // -> "tasks=N;secure=N;pad=N"

    public static final int ACTION_DOWN = 0;
    public static final int ACTION_UP = 1;
    public static final int ACTION_MOVE = 2;
}
