using UnityEngine;

namespace DiyVr.Movies
{
    /// <summary>Adds the cinema to the running app without touching AppRoot.</summary>
    public static class CinemaBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!Application.isPlaying) return;
            if (Object.FindFirstObjectByType<CinemaController>() != null) return;
            var go = new GameObject("Cinema");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<CinemaController>();
            Cinema.OnControllerReady();
        }
    }
}
