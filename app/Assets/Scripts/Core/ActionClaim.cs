using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Core
{
    /// <summary>
    /// A tool that uses controller A / B and the pinch as its own buttons without taking the whole controller (the scan
    /// accuracy check: A or pinch picks, B closes; the leave-the-game panel: gazed A chooses). While claimed, A does not also place a test cube, a pinch does not
    /// also place a cube, and the update prompt waits. A destroyed Unity object no longer counts.
    /// </summary>
    public static class ActionClaim
    {
        private static readonly List<object> Owners = new List<object>(4);

        public static bool Claimed
        {
            get
            {
                for (int i = Owners.Count - 1; i >= 0; i--)
                {
                    var unity = Owners[i] as Object;
                    if (!ReferenceEquals(unity, null) && unity == null) Owners.RemoveAt(i);
                }
                return Owners.Count > 0;
            }
        }

        public static void Claim(object owner)
        {
            if (owner != null && !Owners.Contains(owner)) Owners.Add(owner);
        }

        /// <summary>Harmless when <paramref name="owner"/> has no claim.</summary>
        public static void Release(object owner) { Owners.Remove(owner); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Owners.Clear(); }
    }
}
