namespace DiyVr.Ui
{
    /// <summary>Pure helpers that keep text inside its box (no Unity needed).</summary>
    public static class UiTextFit
    {
        /// <summary>How many characters of em height <paramref name="emMetres"/> fit in <paramref name="widthMetres"/>.</summary>
        public static int MaxChars(float widthMetres, float emMetres)
        {
            if (widthMetres <= 0f || emMetres <= 0f) return 0;
            int n = (int)(widthMetres / (emMetres * UiTheme.GlyphWidthFactor));
            return n < 0 ? 0 : n;
        }

        /// <summary>
        /// The first line only, cut to <paramref name="maxChars"/> characters with "..." at the end when it was cut.
        /// Null becomes an empty string. Returns the original string when nothing changes (no new garbage).
        /// </summary>
        public static string Fit(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (maxChars <= 0) return string.Empty;
            int nl = text.IndexOf('\n');
            string line = nl >= 0 ? text.Substring(0, nl) : text;
            if (line.Length <= maxChars) return nl >= 0 ? line : text;
            if (maxChars <= 3) return line.Substring(0, maxChars);
            return line.Substring(0, maxChars - 3) + "...";
        }
    }
}
