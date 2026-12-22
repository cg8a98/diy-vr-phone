using UnityEngine;

namespace DiyVr.Foveation
{
    /// <summary>
    /// A driver crash must not lock the owner out. A flag is saved before the first use of the driver path in an app
    /// start and removed after some seconds of normal running or on a clean pause. A flag still there at the next
    /// start means the app died in between: foveation then stays off until he presses the tile.
    /// </summary>
    public sealed class CrashGuard
    {
        public const string FlagKey = "diyvr.foveation.trying";
        public const float SettleSeconds = 10f;

        private bool _armed, _settled;
        private float _ran;

        public bool Crashed { get; private set; }

        public CrashGuard() { Crashed = PlayerPrefs.GetInt(FlagKey, 0) != 0; }

        public void BeforeApply()
        {
            if (_armed || _settled || Crashed) return;
            PlayerPrefs.SetInt(FlagKey, 1);
            PlayerPrefs.Save(); // at once: a crash loses anything not yet written
            _armed = true;
            _ran = 0f;
        }

        public void Tick(float seconds)
        {
            if (!_armed) return;
            _ran += Mathf.Min(seconds, 0.1f); // a hang does not count as running
            if (_ran < SettleSeconds) return;
            Remove();
            _settled = true;
        }

        public void CleanPause()
        {
            if (_armed) Remove(); // armed again by the next apply
        }

        /// <summary>The owner pressed the tile after a crash.</summary>
        public void Acknowledge()
        {
            if (!Crashed) return;
            Crashed = false;
            Remove();
        }

        private void Remove()
        {
            PlayerPrefs.DeleteKey(FlagKey);
            PlayerPrefs.Save();
            _armed = false;
        }
    }
}
