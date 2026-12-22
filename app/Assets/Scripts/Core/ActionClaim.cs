using UnityEngine;

namespace DiyVr.Core
{
    /// <summary>
    /// A tool that uses controller A / B and the pinch as its own buttons without taking the whole controller (the scan
    /// accuracy check: A or pinch picks, B closes). While claimed, A does not also place a test cube, a pinch does not
    /// also place a cube, and the update prompt waits. A destroyed Unity object no longer counts.
    /// </summary>
    public static class ActionClaim
    {
        private static object _owner;

        public static bool Claimed
        {
            get
            {
                var unity = _owner as Object;
                if (!ReferenceEquals(unity, null) && unity == null) _owner = null;
                return _owner != null;
            }
        }

        public static void Claim(object owner) { _owner = owner; }

        public static void Release(object owner)
        {
            if (ReferenceEquals(_owner, owner)) _owner = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _owner = null; }
    }
}
