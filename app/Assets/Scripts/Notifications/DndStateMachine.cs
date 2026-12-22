namespace DiyVr.Notifications
{
    /// <summary>NotificationManager.INTERRUPTION_FILTER_* values.</summary>
    public static class DndFilter
    {
        public const int Unknown = 0;
        public const int All = 1;       // Do Not Disturb off
        public const int Priority = 2;  // only what the owner allows (calls, alarms...) comes through
        public const int None = 3;
        public const int Alarms = 4;
    }

    /// <summary>What we remember so a crash can be undone.</summary>
    public struct DndRecord
    {
        public bool Engaged;
        public int Previous;
        public int Applied;
    }

    /// <summary>The phone's Do Not Disturb controls. The Android version lives in NotificationBridge.</summary>
    public interface IDndBackend
    {
        bool HasAccess { get; }
        /// <summary>True on Android 15+, where an app's request only turns on or off a rule owned by this app.</summary>
        bool PerAppRule { get; }
        int GetFilter();
        bool SetFilter(int filter);
    }

    /// <summary>Keeps the record across a crash (survives the process dying).</summary>
    public interface IDndStore
    {
        DndRecord Load();
        void Save(DndRecord record);
        void Clear();
    }

    public enum DndState
    {
        /// <summary>Not engaged.</summary>
        Idle,
        /// <summary>We switched it on and will switch it back.</summary>
        Engaged,
        /// <summary>The owner already had Do Not Disturb on: we left it alone.</summary>
        UserHadDnd,
        /// <summary>Do Not Disturb access is not granted.</summary>
        NoAccess,
        /// <summary>Android refused the change.</summary>
        Failed
    }

    /// <summary>
    /// Do Not Disturb while the app is in front. Rules:
    /// 1. Never touch it when the owner already has it on.
    /// 2. Write the record BEFORE changing the phone, so a crash right after is recoverable.
    /// 3. Restore on pause, on quit and at the next start (RecoverOnStart) if a record is left over.
    /// 4. Restore only if the phone is still in the state we put it in (the owner may have changed it since),
    ///    except on Android 15+ where our own rule is always switched off (that cannot hurt the owner's own setting).
    /// 5. We use Priority, so calls and alarms the owner allows still come through.
    /// </summary>
    public sealed class DndStateMachine
    {
        private readonly IDndBackend _backend;
        private readonly IDndStore _store;

        // Android applies our own restore a moment later. Engage right after could read our stale filter and wrongly
        // decide the owner had Do Not Disturb on. After we changed something, look again a few times (never change a
        // setting that is still on after the retries: that one is the owner's).
        public const float RetrySeconds = 1.5f;
        public const int MaxRetries = 3;
        private int _retriesLeft;
        private float _retryIn;

        public DndState State { get; private set; }

        /// <summary>Call every frame with the elapsed time; runs the delayed re-check.</summary>
        public void Tick(float dt)
        {
            if (_retryIn <= 0f) return;
            _retryIn -= dt;
            if (_retryIn <= 0f) Engage();
        }

        public DndStateMachine(IDndBackend backend, IDndStore store)
        {
            _backend = backend;
            _store = store;
            State = DndState.Idle;
        }

        public bool IsEngaged { get { return State == DndState.Engaged; } }

        public string Describe()
        {
            switch (State)
            {
                case DndState.Engaged: return "Do Not Disturb on while the app is open";
                case DndState.UserHadDnd: return "Do Not Disturb was already on, left as it is";
                case DndState.NoAccess: return "Do Not Disturb access is off (phone banners will still show)";
                case DndState.Failed: return "Android refused the Do Not Disturb change";
                default: return "Do Not Disturb not used";
            }
        }

        public void Engage()
        {
            if (State == DndState.Engaged) return;
            _retryIn = 0f;
            if (!_backend.HasAccess)
            {
                State = DndState.NoAccess;
                return;
            }

            // A leftover record means a previous run never restored: undo that first, so "previous" is the owner's setting.
            if (_store.Load().Engaged) Restore();

            int current = _backend.GetFilter();
            if (current != DndFilter.All && current != DndFilter.Unknown)
            {
                State = DndState.UserHadDnd;
                if (_retriesLeft > 0)
                {
                    _retriesLeft--;
                    _retryIn = RetrySeconds;
                }
                return;
            }

            _store.Save(new DndRecord { Engaged = true, Previous = DndFilter.All, Applied = DndFilter.Priority });
            if (_backend.SetFilter(DndFilter.Priority))
            {
                State = DndState.Engaged;
                _retryIn = 0f;
                _retriesLeft = 0;
            }
            else
            {
                _store.Clear();
                State = DndState.Failed;
            }
        }

        /// <summary>Puts Do Not Disturb back (pause or quit). Safe to call any time, also twice.</summary>
        public void Restore()
        {
            // Letting go also cancels a delayed re-check, otherwise it would switch Do Not Disturb on later.
            _retryIn = 0f;
            DndRecord record = _store.Load();
            if (!record.Engaged)
            {
                if (State == DndState.Engaged) State = DndState.Idle;
                return;
            }

            bool done = true;
            if (_backend.HasAccess)
            {
                if (_backend.PerAppRule)
                {
                    done = _backend.SetFilter(DndFilter.All);
                }
                else if (IsOursOrPrevious(_backend.GetFilter(), record))
                {
                    int target = record.Previous == DndFilter.Unknown ? DndFilter.All : record.Previous;
                    done = _backend.SetFilter(target);
                }
                // else: the owner changed it meanwhile; leave their choice.
            }
            else
            {
                // Access was taken away: we cannot change anything now. Keep the record so a later start can try again.
                done = false;
            }

            if (done)
            {
                _retriesLeft = MaxRetries;
                _store.Clear();
                State = DndState.Idle;
            }
            else
            {
                State = DndState.Failed;
            }
        }

        // A read that still shows the old value (Android applies changes late) looks like "previous"; setting it again is
        // harmless, while skipping would leave our Do Not Disturb stuck on. Anything else is the owner's own choice.
        private static bool IsOursOrPrevious(int current, DndRecord record)
        {
            return current == record.Applied || current == record.Previous || current == DndFilter.Unknown;
        }

        /// <summary>At app start, before anything else: undo a Do Not Disturb that a crash left switched on.</summary>
        public void RecoverOnStart()
        {
            if (_store.Load().Engaged) Restore();
        }
    }
}
