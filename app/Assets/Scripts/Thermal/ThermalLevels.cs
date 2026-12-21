namespace DiyVr.Thermal
{
    /// <summary>
    /// What each governor level asks of the app. Levers in order: hand tracking first, then picture
    /// resolution, then frame rate at the last level only.
    /// </summary>
    public static class ThermalLevels
    {
        /// <summary>Hand tracking runs at this many results per second at full quality (the camera delivers 30).</summary>
        public const int FullHandRate = 30;

        /// <summary>Frame cap at the last level. The display stays at its refresh rate; only the app's cap changes.</summary>
        public const int LastLevelFrameCap = 60;

        /// <summary>Hand-tracking rate per second for a level. Level 0 is 30 (no limit).</summary>
        public static int HandRate(int level)
        {
            switch (Clamp(level))
            {
                case 0: return 30;
                case 1: return 20;
                case 2: return 15;
                default: return 10;
            }
        }

        /// <summary>Eye picture size scale for a level (1.0 = full).</summary>
        public static float ResolutionScale(int level)
        {
            switch (Clamp(level))
            {
                case 0:
                case 1: return 1.0f;
                case 2: return 0.85f;
                default: return 0.7f;
            }
        }

        /// <summary>App frame cap for a level, or 0 = leave the app's normal cap alone.</summary>
        public static int FrameCap(int level)
        {
            return Clamp(level) >= ThermalGovernorLogic.MaxLevel ? LastLevelFrameCap : 0;
        }

        /// <summary>Hand rate for the limiter: 0 = no limit (level 0).</summary>
        public static float HandLimiterRate(int level)
        {
            return Clamp(level) == 0 ? 0f : HandRate(level);
        }

        public static int Clamp(int level)
        {
            return level < 0 ? 0 : (level > ThermalGovernorLogic.MaxLevel ? ThermalGovernorLogic.MaxLevel : level);
        }

        /// <summary>"Heat: step 2, hands 15/s, picture 85%".</summary>
        public static string Describe(int level)
        {
            level = Clamp(level);
            string s = "Heat: step " + level + ", hands " + HandRate(level) + "/s, picture "
                + (int)(ResolutionScale(level) * 100f + 0.5f) + "%";
            if (FrameCap(level) > 0) s += ", fps cap " + FrameCap(level);
            return s;
        }
    }
}
