namespace DiyVr.Hands
{
    /// <summary>
    /// Limits how often a new hand-tracking frame is started (used by the thermal governor, ticket 7.1).
    /// Pure maths. Ask <see cref="IsReady"/> before grabbing a camera image and call <see cref="Started"/>
    /// when a frame really was handed to the worker.
    /// </summary>
    public sealed class HandRateLimiter
    {
        /// <summary>A frame may start a little early (this share of the interval) so frame-time rounding does not halve the rate.</summary>
        public const double Slack = 0.9;

        private double _lastStart = double.NegativeInfinity;

        /// <summary>Maximum frames per second; 0 or less = no limit.</summary>
        public float MaxRate { get; set; }

        public bool IsReady(double now)
        {
            if (MaxRate <= 0f) return true;
            return now - _lastStart >= Slack / MaxRate;
        }

        public void Started(double now)
        {
            _lastStart = now;
        }

        public void Reset()
        {
            _lastStart = double.NegativeInfinity;
        }
    }
}
