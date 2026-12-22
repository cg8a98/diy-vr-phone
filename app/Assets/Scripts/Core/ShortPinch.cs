namespace DiyVr.Core
{
    /// <summary>
    /// "One pinch, one action": acts when the pinch is let go, and only if it was short and nobody else wanted it at any
    /// moment while it lasted. A pinch held longer belongs to the home menu (pinch and hold). Pure.
    /// </summary>
    public sealed class ShortPinch
    {
        /// <summary>Same time as the home menu's hold to open.</summary>
        public const float HoldSeconds = 1f;

        private readonly float _maxSeconds;
        private bool _was;
        private bool _spent;
        private float _held;

        public ShortPinch() : this(HoldSeconds) { }
        public ShortPinch(float maxSeconds) { _maxSeconds = maxSeconds; }

        /// <summary>A pinch that is running now (or starts before the next frame without one) does nothing.</summary>
        public void Spend() { _spent = true; }

        /// <summary>Call every frame. True on the frame a short pinch that was ours is let go.</summary>
        public bool Update(bool pinching, bool blocked, float deltaTime)
        {
            if (blocked && pinching) _spent = true;
            if (pinching)
            {
                if (!_was) _held = 0f;
                _was = true;
                _held += deltaTime;
                return false;
            }
            bool act = _was && !_spent && !blocked && _held < _maxSeconds;
            _was = false;
            _spent = false;
            return act;
        }
    }
}
