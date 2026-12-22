package com.diyvr.appwindows.shell;

import android.content.Context;
import android.os.SystemClock;
import android.view.InputDevice;
import android.view.InputEvent;
import android.view.KeyCharacterMap;
import android.view.KeyEvent;
import android.view.MotionEvent;

import java.lang.reflect.Method;

/**
 * Sends touch and key events to one display. Hidden API: InputManager.injectInputEvent and InputEvent.setDisplayId
 * (the same two calls scrcpy uses, Apache 2.0; re-written here). The shell user holds the INJECT_EVENTS permission.
 */
final class InputInjector {
    private static final int MODE_ASYNC = 0;

    private final Object inputManager;
    private final Method inject;
    private final Method setDisplayId;
    private long downTime;
    private final MotionEvent.PointerProperties[] props = {new MotionEvent.PointerProperties()};
    private final MotionEvent.PointerCoords[] coords = {new MotionEvent.PointerCoords()};

    InputInjector(Context shell) throws Exception {
        inputManager = shell.getSystemService(Context.INPUT_SERVICE);
        if (inputManager == null) throw new IllegalStateException("no input service");
        inject = inputManager.getClass().getMethod("injectInputEvent", InputEvent.class, int.class);
        setDisplayId = InputEvent.class.getMethod("setDisplayId", int.class);
        props[0].id = 0;
        props[0].toolType = MotionEvent.TOOL_TYPE_FINGER;
    }

    /** action: 0 down, 1 up, 2 move. x, y in display pixels. */
    void touch(int displayId, int action, float x, float y) throws Exception {
        long now = SystemClock.uptimeMillis();
        if (action == 0) downTime = now;
        coords[0].clear();
        coords[0].x = x;
        coords[0].y = y;
        coords[0].pressure = action == 1 ? 0f : 1f;
        coords[0].size = 1f;
        MotionEvent e = MotionEvent.obtain(downTime, now, action, 1, props, coords, 0, 0, 1f, 1f, 0, 0,
                InputDevice.SOURCE_TOUCHSCREEN, 0);
        try {
            send(e, displayId);
        } finally {
            e.recycle();
        }
    }

    /** A full key press (down then up), e.g. KeyEvent.KEYCODE_BACK. */
    void key(int displayId, int keyCode) throws Exception {
        long now = SystemClock.uptimeMillis();
        for (int action = KeyEvent.ACTION_DOWN; action <= KeyEvent.ACTION_UP; action++) {
            KeyEvent k = new KeyEvent(now, now, action, keyCode, 0, 0, KeyCharacterMap.VIRTUAL_KEYBOARD, 0, 0,
                    InputDevice.SOURCE_KEYBOARD);
            send(k, displayId);
        }
    }

    private void send(InputEvent e, int displayId) throws Exception {
        setDisplayId.invoke(e, displayId);
        Object ok = inject.invoke(inputManager, e, MODE_ASYNC);
        if (ok instanceof Boolean && !((Boolean) ok)) throw new IllegalStateException("the system refused the event (injectInputEvent returned false)");
    }
}
