using System;

namespace DiyVr.Diagnostics
{
    /// <summary>
    /// Lets a feature add one line to the debug overlay without the Debug assembly knowing about it
    /// (the feature assembly depends on Debug, not the other way round). The provider must return a cached string.
    /// </summary>
    public static class OverlayExtraLines
    {
        /// <summary>Returns the heat governor line, or null/empty for none.</summary>
        public static Func<string> Provider;

        /// <summary>Returns the "Sharp centre" line, or null/empty for none.</summary>
        public static Func<string> SecondProvider;

        /// <summary>The line to show, or an empty string.</summary>
        public static string Line()
        {
            var p = Provider;
            if (p == null) return string.Empty;
            string s = p();
            return s ?? string.Empty;
        }
    }
}
