namespace DiyVr.Power
{
    /// <summary>Extra caps on top of the heat steps (set by Eco mode, read by the one place that applies levers).</summary>
    public static class PowerLimits
    {
        /// <summary>Hand results per second; 0 = no extra cap.</summary>
        public static float HandRateCap;
        /// <summary>Eye picture scale cap; 1 = no extra cap.</summary>
        public static float ResolutionCap = 1f;

        /// <summary>The stricter of two hand rates where 0 means "no limit".</summary>
        public static float CombineRate(float a, float b)
        {
            if (a <= 0f) return b <= 0f ? 0f : b;
            if (b <= 0f) return a;
            return a < b ? a : b;
        }

        public static void Clear()
        {
            HandRateCap = 0f;
            ResolutionCap = 1f;
        }
    }
}
