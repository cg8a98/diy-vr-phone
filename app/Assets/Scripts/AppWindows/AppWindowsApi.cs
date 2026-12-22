using System.IO;
using UnityEngine;

namespace DiyVr.AppWindows
{
    /// <summary>
    /// The way in for the home menu: <see cref="Status"/> (tile text), <see cref="Toggle"/>, <see cref="IsOn"/>. Does nothing
    /// and asks for nothing until <see cref="Toggle"/> is called. Without Shizuku the status says "needs Shizuku".
    /// </summary>
    public static class AppWindowsApi
    {
        public const string LogFileName = "app-window-trial.log";

        private static IAppWindowHost _host;
        private static AppWindowTrial _trial;
        private static float _nextCheck;
        private static string _cached = "needs Shizuku";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _host = null; _trial = null; _nextCheck = 0f; _cached = "needs Shizuku"; }

        public static bool IsOn { get { return _trial != null; } }

        /// <summary>Test hook: use another host.</summary>
        public static void UseHost(IAppWindowHost host) { _host = host; }

        /// <summary>Short text for the tile. Checks at most once a second whether Shizuku is installed and running.</summary>
        public static string Status
        {
            get
            {
                if (_trial != null)
                {
                    int failed = _trial.Flow.Steps.FirstFailed;
                    if (failed > 0) return "step " + failed + " failed";
                    return _trial.Flow.Steps.AllOk ? "working" : "step " + _trial.Flow.Steps.NextOpen + "...";
                }
                if (Time.unscaledTime < _nextCheck) return _cached;
                _nextCheck = Time.unscaledTime + 1f;
                ShizukuInfo info;
                if (!ShizukuInfo.TryParse(Host().ShizukuState(), out info) || !info.Installed) _cached = "needs Shizuku";
                else if (!info.Running) _cached = "start Shizuku";
                else _cached = info.Permission == 1 ? "ready" : "needs permission";
                return _cached;
            }
        }

        /// <summary>Opens the trial window, or closes it when open.</summary>
        public static void Toggle()
        {
            if (_trial != null) { _trial.Close(); return; }
            string path = Path.Combine(Application.persistentDataPath, LogFileName);
            var log = new TrialLog(path);
            log.Write("Android " + SystemInfo.operatingSystem + ", model " + SystemInfo.deviceModel);
            _trial = AppWindowTrial.Create(Host(), log);
        }

        internal static void OnClosed(AppWindowTrial t) { if (_trial == t) _trial = null; }

        private static IAppWindowHost Host()
        {
            if (_host == null) _host = new AndroidAppWindowHost();
            return _host;
        }
    }
}
