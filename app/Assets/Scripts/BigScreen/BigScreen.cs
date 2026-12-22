using DiyVr.AppWindows;
using DiyVr.Core;
using DiyVr.Home;
using UnityEngine;

namespace DiyVr.BigScreen
{
    /// <summary>The public way to the big screen: <see cref="Toggle"/>, <see cref="IsOn"/>, <see cref="Status"/>.</summary>
    public static class BigScreen
    {
        public const string TileId = "apps.bigscreen";
        internal const string AppKey = "bigscreen.app";
        private static BigScreenController _controller;

        public static bool IsOn { get { return _controller != null && _controller.IsOn; } }

        public static void Toggle()
        {
            if (IsOn) _controller.CloseAll();
            else Ensure().Open();
        }

        /// <summary>At most 19 characters (home menu tile).</summary>
        public static string Status { get { return IsOn ? "open" : AppWindows.AppWindows.Readiness; } }

        internal static BigScreenController Ensure()
        {
            if (_controller == null) _controller = BigScreenController.Create(new AndroidBigScreenBackend());
            return _controller;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _controller = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (Application.isPlaying) Register();
        }

        /// <summary>Home menu tile. Safe to call twice.</summary>
        public static void Register()
        {
            HomeMenu.Register(TileId, "Big screen", HomeMenu.GroupApps, 30, () => Status, Toggle, true);
        }
    }
}
