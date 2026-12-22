using DiyVr.Home;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>Adds the depth warnings and camera peek (tickets 3.6 and 3.7) when the first scene has loaded, without touching AppRoot.</summary>
    public static class DepthBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!Application.isPlaying) return;
            RegisterTiles();
            if (Object.FindFirstObjectByType<DepthController>() != null) return;
            var go = new GameObject("Depth Warnings");
            go.AddComponent<DepthController>();
        }

        /// <summary>Home menu tiles (safe to call twice: tiles with the same id are replaced).</summary>
        public static void RegisterTiles()
        {
            HomeMenu.Register("room.depthwarnings", "Depth warnings", HomeMenu.GroupRoom, 40,
                () => !DepthWarnings.IsOn ? "Off" : DepthWarnings.HasHazard ? "On, something close" : "On",
                () => DepthWarnings.Toggle());
            HomeMenu.Register("room.autopeek", "Auto camera peek", HomeMenu.GroupRoom, 50,
                () => DepthWarnings.AutoPeek ? "On" : "Off",
                () => DepthWarnings.ToggleAutoPeek());
            HomeMenu.Register("view.peek", "Camera peek", HomeMenu.GroupView, 15,
                () => CameraPeek.IsPeeking ? "Showing" : "Off",
                () => CameraPeek.Toggle(),
                true);
        }
    }
}
