using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>
    /// Ticket 3.7. Shows the camera view for a moment and goes back to what was there before.
    /// Does nothing if the app has no passthrough yet. Safe to call from anywhere on the main thread.
    /// </summary>
    public static class CameraPeek
    {
        internal static PeekLogic Logic;

        /// <summary>True while a peek (timed, toggled or automatic) is showing the camera.</summary>
        public static bool IsPeeking { get { return Logic != null && Logic.IsPeeking; } }

        /// <summary>Shows the camera for <paramref name="seconds"/>, then restores the previous state.</summary>
        public static void Peek(float seconds)
        {
            if (Logic != null) Logic.Peek(seconds, Time.unscaledTimeAsDouble);
        }

        /// <summary>Camera on until the next Toggle (or until the user switches it off by hand). Calling it again goes back.</summary>
        public static void Toggle()
        {
            if (Logic != null) Logic.Toggle(Time.unscaledTimeAsDouble);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Logic = null; }
    }
}
