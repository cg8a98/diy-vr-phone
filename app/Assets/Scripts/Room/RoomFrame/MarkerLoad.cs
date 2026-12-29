namespace DiyVr.Room
{
    /// <summary>
    /// The state of putting the marker pictures into ARCore's library, as plain logic: nothing is added until the AR
    /// session is tracking, a rejected picture is tried again a few times, and only the last refusal is a failure.
    /// </summary>
    public sealed class MarkerLoad
    {
        public const int MaxAttempts = 4;
        public const float RetryDelaySeconds = 2f;

        private enum State { Waiting, Pending, Added }

        private readonly State[] _state;
        private readonly int[] _attempts;
        private readonly float[] _notBefore;

        public MarkerLoad(int count)
        {
            _state = new State[count];
            _attempts = new int[count];
            _notBefore = new float[count];
        }

        public bool AllAdded
        {
            get
            {
                for (int i = 0; i < _state.Length; i++) if (_state[i] != State.Added) return false;
                return true;
            }
        }

        /// <summary>True when marker <paramref name="i"/> should be handed to ARCore now. Follow with <see cref="Started"/>.</summary>
        public bool ShouldStart(int i, float now, bool sessionTracking)
        {
            return sessionTracking && _state[i] == State.Waiting && now >= _notBefore[i];
        }

        public void Started(int i)
        {
            _state[i] = State.Pending;
            _attempts[i]++;
        }

        public bool IsPending(int i) { return _state[i] == State.Pending; }

        public void Succeeded(int i) { _state[i] = State.Added; }

        /// <summary>One attempt was refused. Returns true when that was the last one: give up.</summary>
        public bool Rejected(int i, float now)
        {
            _state[i] = State.Waiting;
            _notBefore[i] = now + RetryDelaySeconds;
            return _attempts[i] >= MaxAttempts;
        }
    }
}
