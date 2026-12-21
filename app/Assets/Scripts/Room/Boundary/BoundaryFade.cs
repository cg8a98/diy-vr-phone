using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>How visible the boundary wall is for a given distance to the head or a hand.</summary>
    public static class BoundaryFade
    {
        /// <summary>Nothing is shown farther away than this, metres.</summary>
        public const float StartDistance = 0.6f;
        /// <summary>Fully shown at this distance or closer.</summary>
        public const float FullDistance = 0.1f;
        /// <summary>Most opaque the wall ever gets (it stays see-through).</summary>
        public const float MaxAlpha = 0.85f;

        /// <summary>0 when far, rising smoothly to <see cref="MaxAlpha"/> when close.</summary>
        public static float Alpha(float distance)
        {
            if (!(distance < StartDistance)) return 0f; // also covers NaN
            if (distance <= FullDistance) return MaxAlpha;
            float t = 1f - (distance - FullDistance) / (StartDistance - FullDistance);
            return MaxAlpha * t * t * (3f - 2f * t);
        }
    }
}
