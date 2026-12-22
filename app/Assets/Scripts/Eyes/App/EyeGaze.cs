using UnityEngine;

namespace DiyVr.Eyes.App
{
    /// <summary>Where the wearer looks, for other features (for example sharper drawing there later).</summary>
    public static class EyeGaze
    {
        /// <summary>
        /// False while eye tracking is off, paused, not calibrated or has lost the eyes. Main thread.
        /// <paramref name="direction"/> is a unit vector in the world, from the head.
        /// </summary>
        public static bool TryGet(out Vector3 direction, out float confidence, out float ageSeconds)
        {
            var service = EyeService.Current;
            if (service != null) return service.TryGetGaze(out direction, out confidence, out ageSeconds, out _);
            direction = Vector3.zero;
            confidence = ageSeconds = 0;
            return false;
        }
    }
}
