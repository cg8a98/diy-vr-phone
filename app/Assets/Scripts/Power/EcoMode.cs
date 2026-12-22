using UnityEngine;

namespace DiyVr.Power
{
    /// <summary>Eco mode (saved, off by default): cheap savings right away, before the phone gets warm.</summary>
    public static class EcoMode
    {
        private const string PrefKey = "power.eco.on";
        private static bool _loaded, _on;

        public static bool IsOn
        {
            get
            {
                if (!_loaded)
                {
                    _loaded = true;
                    _on = PlayerPrefs.GetInt(PrefKey, 0) != 0;
                }
                return _on;
            }
        }

        public static string Status { get { return IsOn ? "On, dim screen" : "Off"; } }

        public static void Toggle() { SetOn(!IsOn); }

        public static void SetOn(bool on)
        {
            _loaded = true;
            _on = on;
            PlayerPrefs.SetInt(PrefKey, on ? 1 : 0);
            PlayerPrefs.Save();
            ApplyLimits();
        }

        /// <summary>Publishes the caps; the heat governor's applier takes the stricter of these and its own.</summary>
        public static void ApplyLimits()
        {
            PowerLimits.HandRateCap = IsOn ? EcoRules.HandRate : 0f;
            PowerLimits.ResolutionCap = IsOn ? EcoRules.PictureScale : 1f;
        }

        /// <summary>Forget the cached setting (tests).</summary>
        public static void Reload() { _loaded = false; }
    }
}
