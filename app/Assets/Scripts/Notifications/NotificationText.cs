using System.Collections.Generic;
using System.Text;

namespace DiyVr.Notifications
{
    /// <summary>
    /// Makes phone text safe for the headset's font: drops emoji and other characters the font cannot draw, removes
    /// control characters, wraps to a width and cuts cleanly with "...". Never splits a surrogate pair.
    /// </summary>
    public static class NotificationText
    {
        public const string Ellipsis = "...";

        /// <summary>
        /// True for characters the built-in font draws: Latin (with accents), Greek, Cyrillic, common punctuation and
        /// currency signs. Emoji, CJK and symbols are not included on purpose (they would show as boxes).
        /// </summary>
        public static bool IsSupported(char c)
        {
            if (c >= 0x20 && c <= 0x7E) return true;
            if (c >= 0xA1 && c <= 0x24F) return true;      // Latin-1 and Latin Extended A/B
            if (c >= 0x370 && c <= 0x3FF) return true;      // Greek
            if (c >= 0x400 && c <= 0x4FF) return true;      // Cyrillic
            if (c >= 0x2010 && c <= 0x2026) return true;    // dashes, quotes, bullet, ellipsis
            if (c == 0x2030 || c == 0x2032 || c == 0x2033) return true;
            if (c >= 0x20A0 && c <= 0x20BF) return true;    // currency (euro, rupee...)
            return false;
        }

        /// <summary>
        /// Keeps supported characters, turns line breaks and tabs into spaces, drops the rest (emoji, surrogates,
        /// zero-width marks), then collapses runs of spaces and trims.
        /// </summary>
        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new StringBuilder(s.Length);
            bool lastSpace = true;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\n' || c == '\r' || c == '\t' || c == '\u00a0' || c == ' ')
                {
                    if (!lastSpace) sb.Append(' ');
                    lastSpace = true;
                    continue;
                }
                if (!IsSupported(c)) continue;
                sb.Append(c);
                lastSpace = false;
            }
            if (sb.Length > 0 && sb[sb.Length - 1] == ' ') sb.Length--;
            return sb.ToString();
        }

        /// <summary>
        /// Wraps cleaned text to lines of at most maxChars, at most maxLines lines. Breaks at spaces; a word longer than
        /// a line is split. When text is left over, the last line ends with "...". Returns no lines for empty text.
        /// </summary>
        public static List<string> Wrap(string text, int maxChars, int maxLines)
        {
            var lines = new List<string>();
            string s = Clean(text);
            if (s.Length == 0 || maxChars < 4 || maxLines < 1) return lines;

            int pos = 0;
            while (pos < s.Length && lines.Count < maxLines)
            {
                bool lastLine = lines.Count == maxLines - 1;
                int remaining = s.Length - pos;
                if (remaining <= maxChars)
                {
                    lines.Add(s.Substring(pos));
                    pos = s.Length;
                    break;
                }

                int take;
                if (lastLine)
                {
                    // Room for the ellipsis, cut at a space if there is a reasonable one.
                    int room = maxChars - Ellipsis.Length;
                    take = BreakAt(s, pos, room);
                    string cut = s.Substring(pos, take).TrimEnd();
                    lines.Add(cut + Ellipsis);
                    pos = s.Length;
                    break;
                }

                take = BreakAt(s, pos, maxChars);
                lines.Add(s.Substring(pos, take).TrimEnd());
                pos += take;
                while (pos < s.Length && s[pos] == ' ') pos++;
            }
            return lines;
        }

        /// <summary>Shortens to one line with a trailing "..." when longer than maxChars.</summary>
        public static string Truncate(string text, int maxChars)
        {
            string s = Clean(text);
            if (s.Length <= maxChars) return s;
            if (maxChars <= Ellipsis.Length) return s.Substring(0, System.Math.Max(0, maxChars));
            int take = BreakAt(s, 0, maxChars - Ellipsis.Length);
            return s.Substring(0, take).TrimEnd() + Ellipsis;
        }

        // How many characters to take from start so the piece is at most limit long, preferring to end at a space.
        private static int BreakAt(string s, int start, int limit)
        {
            int end = System.Math.Min(s.Length, start + limit);
            if (end >= s.Length) return s.Length - start;
            int space = s.LastIndexOf(' ', end, end - start + 1);
            if (space > start + limit / 3) return space - start;
            return end - start;
        }
    }
}
