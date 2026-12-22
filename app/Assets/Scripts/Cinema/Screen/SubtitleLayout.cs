using System.Text;

namespace DiyVr.Movies
{
    /// <summary>Line breaking for the subtitle text, so long lines do not run off the picture.</summary>
    public static class SubtitleLayout
    {
        public const int MaxCharsPerLine = 42;

        /// <summary>Breaks each line at spaces so none is longer than <paramref name="maxChars"/> (a single longer word stays whole).</summary>
        public static string Wrap(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var result = new StringBuilder();
            foreach (string paragraph in text.Replace("\r", string.Empty).Split('\n'))
            {
                if (result.Length > 0) result.Append('\n');
                int lineLength = 0;
                foreach (string word in paragraph.Split(' '))
                {
                    if (word.Length == 0) continue;
                    if (lineLength > 0 && lineLength + 1 + word.Length > maxChars)
                    {
                        result.Append('\n');
                        lineLength = 0;
                    }
                    if (lineLength > 0) { result.Append(' '); lineLength++; }
                    result.Append(word);
                    lineLength += word.Length;
                }
            }
            return result.ToString();
        }

        public static int LineCount(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int n = 1;
            foreach (char c in text) if (c == '\n') n++;
            return n;
        }
    }
}
