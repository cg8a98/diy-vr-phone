package com.diyvr.appwindows.shell;

import java.util.regex.Pattern;

/**
 * Reads two facts about one virtual display from the system's own text reports: how many tasks are on it, and whether a
 * window on it is marked secure (FLAG_SECURE, shown black; we only tell the user, never work around it). Both answer -1
 * when the text does not look as expected, and -1 means "do nothing". No android imports.
 */
final class WindowProbe {
    private WindowProbe() {}

    /** Input: output of "am stack list". */
    static int tasks(String stackList, int displayId) {
        if (stackList == null || !stackList.contains("displayId=")) return -1;
        Pattern mine = Pattern.compile("\\bdisplayId=" + displayId + "(?!\\d)");
        int count = 0;
        boolean inside = false;
        for (String line : stackList.split("\n")) {
            if (line.contains("displayId=")) inside = mine.matcher(line).find();
            else if (inside && line.trim().startsWith("taskId=")) count++;
        }
        return count;
    }

    /** Input: output of "dumpsys window windows". */
    static int secure(String windows, int displayId) {
        if (windows == null) return -1;
        Pattern mine = Pattern.compile("\\bmDisplayId=" + displayId + "(?!\\d)");
        Pattern flag = Pattern.compile("\\bfl=[A-Z0-9_\\s]*?\\bSECURE\\b");
        int result = -1;
        for (String block : windows.split("\n\\s*Window #")) {
            if (!mine.matcher(block).find()) continue;
            if (flag.matcher(block).find()) return 1;
            if (block.contains("fl=")) result = 0;
        }
        return result;
    }
}
