package com.diyvr.modelpicker;

import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;

/** Copies at most a given number of bytes. No android imports (checked with plain javac). */
final class BoundedCopy {
    private BoundedCopy() {
    }

    /** False when the input is longer than maxBytes; nothing past the limit is written. */
    static boolean copy(InputStream in, OutputStream out, long maxBytes) throws IOException {
        byte[] buffer = new byte[1 << 16];
        long total = 0;
        int n;
        while ((n = in.read(buffer)) >= 0) {
            total += n;
            if (total > maxBytes) {
                return false;
            }
            out.write(buffer, 0, n);
        }
        out.flush();
        return true;
    }
}
