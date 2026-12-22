using DiyVr.Home;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>Adds the scan accuracy check (ticket 3.4) when the first scene has loaded, without touching AppRoot. Closed until opened from the home menu.</summary>
    public static class AccuracyBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!Application.isPlaying) return;
            RegisterTiles();
            if (Object.FindFirstObjectByType<AccuracyController>() != null) return;
            var go = new GameObject("Scan Accuracy");
            go.AddComponent<AccuracyController>();
        }

        /// <summary>Home menu tile (safe to call twice: a tile with the same id is replaced).</summary>
        public static void RegisterTiles()
        {
            HomeMenu.Register("room.accuracy", "Scan accuracy check", HomeMenu.GroupRoom, 60,
                () => AccuracyController.Status,
                () => AccuracyController.Toggle(),
                true);
        }
    }
}
