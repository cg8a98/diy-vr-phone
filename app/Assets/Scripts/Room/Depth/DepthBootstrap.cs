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
            if (Object.FindFirstObjectByType<DepthController>() != null) return;
            var go = new GameObject("Depth Warnings");
            go.AddComponent<DepthController>();
        }
    }
}
