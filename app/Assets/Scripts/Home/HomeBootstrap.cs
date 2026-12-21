using DiyVr.Room;
using UnityEngine;

namespace DiyVr.Home
{
    /// <summary>
    /// Installs the home menu without touching AppRoot: registers the existing features, takes START away from the scan loader
    /// (the menu owns it now) and creates the menu object. Other features register their own tile from their own bootstrap,
    /// at AfterSceneLoad or later.
    /// </summary>
    public static class HomeBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            HomeMenu.Clear();
            HomeMenu.ErrorHandler = null;
            ScanLoadController.StartButtonEnabled = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!Application.isPlaying) return;
            Install();
        }

        /// <summary>Does the whole set-up. Returns the menu (made once). Public so a test can run it.</summary>
        public static HomeMenuController Install()
        {
            HomeMenu.ErrorHandler = (id, e) => Debug.LogWarning("Home menu tile " + id + " failed: " + e.Message);
            ScanLoadController.StartButtonEnabled = false;
            HomeRegistrations.RegisterBuiltIns();
            var existing = Object.FindFirstObjectByType<HomeMenuController>();
            if (existing != null) return existing;
            var go = new GameObject("HomeMenu");
            return go.AddComponent<HomeMenuController>();
        }
    }
}
