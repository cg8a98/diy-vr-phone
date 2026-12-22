package com.diyvr.modelpicker;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;

/** The model picker's copy limit. */
public final class BoundedCopyCheck {
    public static void main(String[] args) throws Exception {
        byte[] data = new byte[200000];
        ByteArrayOutputStream all = new ByteArrayOutputStream();
        check(BoundedCopy.copy(new ByteArrayInputStream(data), all, data.length), "exactly the limit is fine");
        check(all.size() == data.length, "all copied");
        ByteArrayOutputStream cut = new ByteArrayOutputStream();
        check(!BoundedCopy.copy(new ByteArrayInputStream(data), cut, data.length - 1), "over the limit is refused");
        check(cut.size() < data.length, "nothing past the limit");
        System.out.println("BoundedCopy checks passed");
    }

    private static void check(boolean ok, String what) {
        if (!ok) {
            throw new AssertionError(what);
        }
    }
}
