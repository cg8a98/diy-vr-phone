namespace DiyVr.Thermal
{
    /// <summary>
    /// The optional last heat step (ticket 7.2): a 30 fps cap, only when every other step is already taken and
    /// Android's forecast still says Severe, and never during a PC game or film. Pure.
    /// </summary>
    public sealed class HalfRateLogic
    {
        public const int FrameCap = 30;
        /// <summary>Severe for this long at the last step before the cap goes on.</summary>
        public const double EngageSeconds = 20.0;
        /// <summary>Not hot for this long before the cap comes off.</summary>
        public const double ReleaseSeconds = 60.0;

        private double _severeSince = double.NaN;
        private double _calmSince = double.NaN;

        public bool Engaged { get; private set; }

        public void Reset()
        {
            Engaged = false;
            _severeSince = _calmSince = double.NaN;
        }

        public bool Update(double now, int level, bool severeForecast, bool hot, bool busy)
        {
            if (busy) { Reset(); return false; }
            if (Engaged)
            {
                if (hot) _calmSince = double.NaN;
                else if (double.IsNaN(_calmSince)) _calmSince = now;
                else if (now - _calmSince >= ReleaseSeconds) Reset();
                return Engaged;
            }
            if (level < ThermalGovernorLogic.MaxLevel || !severeForecast) { _severeSince = double.NaN; return false; }
            if (double.IsNaN(_severeSince)) _severeSince = now;
            if (now - _severeSince >= EngageSeconds) { Engaged = true; _calmSince = double.NaN; }
            return Engaged;
        }
    }
}
