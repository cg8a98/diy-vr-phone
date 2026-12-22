using System.IO;
using DiyVr.Home;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace DiyVr.HomeSpaceFeature
{
    /// <summary>
    /// The way in: <see cref="Toggle"/>, <see cref="IsOn"/>, <see cref="Status"/>, <see cref="OpenAtStart"/>. Off by
    /// default; the choice is saved.
    /// </summary>
    public static class HomeSpace
    {
        private const string OnKey = "diyvr.homespace.on";
        private const string AtStartKey = "diyvr.homespace.atstart";

        private static HomeSpaceController _controller;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _controller = null; }

        public static bool IsOn { get { return _controller != null && _controller.IsOn; } }

        public static string Status
        {
            get
            {
                if (_controller == null || !_controller.IsOn) return "Off";
                if (_controller.Failed) return "Stopped (error)";
                return _controller.IsActive ? "On" : "On, paused";
            }
        }

        public static bool OpenAtStart
        {
            get { return PlayerPrefs.GetInt(AtStartKey, 0) != 0; }
            set { PlayerPrefs.SetInt(AtStartKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static void Toggle() { SetOn(!IsOn || _controller.Failed); }

        public static void SetOn(bool on)
        {
            if (on && _controller == null)
                _controller = HomeSpaceController.Create(Path.Combine(Application.persistentDataPath, HomeLayout.FileName), null);
            if (_controller == null) return;
            if (on && _controller.Failed) _controller.SetOn(false);
            _controller.SetOn(on);
            PlayerPrefs.SetInt(OnKey, on ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>Home space opens by itself at start when it was left on, or when "Open at start" is chosen.</summary>
        public static bool WantedAtStart { get { return OpenAtStart || PlayerPrefs.GetInt(OnKey, 0) != 0; } }
    }

    /// <summary>Waits until head tracking works (or 8 seconds), then opens home space, once.</summary>
    public sealed class HomeSpaceStarter : MonoBehaviour
    {
        private const float Earliest = 2f, Latest = 8f;

        private void Update()
        {
            float t = Time.realtimeSinceStartup;
            if (t < Earliest || (t < Latest && ARSession.state != ARSessionState.SessionTracking)) return;
            if (HomeSpace.WantedAtStart) HomeSpace.SetOn(true);
            Destroy(gameObject);
        }
    }

    public static class HomeSpaceBootstrap
    {
        public const string TileId = "apps.homespace";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!Application.isPlaying) return;
            RegisterTiles();
            if (HomeSpace.WantedAtStart) new GameObject("HomeSpaceStarter").AddComponent<HomeSpaceStarter>();
        }

        public static void RegisterTiles()
        {
            HomeMenu.Register(TileId, "Home space", HomeMenu.GroupApps, 5,
                () => HomeSpace.Status, () => HomeSpace.Toggle(), true);
        }
    }
}
