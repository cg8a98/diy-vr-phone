using System;

namespace DiyVr.Tracking
{
    /// <summary>
    /// How long one frame really lasts on the screen (ticket 7.2), from the measured frame times and the app's frame cap.
    /// The median of the last few frames ignores single hitches; values close to a normal screen step (120/90/60/30) are
    /// taken as exactly that step. Pure, no garbage.
    /// </summary>
    public sealed class DisplayTimeEstimator
    {
        public const float DefaultFrame = 1f / 60f;
        public const int Window = 9;
        public const int MinSamples = 5;
        private const float Shortest = 1f / 120f;
        private const float Longest = 1f / 20f;
        private const float Snap = 0.0015f;
        private static readonly float[] Steps = { 1f / 120f, 1f / 90f, 1f / 60f, 1f / 30f };

        private readonly float[] _ring = new float[Window];
        private readonly float[] _sorted = new float[Window];
        private int _count, _next;

        public void Add(float frameSeconds)
        {
            if (!(frameSeconds > 0f)) return;
            _ring[_next] = Math.Max(Shortest, Math.Min(Longest, frameSeconds));
            _next = (_next + 1) % Window;
            if (_count < Window) _count++;
        }

        public void Clear() { _count = 0; _next = 0; }

        /// <summary>Expected frame time in seconds. <paramref name="frameCap"/> is the app's cap in frames per second (0 or less = none).</summary>
        public float FrameSeconds(int frameCap)
        {
            float frame = DefaultFrame;
            if (_count >= MinSamples)
            {
                for (int i = 0; i < Window; i++) _sorted[i] = i < _count ? _ring[i] : float.MaxValue;
                Array.Sort(_sorted);
                frame = _sorted[_count / 2];
            }
            // A cap can only make frames longer; it is known before the measurement catches up.
            if (frameCap > 0 && 1f / frameCap > frame) frame = 1f / frameCap;
            for (int i = 0; i < Steps.Length; i++)
                if (Math.Abs(frame - Steps[i]) <= Snap) return Steps[i];
            return frame;
        }
    }
}
