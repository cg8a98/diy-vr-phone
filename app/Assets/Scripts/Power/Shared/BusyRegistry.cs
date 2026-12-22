using System.Collections.Generic;

namespace DiyVr.Power
{
    /// <summary>
    /// Who is doing something that must not be slowed or dimmed (ticket 7.2): a running PC game, a film.
    /// A feature calls <c>BusyRegistry.Set("pcvr", true)</c> when it starts and false when it stops.
    /// </summary>
    public static class BusyRegistry
    {
        public const string Film = "film";
        private static readonly HashSet<string> Keys = new HashSet<string>();

        public static void Set(string key, bool busy)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (busy) Keys.Add(key);
            else Keys.Remove(key);
        }

        public static bool Any { get { return Keys.Count > 0; } }

        /// <summary>True when anything other than <paramref name="key"/> is busy.</summary>
        public static bool AnyExcept(string key)
        {
            return Keys.Count > (Keys.Contains(key) ? 1 : 0);
        }

        public static void Clear() { Keys.Clear(); }
    }
}
