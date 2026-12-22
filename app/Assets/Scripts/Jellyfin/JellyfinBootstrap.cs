using DiyVr.Home;
using DiyVr.Movies;
using UnityEngine;

namespace DiyVr.Jellyfin
{
    /// <summary>
    /// Adds the Jellyfin browser and the cinema controls to the running app without touching AppRoot, and puts their three tiles
    /// in the home menu: "Movies (Jellyfin)", "Play a video file" and "Cinema controls".
    /// </summary>
    public static class JellyfinBootstrap
    {
        public const string TileJellyfin = "jellyfin";
        public const string TileFile = "cinema-file";
        public const string TileControls = "cinema-controls";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!Application.isPlaying) return;
            var go = Install(null);
            Object.DontDestroyOnLoad(go);
        }

        /// <summary>Makes the objects and registers the tiles. <paramref name="privateRoot"/> null = the app's private folder; tests pass a temp folder. Returns the root object.</summary>
        public static GameObject Install(string privateRoot)
        {
            var existing = Object.FindFirstObjectByType<JellyfinService>();
            if (existing != null) return existing.gameObject;
            var go = new GameObject("Jellyfin");
            var svc = go.AddComponent<JellyfinService>();
            var play = go.AddComponent<JellyfinPlayback>();
            var ui = go.AddComponent<JellyfinUi>();
            var controls = go.AddComponent<CinemaControls>();
            svc.Init(privateRoot);
            play.Init(svc);
            ui.Init(svc, play);
            controls.Init();
            RegisterTiles(svc, ui, controls);
            return go;
        }

        private static void RegisterTiles(JellyfinService svc, JellyfinUi ui, CinemaControls controls)
        {
            HomeMenu.Register(TileJellyfin, "Movies (Jellyfin)", HomeMenu.GroupApps, 10,
                () => svc == null ? "n/a" : svc.Status, () => { if (ui != null) ui.Open(); }, true);
            HomeMenu.Register(TileFile, "Play a video file", HomeMenu.GroupApps, 11,
                () => "From the phone", () => Cinema.PickLocalFile(), true);
            HomeMenu.Register(TileControls, "Cinema controls", HomeMenu.GroupApps, 12,
                () => StateText(Cinema.State), () => { if (controls != null) controls.Toggle(); }, true);
        }

        private static string StateText(CinemaState s)
        {
            switch (s)
            {
                case CinemaState.Playing: return "Playing";
                case CinemaState.Paused: return "Paused";
                case CinemaState.Buffering: return "Loading";
                case CinemaState.Error: return "Problem";
                default: return "Nothing playing";
            }
        }
    }
}
