using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>
    /// Ticket 3.8, the public face. "Re-skin my room": the scan is drawn with a themed pattern, glowing collectibles float
    /// over free floor and you walk to them. Off by default; the home menu tiles call these. Safe to call at any time:
    /// without a scan or boundary nothing happens and <see cref="Status"/> says why.
    /// </summary>
    public static class RoomReskin
    {
        public const string NotReadyText = "Load and align a scan first";

        internal static ReskinController Controller;
        private static int _themeIndex;

        /// <summary>True while the re-skin game is running (also after all collectibles are found, until switched off).</summary>
        public static bool IsOn { get { return Controller != null && Controller.IsOn; } }

        /// <summary>Short text for the menu tile: "Off", "3/8 collected", "Done: 8/8 in 1:12", "Load and align a scan first"...</summary>
        public static string Status { get { return Controller != null ? Controller.Status : NotReadyText; } }

        public static int ThemeIndex { get { return _themeIndex; } }
        public static string ThemeName { get { return ReskinTheme.Get(_themeIndex).Name; } }

        /// <summary>Starts the re-skin, or stops it (and puts the scan back exactly as it was) if it runs.</summary>
        public static void Toggle()
        {
            if (Controller != null) Controller.Toggle();
        }

        /// <summary>Next theme; also while the game runs.</summary>
        public static void NextTheme()
        {
            _themeIndex = ReskinTheme.Next(_themeIndex);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Controller = null;
            _themeIndex = 0;
        }
    }
}
