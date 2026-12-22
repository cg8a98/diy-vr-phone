using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>
    /// Ticket 3.6. Live warnings about things closer than about 1 m that the room scan does not explain
    /// (a moved chair, a person, a pet), using ARCore's Depth API. The depth image never leaves the phone.
    /// If the phone has no depth support this turns itself off and says why in <see cref="Status"/>.
    /// </summary>
    public static class DepthWarnings
    {
        private const string KeyOn = "DiyVr.DepthWarnings.On";
        private const string KeyAutoPeek = "DiyVr.DepthWarnings.AutoPeek";

        private static bool _loaded;
        private static bool _on = true;
        private static bool _autoPeek;
        private static string _status = "Depth warnings: starting";
        private static bool _has;
        private static Vector3 _dir;
        private static float _dist = float.PositiveInfinity;

        /// <summary>Whether the feature is switched on (default on, remembered).</summary>
        public static bool IsOn { get { Load(); return _on; } }
        /// <summary>Switch camera peek on automatically when a hazard is closer than about 0.5 m. Off by default, remembered.</summary>
        public static bool AutoPeek { get { Load(); return _autoPeek; } }
        public static string Status { get { return _status; } }
        public static bool HasHazard { get { return _has; } }

        /// <summary>Switches on or off. Returns the new state.</summary>
        public static bool Toggle() { SetOn(!IsOn); return _on; }

        public static void SetOn(bool on)
        {
            Load();
            _on = on;
            Save(KeyOn, on);
        }

        public static bool ToggleAutoPeek() { SetAutoPeek(!AutoPeek); return _autoPeek; }

        public static void SetAutoPeek(bool on)
        {
            Load();
            _autoPeek = on;
            Save(KeyAutoPeek, on);
        }

        /// <summary>The nearest unexplained thing: world direction (unit) from the head and straight-line distance in metres. False if none.</summary>
        public static bool Nearest(out Vector3 direction, out float distance)
        {
            direction = _dir;
            distance = _dist;
            return _has;
        }

        internal static void Publish(bool has, Vector3 direction, float distance)
        {
            _has = has;
            if (has) { _dir = direction; _dist = distance; } else _dist = float.PositiveInfinity;
        }

        internal static void SetStatus(string status) { _status = status; }

        private static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                _on = PlayerPrefs.GetInt(KeyOn, 1) != 0;
                _autoPeek = PlayerPrefs.GetInt(KeyAutoPeek, 0) != 0;
            }
            catch (System.Exception) { }
        }

        private static void Save(string key, bool value)
        {
            try { PlayerPrefs.SetInt(key, value ? 1 : 0); PlayerPrefs.Save(); }
            catch (System.Exception) { }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _loaded = false; _on = true; _autoPeek = false; _has = false; _dist = float.PositiveInfinity;
            _status = "Depth warnings: starting";
        }
    }
}
