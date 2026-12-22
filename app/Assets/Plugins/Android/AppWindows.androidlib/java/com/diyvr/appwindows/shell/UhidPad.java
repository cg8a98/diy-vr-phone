package com.diyvr.appwindows.shell;

import android.content.Context;
import android.hardware.input.InputManager;
import android.os.Process;
import android.system.Os;
import android.system.OsConstants;
import android.view.Display;

import java.io.FileDescriptor;
import java.nio.ByteOrder;

/**
 * Ticket 6.1: one virtual gamepad (/dev/uhid, which the shell user may open through its "uhid" group) tied to one
 * display, as scrcpy's UhidManager does (Apache 2.0; re-written here). Android 15+ only: before that a device made this
 * way cannot be tied to a virtual display and its presses would go to whatever has focus, which is our own app.
 * Closing the file (also what the kernel does when this process dies) removes the device.
 */
final class UhidPad {
    static final String NAME = "DiyVR virtual gamepad";

    private final InputManager inputManager;
    private final String port = "diyvr-pad:" + Process.myPid();
    private FileDescriptor fd;

    private UhidPad(InputManager inputManager) { this.inputManager = inputManager; }

    static UhidPad open(Context shell, Display display) throws Exception {
        InputManager im = (InputManager) shell.getSystemService(Context.INPUT_SERVICE);
        String uniqueId = (String) Display.class.getMethod("getUniqueId").invoke(display);
        if (im == null || uniqueId == null) throw new IllegalStateException("no input service or screen id");
        UhidPad pad = new UhidPad(im);
        // Tie first: if the system refuses, no device is ever made.
        InputManager.class.getMethod("addUniqueIdAssociationByPort", String.class, String.class)
                .invoke(im, pad.port, uniqueId);
        try {
            pad.fd = Os.open("/dev/uhid", OsConstants.O_RDWR, 0);
            byte[] req = PadReport.create(NAME, pad.port, ByteOrder.nativeOrder());
            Os.write(pad.fd, req, 0, req.length);
            pad.write(PadReport.report(0, 0, 0, 0, 0, 0, 0, 0));
        } catch (Exception e) {
            pad.close();
            throw e;
        }
        return pad;
    }

    void write(byte[] report) throws Exception {
        if (fd == null) return;
        byte[] req = PadReport.input(report, ByteOrder.nativeOrder());
        Os.write(fd, req, 0, req.length);
    }

    void close() {
        if (fd != null) {
            try { Os.close(fd); } catch (Exception ignored) { /* already gone */ }
            fd = null;
        }
        try {
            InputManager.class.getMethod("removeUniqueIdAssociationByPort", String.class).invoke(inputManager, port);
        } catch (Exception ignored) { /* nothing left to remove */ }
    }
}
