using DiyVr.Home;
using UnityEngine;

namespace DiyVr.Power
{
    /// <summary>Installs Eco mode, idle saving and the session report without touching AppRoot.</summary>
    public static class PowerBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!Application.isPlaying) return;
            RegisterTiles();
            if (Object.FindFirstObjectByType<PowerController>() != null) return;
            var go = new GameObject("Power");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<PowerController>();
        }

        /// <summary>Home menu tiles (safe to call twice).</summary>
        public static void RegisterTiles()
        {
            HomeMenu.Register("tools.eco", "Eco mode", HomeMenu.GroupTools, 16,
                () => EcoMode.Status,
                () => EcoMode.Toggle());
            HomeMenu.Register("tools.session", "Session report", HomeMenu.GroupTools, 17,
                () => PowerController.ReportOpen ? "Open" : "Show",
                () => PowerController.ToggleReport(), true);
        }
    }
}
