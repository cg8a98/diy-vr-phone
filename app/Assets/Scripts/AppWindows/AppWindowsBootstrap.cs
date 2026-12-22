using DiyVr.Home;
using UnityEngine;

namespace DiyVr.AppWindows
{
    /// <summary>
    /// Puts the "Phone app window (trial)" tile into the home menu. Nothing else happens at start: no Shizuku call, no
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

        public static void Register()
        {
            HomeMenu.Register(TileId, "Phone app window (trial)", HomeMenu.GroupApps, 90,
                () => AppWindowsApi.Status, () => AppWindowsApi.Toggle(), true);
        }
    }
}
