using System;
using UnityEngine;

namespace DiyVr.Foveation
{
    /// <summary>Where the eyes look, as a direction in head space (z forward). False while it is not known.</summary>
    public delegate bool GazeSource(out Vector3 headDirection);

    /// <summary>
    /// "Sharp centre": the way in for the rest of the app. Every member is safe to use before the runner exists
    /// and on phones without the extension.
    /// </summary>
    public static class Foveation
    {
        public const string PrefsKey = "diyvr.foveation.level";
        /// <summary>Set once a level has run on this phone and the driver reported OK; only then may heat use it.</summary>
        public const string ProvenKey = "diyvr.foveation.proven";

        private static int _pending = -1;
        private static float _pendingSeconds;
        private static CrashGuard _guard;

        internal static CrashGuard Guard { get { return _guard ?? (_guard = new CrashGuard()); } }

        /// <summary>Reads the crash flag again, as at an app start (tests).</summary>
        public static void ForgetGuard() { _guard = null; }

        /// <summary>The app died while the driver path was new: off until the tile is pressed.</summary>
        public static bool Crashed { get { return Guard.Crashed; } }

        /// <summary>
        /// The owner's choice, Off until he picks one. A new choice is only saved after it has run for a while
        /// (<see cref="Settle"/>), so restarting the app gets rid of a broken picture.
        /// </summary>
        public static FoveationLevel Level
        {
            get
            {
                if (Crashed) return FoveationLevel.Off;
                int level = _pending >= 0 ? _pending : PlayerPrefs.GetInt(PrefsKey, 0);
                return level >= 0 && level <= (int)FoveationLevel.High ? (FoveationLevel)level : FoveationLevel.Off;
            }
        }

        public static bool Proven { get { return PlayerPrefs.GetInt(ProvenKey, 0) != 0; } }

        /// <summary>Call every frame of normal running; <paramref name="working"/> = the driver reported OK.</summary>
        public static void Settle(float seconds, bool working)
        {
            Guard.Tick(seconds);
            if (_pending < 0) return;
            _pendingSeconds += Mathf.Min(seconds, 0.1f);
            if (_pendingSeconds < CrashGuard.SettleSeconds) return;
            PlayerPrefs.SetInt(PrefsKey, _pending);
            if (working && _pending != 0) PlayerPrefs.SetInt(ProvenKey, 1);
            PlayerPrefs.Save();
            _pending = -1;
        }

        /// <summary>What is applied right now (heat may raise it, a film or PC game switches it off).</summary>
        public static FoveationLevel Effective { get; internal set; }

        /// <summary>True while the eye pictures are really being drawn with coarser edges.</summary>
        public static bool IsOn { get { return Supported && Effective != FoveationLevel.Off; } }

        /// <summary>False once the phone turned out not to support it, or after a GL error.</summary>
        public static bool Supported { get { return Failure == null; } }

        /// <summary>Null, "Not supported" or "Off after error".</summary>
        public static string Failure { get; internal set; }

        /// <summary>Short state text (19 characters at most).</summary>
        public static string Status { get; private set; } = "Off";

        /// <summary>The heat governor's step, 0 = cool.</summary>
        public static int HeatStep { get; set; }

        /// <summary>Follow the eyes. Off by default; needs <see cref="Gaze"/>.</summary>
        public static bool FollowEyes { get; set; }

        public static GazeSource Gaze { get; set; }

        public static void SetLevel(FoveationLevel level)
        {
            if (Crashed)
            {
                // Start again from Off: the choice from before the crash is not trusted, and heat may not use it.
                PlayerPrefs.SetInt(PrefsKey, 0);
                PlayerPrefs.DeleteKey(ProvenKey);
                Guard.Acknowledge();
            }
            _pendingSeconds = 0f;
            if (level == FoveationLevel.Off)
            {
                // Off is always safe: saved at once.
                _pending = -1;
                PlayerPrefs.SetInt(PrefsKey, 0);
                PlayerPrefs.Save();
            }
            else _pending = (int)level;
        }

        /// <summary>Steps Off, Low, Medium, High, Off.</summary>
        public static void Toggle() { SetLevel(FoveationMath.Next(Level)); }

        private static readonly string[] Names = { "Off", "Low", "Medium", "High" };
        private static readonly string[] MediaFilm = { "Off (film)", "Low (off: film)", "Medium (off: film)", "High (off: film)" };
        private static readonly string[] MediaGame = { "Off (PC game)", "Low (off: game)", "Medium (off: game)", "High (off: game)" };
        private static readonly string[] Heat = { "Off", "Low (heat)", "Medium (heat)", "High (heat)" };

        internal static void UpdateStatus(bool film, bool game)
        {
            var chosen = Level;
            if (Failure != null) Status = Failure;
            else if (Crashed) Status = "Off after crash";
            else if (film) Status = MediaFilm[(int)chosen];
            else if (game) Status = MediaGame[(int)chosen];
            else if (Effective > chosen) Status = Heat[(int)Effective];
            else Status = Names[(int)chosen];
        }

        public static string Name(FoveationLevel level) { return Names[(int)level]; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Effective = FoveationLevel.Off;
            Failure = null;
            Status = "Off";
            _pending = -1;
            _guard = null; // read the flag again
            HeatStep = 0;
            FollowEyes = false;
            Gaze = null;
        }
    }
}
