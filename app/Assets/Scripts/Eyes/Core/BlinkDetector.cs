namespace DiyVr.Eyes
{
    public enum LidState { Open, Closing, Closed }

    /// <summary>
    /// Says from the pupil sightings of one eye whether the lid is open, on its way, or shut. Only an Open picture
    /// should move the gaze; everything else holds the last good direction.
    /// </summary>
    public sealed class BlinkDetector
    {
        const int OpenAgainAfter = 2;   // good pictures in a row after a blink
        const int AcceptChangeAfter = 15;

        float usualRadius, usualShape;
        int good, odd;

        public LidState State { get; private set; } = LidState.Closed;

        public void Reset()
        {
            usualRadius = usualShape = 0;
            good = odd = 0;
            State = LidState.Closed;
        }

        public LidState Update(in PupilResult p)
        {
            if (!p.Found || p.Confidence < 0.2f)
            {
                good = odd = 0;
                return State = LidState.Closed;
            }
            float shape = p.Major > 0 ? p.Minor / p.Major : 0;
            bool covered = p.Confidence < 0.5f || p.Openness < 0.75f;
            // A lid coming down makes the outline smaller and flatter all at once.
            bool changed = usualRadius > 0 && (p.Radius < 0.8f * usualRadius || shape < usualShape - 0.2f);
            // Less than 0.6 of the usual size is most likely a lash or the lid edge of a shut eye.
            bool tiny = usualRadius > 0 && p.Radius < 0.6f * usualRadius;
            odd = !covered && changed ? odd + 1 : 0;
            // If it stays like that and is clearly seen, the pupil or the view really changed.
            if (odd > (tiny ? 6 * AcceptChangeAfter : AcceptChangeAfter)) { usualRadius = 0; changed = tiny = false; }
            if (covered || changed)
            {
                good = 0;
                return State = tiny ? LidState.Closed : LidState.Closing;
            }

            usualRadius = usualRadius <= 0 ? p.Radius : usualRadius + 0.1f * (p.Radius - usualRadius);
            usualShape = usualShape <= 0 ? shape : usualShape + 0.2f * (shape - usualShape);
            if (State != LidState.Open && ++good < OpenAgainAfter) return State = LidState.Closing;
            return State = LidState.Open;
        }
    }
}
