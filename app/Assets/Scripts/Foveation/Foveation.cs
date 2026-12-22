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
        public const FoveationLevel DefaultLevel = FoveationLevel.Low;

        /// <summary>The owner's choice (saved). Low until he picks one.</summary>
        public static FoveationLevel Level
        {
            get
            {
                int saved = PlayerPrefs.GetInt(PrefsKey, -1);
                return saved >= 0 && saved <= (int)FoveationLevel.High ? (FoveationLevel)saved : DefaultLevel;
            }
        }

        /// <summary>What is applied right now (heat may raise it, a film or PC game switches it off).</summary>
        public static FoveationLevel Effective { get; internal set; }

        /// <summary>True while the eye pictures are really being drawn with coarser edges.</summary>
        public static bool IsOn { get { return Supported && Effective != FoveationLevel.Off; } }

        /// <summary>False once the phone turned out not to support it, or after a GL error.</summary>
        public static bool Supported { get { return Failure == null; } }

        /// <summary>The extra eye texture scale wanted now; the thermal applier and the runner both pass it to the rig.</summary>
        public static float RenderScale { get; internal set; } = 1f;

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
            PlayerPrefs.SetInt(PrefsKey, (int)level);
            PlayerPrefs.Save();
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
            RenderScale = 1f;
            Failure = null;
            Status = "Off";
            HeatStep = 0;
            FollowEyes = false;
            Gaze = null;
        }
    }
}
