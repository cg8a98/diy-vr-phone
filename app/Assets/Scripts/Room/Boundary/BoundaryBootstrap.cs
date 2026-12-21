using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>Adds the room boundary (ticket 3.5) when the first scene has loaded, without touching AppRoot.</summary>
    public static class BoundaryBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!Application.isPlaying) return;
            if (Object.FindFirstObjectByType<BoundaryController>() != null) return;
            var go = new GameObject("Room Boundary Controller");
            go.AddComponent<BoundaryController>();
        }
    }
}
