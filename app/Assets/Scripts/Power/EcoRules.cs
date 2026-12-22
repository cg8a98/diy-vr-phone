namespace DiyVr.Power
{
    /// <summary>The numbers of Eco mode and idle saving, and when plane detection may stop. Pure.</summary>
    public static class EcoRules
    {
        public const float HandRate = 15f;
        public const float PictureScale = 0.85f;
        /// <summary>Seconds between depth samples while standing still (normally 0.2).</summary>
        public const float StillDepthInterval = 0.4f;
        public const double StillSeconds = 2.0;
        public const float StillMetres = 0.03f;
        public const float StillDegrees = 3f;

        /// <summary>Nobody wearing it: this long, inside this small a box (a worn head moves more).</summary>
        public const double IdleSeconds = 60.0;
        public const float IdleMetres = 0.01f;
        public const float IdleDegrees = 0.8f;

        /// <summary>Planes are found at the start of a session and then kept, so the floor is known later.</summary>
        public const double PlaneWarmupSeconds = 60.0;

        public static bool PlanesNeeded(bool eco, double sessionSeconds, bool planesShown, bool placingObjects,
            bool accuracyOpen, bool roomSetupShown)
        {
            return !eco || sessionSeconds < PlaneWarmupSeconds || planesShown || placingObjects || accuracyOpen || roomSetupShown;
        }
    }
}
