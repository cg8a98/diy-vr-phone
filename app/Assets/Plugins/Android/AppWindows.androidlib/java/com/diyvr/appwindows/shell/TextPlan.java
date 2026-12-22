package com.diyvr.appwindows.shell;

import java.text.Normalizer;
import java.util.ArrayList;
import java.util.List;

/**
 * Works out which key presses type a text: a character with its own key is pressed directly, an accented letter is
 * typed as the keyboard's dead accent key followed by the plain letter (the text is taken apart with Unicode NFD), and
 * characters with no key at all are left out and counted. No android imports, so it can be checked with plain javac.
 */
final class TextPlan {
    /** What the keyboard layout can do. */
    interface Keys {
        /** True when one key (with its modifiers) types this character. */
        boolean direct(char c);

        /** The dead key that turns {@code base} into {@code accented}, or -1. */
        int deadKey(char accented, char base);
    }

    static final class Step {
        /** The character the key types: the character itself, or the plain letter after a dead key. */
        final char c;
        /** The dead key to press first, or -1. */
        final int deadKey;

        Step(char c, int deadKey) { this.c = c; this.deadKey = deadKey; }
    }

    final List<Step> steps = new ArrayList<>();
    /** Characters left out. Only the number is kept, never the characters. */
    int skipped;

    static TextPlan of(String text, Keys keys) {
        TextPlan plan = new TextPlan();
        String composed = Normalizer.normalize(text, Normalizer.Form.NFC);
        for (int i = 0; i < composed.length(); ) {
            int point = composed.codePointAt(i);
            i += Character.charCount(point);
            if (point > 0xFFFF) { plan.skipped++; continue; }
            char c = (char) point;
            if (keys.direct(c)) { plan.steps.add(new Step(c, -1)); continue; }
            String parts = Normalizer.normalize(String.valueOf(c), Normalizer.Form.NFD);
            int dead = -1;
            // One plain letter and one accent: more than one dead key in a row does not combine on Android.
            if (parts.length() == 2 && Character.getType(parts.charAt(1)) == Character.NON_SPACING_MARK
                    && keys.direct(parts.charAt(0))) dead = keys.deadKey(c, parts.charAt(0));
            if (dead < 0) plan.skipped++;
            else plan.steps.add(new Step(parts.charAt(0), dead));
        }
        return plan;
    }
}
