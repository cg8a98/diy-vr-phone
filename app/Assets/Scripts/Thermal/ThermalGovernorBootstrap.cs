using DiyVr.Diagnostics;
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
            OverlayExtraLines.Provider = () => ThermalGovernor.OverlayLine;
            if (Object.FindFirstObjectByType<ThermalGovernorRunner>() != null) return;
            var go = new GameObject("Thermal Governor");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<ThermalGovernorRunner>();
        }
    }
}
