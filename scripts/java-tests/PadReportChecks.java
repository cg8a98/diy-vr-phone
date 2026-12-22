package com.diyvr.appwindows.shell;

import java.nio.ByteBuffer;
import java.nio.ByteOrder;

/** Ticket 6.1: the virtual controller's report and uhid requests, byte for byte. */
public final class PadReportChecks {
    public static void main(String[] args) {
        byte[] r = PadReport.report(0x0801, 3, -32767, 32767, 1, -1, 0, 32767);
        check(r.length == PadReport.SIZE, "report length");
        ByteBuffer b = ByteBuffer.wrap(r).order(ByteOrder.LITTLE_ENDIAN);
        check(b.getShort() == -32767 && b.getShort() == 32767 && b.getShort() == 1 && b.getShort() == -1, "sticks");
        check(b.getShort() == 0 && b.getShort() == 32767, "triggers");
        check(b.getShort() == 0x0801 && b.get() == 3, "buttons and hat");

        check(bits(PadReport.DESCRIPTOR) == PadReport.SIZE * 8, "the description must describe exactly the report");

        check(PadReport.valid(0x7FFF, 8, 0, 0, 0, 0, 0, 0), "all buttons");
        check(!PadReport.valid(0x8000, 0, 0, 0, 0, 0, 0, 0), "unknown button");
        check(!PadReport.valid(0, 9, 0, 0, 0, 0, 0, 0), "hat");
        check(!PadReport.valid(0, 0, 40000, 0, 0, 0, 0, 0), "stick range");
        check(!PadReport.valid(0, 0, 0, 0, 0, 0, -1, 0), "trigger range");

        byte[] c = PadReport.create("DiyVR virtual gamepad", "diyvr-pad:12", ByteOrder.LITTLE_ENDIAN);
        check(c.length == 280 + PadReport.DESCRIPTOR.length, "create length");
        ByteBuffer cb = ByteBuffer.wrap(c).order(ByteOrder.LITTLE_ENDIAN);
        check(cb.getInt(0) == 11, "UHID_CREATE2");
        check(c[4] == 'D' && c[4 + 128] == 'd' && c[4 + 128 + 12] == 0, "name and port");
        check(cb.getShort(260) == PadReport.DESCRIPTOR.length && cb.getShort(262) == 6, "size and bus");
        check(c[280] == 0x05, "descriptor start");

        byte[] in = PadReport.input(r, ByteOrder.LITTLE_ENDIAN);
        ByteBuffer ib = ByteBuffer.wrap(in).order(ByteOrder.LITTLE_ENDIAN);
        check(in.length == 6 + r.length && ib.getInt(0) == 12 && ib.getShort(4) == r.length, "UHID_INPUT2");
        System.out.println("PadReportChecks ok");
    }

    /** Sum of Report Size x Report Count over the Input items. */
    private static int bits(byte[] d) {
        int size = 0, count = 0, total = 0;
        for (int i = 0; i < d.length; ) {
            int prefix = d[i] & 0xFF, n = prefix & 3;
            if (n == 3) n = 4;
            int value = n > 0 ? d[i + 1] & 0xFF : 0;
            if ((prefix & 0xFC) == 0x74) size = value;
            if ((prefix & 0xFC) == 0x94) count = value;
            if ((prefix & 0xFC) == 0x80) total += size * count;
            i += 1 + n;
        }
        return total;
    }

    private static void check(boolean ok, String what) {
        if (!ok) throw new AssertionError(what);
    }
}
