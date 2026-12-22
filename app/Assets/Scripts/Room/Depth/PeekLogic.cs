namespace DiyVr.Room
{
    /// <summary>The camera view as the peek logic sees it: only the manual "camera view on" switch.</summary>
    public interface IPeekTarget
    {
        /// <summary>True while the camera view is on because someone (the user or a peek) switched it on.</summary>
        bool ManualOn { get; }
        void SetManual(bool on);
    }

    /// <summary>
    /// Pure state machine for the camera peek.
    ///  - Peek while the view is off: switch it on, remember to switch it off again, at the end time.
    ///  - Peek while the user already has it on by hand: nothing to do, and it stays on afterwards.
    ///  - Peek while peeking: extends the end time, never shortens it.
    ///  - If the user switches the view off during a peek, the peek is over and nothing is restored.
    ///  - Toggle: ends a peek, or switches a hand-made view off, or starts a peek with no end time.
    /// "Restore" means SetManual(false); the passthrough state machine then returns to Off, or to the
    /// tracking-lost view if tracking is lost right then.
    /// </summary>
    public sealed class PeekLogic
    {
        private readonly IPeekTarget _target;
        private double _end;
        private bool _userCancelled;

        public PeekLogic(IPeekTarget target) { _target = target; }

        public bool IsPeeking { get; private set; }
        /// <summary>When the peek ends (seconds on the caller's clock); double.MaxValue for "until toggled".</summary>
        public double EndTime { get { return _end; } }

        /// <summary>Shows the camera view for <paramref name="seconds"/>, then goes back.</summary>
        public void Peek(float seconds, double now)
        {
            if (!(seconds > 0f) || _target == null) return;
            double end = now + seconds;
            if (IsPeeking)
            {
                if (end > _end) _end = end;
                return;
            }
            if (_target.ManualOn) return; // the user has the view on already; leave it alone
            _target.SetManual(true);
            if (!_target.ManualOn) return; // nothing there to show it
            IsPeeking = true;
            _end = end;
        }

        /// <summary>Ends a peek, or toggles the view by hand-style, or starts a peek that lasts until the next Toggle.</summary>
        public void Toggle(double now)
        {
            if (_target == null) return;
            if (IsPeeking) { End(); return; }
            if (_target.ManualOn) { _target.SetManual(false); return; }
            _target.SetManual(true);
            if (!_target.ManualOn) return;
            IsPeeking = true;
            _end = double.MaxValue;
        }

        /// <summary>Call every frame.</summary>
        public void Tick(double now)
        {
            if (!IsPeeking) return;
            if (_target == null || !_target.ManualOn)
            {
                // The user switched the view off by hand: they win.
                IsPeeking = false;
                _userCancelled = true;
                return;
            }
            if (now >= _end) End();
        }

        /// <summary>True once after the user ended a peek by hand (used to stop an auto peek from re-opening at once).</summary>
        public bool ConsumeUserCancelled()
        {
            bool c = _userCancelled;
            _userCancelled = false;
            return c;
        }

        private void End()
        {
            IsPeeking = false;
            if (_target != null && _target.ManualOn) _target.SetManual(false);
        }
    }
}
