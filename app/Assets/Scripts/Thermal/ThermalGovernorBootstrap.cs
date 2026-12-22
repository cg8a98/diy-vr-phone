using DiyVr.Diagnostics;
using DiyVr.Home;
using UnityEngine;

namespace DiyVr.Thermal
{
    /// <summary>Installs the thermal governor when the first scene has loaded, without touching AppRoot.</summary>
    public static class ThermalGovernorBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!Application.isPlaying) return;
            RegisterTiles();
            OverlayExtraLines.Provider = () => ThermalGovernor.OverlayLine;
            if (Object.FindFirstObjectByType<ThermalGovernorRunner>() != null) return;
            var go = new GameObject("Thermal Governor");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<ThermalGovernorRunner>();
        }

        /// <summary>Home menu tile (safe to call twice).</summary>
        public static void RegisterTiles()
        {
            HomeMenu.Register("tools.heat", "Heat control", HomeMenu.GroupTools, 15,
                () => ThermalGovernor.ShortStatus,
                () => ThermalGovernor.Toggle());
        }
    }
}
