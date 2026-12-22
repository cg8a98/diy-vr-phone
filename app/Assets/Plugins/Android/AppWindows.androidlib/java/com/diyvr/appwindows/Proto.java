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

    public static final int ACTION_DOWN = 0;
    public static final int ACTION_UP = 1;
    public static final int ACTION_MOVE = 2;
}
