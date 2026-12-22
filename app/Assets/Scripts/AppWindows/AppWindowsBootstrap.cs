using DiyVr.Home;
using UnityEngine;

namespace DiyVr.AppWindows
{
    /// <summary>
    /// Puts the "Phone apps" tile (VH.3) and the "Phone app window (trial)" tile (VH.2, last) into the home menu. Nothing else happens at start: no Shizuku call, no
    /// permission prompt, no window. The tile's status reads "needs Shizuku" when Shizuku is missing.
    /// </summary>
    public static class AppWindowsBootstrap
    {
        public const string TileId = "apps.phonewindow";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!Application.isPlaying) return;
            Register();
        }

        public const string AppsTileId = "apps.phoneapps";

        public static void Register()
        {
            HomeMenu.Register(AppsTileId, "Phone apps", HomeMenu.GroupApps, 20,
                () => AppWindows.Status, () => AppWindows.OpenLauncher(), true);
            HomeMenu.Register(TileId, "Phone app window (trial)", HomeMenu.GroupApps, 1000,
                () => AppWindowsApi.Status, () => AppWindowsApi.Toggle(), true);
        }
    }
}
