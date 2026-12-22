using System.Collections.Generic;
using DiyVr.Core;
using UnityEngine;

namespace DiyVr.AppWindows
{
    /// <summary>One open window, for other features (VH.5 saves and restores the layout with this).</summary>
    public struct AppWindowInfo
    {
        public int Id;
        public string Package;
        public Vector3 Position;
        public Quaternion Rotation;
        public float Width, Height;
    }

    /// <summary>
    /// The public way to the phone app windows. Nothing happens (no Shizuku call, no app list) until one of these is called.
    /// Without Shizuku everything stays quiet and <see cref="Status"/> says why.
    /// </summary>
    public static class AppWindows
    {
        private static IWindowBackend _backend;
        private static WindowManager _manager;
        private static float _nextCheck;
        private static string _cached = "needs Shizuku";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _backend = null; _manager = null; _nextCheck = 0f; _cached = "needs Shizuku"; }

        /// <summary>Test hook: use another backend.</summary>
        public static void UseBackend(IWindowBackend backend) { _backend = backend; _manager = null; _nextCheck = 0f; }

        internal static IWindowBackend Backend { get { return _backend ?? (_backend = new AndroidWindowBackend()); } }

        /// <summary>The object that runs the windows, or null before first use.</summary>
        public static WindowManager Manager { get { return _manager; } }

        private static WindowManager Ensure()
        {
            if (_manager == null) _manager = WindowManager.Create(Backend);
            return _manager;
        }

        public static void OpenLauncher() { Ensure().ShowLauncher(); }

        /// <summary>Opens the app in a window (or brings its window in front). False for a name that is not a package name.</summary>
        public static bool Open(string package) { return InputRules.IsPackageName(package) && Ensure().Open(package) >= 0; }

        public static List<AppWindowInfo> Windows
        {
            get { return _manager == null ? new List<AppWindowInfo>() : _manager.Snapshot(); }
        }

        /// <summary>Puts a window somewhere else (restoring a saved layout). Distance and size are kept inside the limits.</summary>
        public static bool SetPose(int id, Vector3 position, Quaternion rotation, float width)
        {
            return _manager != null && _manager.SetPose(id, position, rotation, width);
        }

        public static void CloseAll() { if (_manager != null) _manager.CloseAll(); }

        /// <summary>Types into the window looked at last (characters with no key are left out and the window says so). False when nothing can take it.</summary>
        public static bool SendText(string text) { return _manager != null && _manager.SendText(text); }

        /// <summary>One Android key code (typing and navigation keys only) to the window looked at last.</summary>
        public static bool SendKey(int keyCode) { return _manager != null && _manager.SendKey(keyCode); }

        /// <summary>The same for one window by number (see <see cref="Windows"/>).</summary>
        public static bool SendText(int id, string text) { return _manager != null && _manager.SendText(id, text); }
        public static bool SendKey(int id, int keyCode) { return _manager != null && _manager.SendKey(id, keyCode); }

        /// <summary>Opens the VR keyboard typing into that window (its Keyboard button does the same).</summary>
        public static bool OpenKeyboard(int id) { return _manager != null && _manager.OpenKeyboard(id); }

        /// <summary>Short text for the tile.</summary>
        public static string Status
        {
            get
            {
                int open = _manager == null ? 0 : _manager.Count;
                if (PcPicture.Shown) return "paused in PC game";
                if (open > 0) return open + " open";
                if (Time.unscaledTime < _nextCheck) return _cached;
                _nextCheck = Time.unscaledTime + 1f;
                _cached = Gate(Backend.ShizukuState());
                return _cached;
            }
        }

        /// <summary>"ready", or what is missing.</summary>
        internal static string Gate(string shizukuState)
        {
            ShizukuInfo info;
            if (!ShizukuInfo.TryParse(shizukuState, out info) || !info.Installed) return "needs Shizuku";
            if (!info.Running) return "start Shizuku";
            return info.Permission == 1 ? "ready" : "needs permission";
        }
    }
}
