package com.diyvr.appwindows.shell;

import com.diyvr.appwindows.SafeTaskCheck;

/** Plain-javac checks of the shell-side Java that has no android imports. Run with scripts/test-shell-java.sh. */
public final class ShellTests {
    private static int checks;

    private static void check(boolean ok, String what) {
        checks++;
        if (!ok) throw new AssertionError(what);
    }

    public static void main(String[] args) {
        limits();
        probe();
        textPlan();
        SafeTaskCheck.run();
        System.out.println("shell java: " + checks + " checks passed");
    }

    private static String repeat(int n) { return new String(new char[n]).replace('\0', 'a'); }

    private static void limits() {
        check(Limits.packageName("com.google.android.youtube"), "package name");
        for (String bad : new String[] {null, "", "noDot", "a..b", "a.b;rm", "a.b c"}) check(!Limits.packageName(bad), "bad name");
        check(Limits.size(1280, 800, 240) && !Limits.size(10, 800, 240), "size");
        check(Limits.touch(0, 0, 0) && !Limits.touch(3, 0, 0) && !Limits.touch(0, Float.NaN, 0), "touch");
        for (int k : new int[] {4, 21, 22, 66, 67}) check(Limits.key(k), "key " + k);
        for (int k : new int[] {3, 24, 25, 26, 187}) check(!Limits.key(k), "forbidden key " + k);
        check(Limits.text("caf\u00e9 \u00df\n\t\b"), "accents pass the bounds check");
        check(Limits.text(repeat(256)) && !Limits.text(repeat(257)), "256 limit");
        check(!Limits.text("") && !Limits.text(null) && !Limits.text("a\u0000") && !Limits.text("\u001b"), "controls");
    }

    private static void probe() {
        String stacks = "RootTask id=1 displayId=0\n taskId=1: a\nRootTask id=2 displayId=12\n taskId=2: b\n taskId=3: c\n";
        check(WindowProbe.tasks(stacks, 12) == 2, "two tasks");
        check(WindowProbe.tasks(stacks, 1) == 0, "display 1 is not display 12");
        check(WindowProbe.tasks("nonsense", 0) == -1 && WindowProbe.tasks(null, 0) == -1, "unreadable");
        String windows = "  Window #0 w\n    mDisplayId=5\n    fl=SECURE\n  Window #1 w\n    mDisplayId=6\n    fl=HARDWARE_ACCELERATED\n";
        check(WindowProbe.secure(windows, 5) == 1, "secure");
        check(WindowProbe.secure(windows, 6) == 0, "not secure");
        check(WindowProbe.secure(windows, 7) == -1 && WindowProbe.secure(null, 5) == -1, "unknown");
    }

    /** ASCII and \u00df have keys; dead key 1 is acute, 2 is tilde, 3 is diaeresis. */
    private static final class FakeKeys implements TextPlan.Keys {
        @Override public boolean direct(char c) { return (c >= ' ' && c <= '~') || c == '\u00df' || c == '\n'; }

        @Override public int deadKey(char accented, char base) {
            String parts = java.text.Normalizer.normalize(String.valueOf(accented), java.text.Normalizer.Form.NFD);
            char mark = parts.charAt(1);
            return mark == '\u0301' ? 1 : mark == '\u0303' ? 2 : mark == '\u0308' ? 3 : -1;
        }
    }

    private static String typed(TextPlan plan) {
        StringBuilder sb = new StringBuilder();
        for (TextPlan.Step s : plan.steps) {
            if (s.deadKey >= 0) sb.append('<').append(s.deadKey).append('>');
            sb.append(s.c);
        }
        return sb.toString();
    }

    private static void textPlan() {
        TextPlan p = TextPlan.of("\u00e1 \u00f1 \u00fc \u00df \u00c9", new FakeKeys());
        check(typed(p).equals("<1>a <2>n <3>u \u00df <1>E") && p.skipped == 0, "dead keys and direct keys");
        p = TextPlan.of("e\u0301", new FakeKeys());
        check(typed(p).equals("<1>e") && p.skipped == 0, "already decomposed input");
        // Euro sign, an emoji (one character, two char units), a ring accent and two accents at once have no key.
        p = TextPlan.of("a\u20ac\ud83d\ude00\u00e5\u1e09b", new FakeKeys());
        check(typed(p).equals("ab") && p.skipped == 4, "what can be typed is typed, the rest counted");
    }
}
