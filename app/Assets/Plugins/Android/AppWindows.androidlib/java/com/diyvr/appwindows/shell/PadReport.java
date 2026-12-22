package com.diyvr.appwindows.shell;

import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.charset.StandardCharsets;

/**
 * Ticket 6.1: the virtual controller's HID description, its 13-byte input report and the two /dev/uhid requests
 * (Linux include/uapi/linux/uhid.h). No android imports, so plain javac checks it.
 *
 * The layout is the one Android documents for gamepads: left stick X/Y, right stick Z/Rz, triggers on the Brake and
 * Accelerator usages, hat switch for the D-pad, buttons numbered like Linux's BTN_GAMEPAD block. The uhid request
 * layout and the button bit order follow scrcpy (Apache 2.0, https://github.com/Genymobile/scrcpy), re-written here.
 */
final class PadReport {
    private PadReport() {}

    static final int SIZE = 15;
    static final int BUTTON_MASK = 0x7FFF;

    static final byte[] DESCRIPTOR = bytes(
            0x05, 0x01, 0x09, 0x05, 0xA1, 0x01, 0xA1, 0x00,
            // X, Y, Z, Rz: signed 16 bit
            0x09, 0x30, 0x09, 0x31, 0x09, 0x32, 0x09, 0x35,
            0x16, 0x01, 0x80, 0x26, 0xFF, 0x7F, 0x75, 0x10, 0x95, 0x04, 0x81, 0x02,
            // Brake (left trigger), Accelerator (right trigger): 0..32767
            0x05, 0x02, 0x09, 0xC5, 0x09, 0xC4,
            0x15, 0x00, 0x26, 0xFF, 0x7F, 0x75, 0x10, 0x95, 0x02, 0x81, 0x02,
            // 16 buttons
            0x05, 0x09, 0x19, 0x01, 0x29, 0x10, 0x15, 0x00, 0x25, 0x01, 0x95, 0x10, 0x75, 0x01, 0x81, 0x02,
            // Hat switch 1..8, 0 = centred (null state), then 4 bits of padding
            0x05, 0x01, 0x09, 0x39, 0x15, 0x01, 0x25, 0x08, 0x75, 0x04, 0x95, 0x01, 0x81, 0x42,
            0x75, 0x04, 0x95, 0x01, 0x81, 0x03,
            0xC0, 0xC0);

    private static byte[] bytes(int... v) {
        byte[] b = new byte[v.length];
        for (int i = 0; i < v.length; i++) b[i] = (byte) v[i];
        return b;
    }

    static boolean valid(int buttons, int hat, int lx, int ly, int rx, int ry, int lt, int rt) {
        return (buttons & ~BUTTON_MASK) == 0 && hat >= 0 && hat <= 8 && axis(lx) && axis(ly) && axis(rx) && axis(ry)
                && trigger(lt) && trigger(rt);
    }

    private static boolean axis(int v) { return v >= -32767 && v <= 32767; }

    private static boolean trigger(int v) { return v >= 0 && v <= 32767; }

    /** Little endian: lx, ly, rx, ry, lt, rt, buttons (all 16 bit), hat. */
    static byte[] report(int buttons, int hat, int lx, int ly, int rx, int ry, int lt, int rt) {
        ByteBuffer b = ByteBuffer.allocate(SIZE).order(ByteOrder.LITTLE_ENDIAN);
        b.putShort((short) lx).putShort((short) ly).putShort((short) rx).putShort((short) ry);
        b.putShort((short) lt).putShort((short) rt).putShort((short) buttons).put((byte) hat);
        return b.array();
    }

    private static final int UHID_CREATE2 = 11, UHID_INPUT2 = 12;
    private static final short BUS_VIRTUAL = 6;

    /** struct uhid_event, type UHID_CREATE2: name[128] phys[64] uniq[64] rd_size bus vendor product version country rd_data. */
    static byte[] create(String name, String phys, ByteOrder order) {
        ByteBuffer b = ByteBuffer.allocate(280 + DESCRIPTOR.length).order(order);
        b.putInt(UHID_CREATE2);
        put(b, name, 127);
        b.position(4 + 128);
        put(b, phys, 63);
        b.position(4 + 256);
        b.putShort((short) DESCRIPTOR.length).putShort(BUS_VIRTUAL).putInt(0).putInt(0).putInt(0).putInt(0);
        b.put(DESCRIPTOR);
        return b.array();
    }

    private static void put(ByteBuffer b, String s, int max) {
        byte[] v = s.getBytes(StandardCharsets.US_ASCII);
        b.put(v, 0, Math.min(v.length, max));
    }

    /** struct uhid_event, type UHID_INPUT2: size data. */
    static byte[] input(byte[] report, ByteOrder order) {
        ByteBuffer b = ByteBuffer.allocate(6 + report.length).order(order);
        b.putInt(UHID_INPUT2).putShort((short) report.length).put(report);
        return b.array();
    }
}
