using UnityEngine;

namespace DiyVr.Notifications
{
    /// <summary>
    /// Lets a panel trail the head: it stays put for small head movements and glides after the head for big ones.
    /// Pure maths (no per-frame allocation).
    /// </summary>
    public static class LazyFollow
    {
        /// <summary>Head turns smaller than this (degrees) do not move the panel at all.</summary>
        public const float DeadZoneDegrees = 12f;
        /// <summary>Seconds for the panel to close half of the remaining gap.</summary>
        public const float HalfLifeSeconds = 0.35f;

        /// <summary>Head rotation with the roll removed (panel stays level).</summary>
        public static Quaternion Level(Quaternion head)
        {
            Vector3 f = head * Vector3.forward;
            if (f.sqrMagnitude < 1e-6f) return Quaternion.identity;
            return Quaternion.LookRotation(f, Vector3.up);
        }

        /// <summary>New panel rotation after dt seconds.</summary>
        public static Quaternion Step(Quaternion current, Quaternion headLevel, float dt)
        {
            float angle = Quaternion.Angle(current, headLevel);
            if (angle <= DeadZoneDegrees) return current;
            // Only chase the part beyond the dead zone, so the panel settles at the edge of the zone.
            float goalAngle = angle - DeadZoneDegrees * 0.5f;
            float t = 1f - Mathf.Pow(0.5f, Mathf.Max(0f, dt) / HalfLifeSeconds);
            float fraction = Mathf.Clamp01(goalAngle / angle) * t;
            return Quaternion.Slerp(current, headLevel, fraction);
        }
    }
}
