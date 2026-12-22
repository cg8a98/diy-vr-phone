using System.Text;

namespace DiyVr.AppWindows
{
    /// <summary>
    /// The short fixed list of phone apps the trial tries, in order. The shell side skips the ones that are not installed
    /// and starts the first one that is. Only package names; nothing is read from the apps.
    /// </summary>
    public static class AppChoice
    {
        public static readonly string[] Packages =
        {
            "com.android.settings",              // Settings: always there
            "com.android.chrome",                // Chrome
            "com.sec.android.gallery3d",         // Samsung gallery
            "com.google.android.apps.photos",    // Google Photos
            "com.sec.android.app.popupcalculator", // Samsung calculator
            "com.google.android.calculator",     // Google calculator
        };

        /// <summary>Comma separated, as the shell service wants it.</summary>
        public static string Csv()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < Packages.Length; i++) { if (i > 0) sb.Append(','); sb.Append(Packages[i]); }
            return sb.ToString();
        }
    }

    /// <summary>The window's size and density. 1280x800 at 213 dpi is a tablet-like 600 dp wide layout.</summary>
    public static class WindowSpec
    {
        public const int Width = 1280;
        public const int Height = 800;
        public const int Dpi = 213;
        public const float PanelWidthMetres = 1.6f;
        public const float PanelHeightMetres = PanelWidthMetres * Height / Width; // 1.0 m
        public const float DistanceMetres = 2f;
    }
}
