using System.Collections.Generic;

namespace DiyVr.HomeSpaceFeature
{
    /// <summary>What the window opened last is doing.</summary>
    public enum RestorePhase { Missing, Pending, Settled }

    /// <summary>
    /// Reopens saved windows one at a time: the next one only after the previous is live or has failed. Each window is tried
    /// once. When Shizuku is not ready it stops and waits for <see cref="BringBack"/>; it never retries by itself. Pure.
    /// </summary>
    public sealed class RestoreQueue
    {
        /// <summary>Shizuku may need a moment after app start before it answers.</summary>
        public const float GraceSeconds = 5f;
        /// <summary>A window that says nothing for this long is not waited for any longer.</summary>
        public const float PendingTimeout = 45f;

        private readonly List<string> _queue = new List<string>();
        private string _current;
        private float _openedAt, _startedAt;

        /// <summary>True when windows are waiting but Shizuku was not ready: show "Bring back".</summary>
        public bool IsBlocked { get; private set; }
        public bool IsActive { get { return _queue.Count > 0 || _current != null; } }
        public int Waiting { get { return _queue.Count; } }
        public string Current { get { return _current; } }

        public void Start(IEnumerable<string> packages, float now)
        {
            Clear();
            foreach (string p in packages) Add(p);
            _startedAt = now;
        }

        public void Add(string package)
        {
            if (!string.IsNullOrEmpty(package) && !_queue.Contains(package)) _queue.Add(package);
        }

        public void Clear()
        {
            _queue.Clear();
            _current = null;
            IsBlocked = false;
        }

        public void Remove(string package)
        {
            _queue.Remove(package);
            if (_current == package) _current = null;
            if (_queue.Count == 0) IsBlocked = false;
        }

        /// <summary>The owner pressed "Bring back". Does nothing (stays blocked) when Shizuku is still not ready.</summary>
        public bool BringBack(bool ready, float now)
        {
            if (!ready) return false;
            IsBlocked = false;
            _startedAt = now;
            return true;
        }

        /// <summary>
        /// Returns the package to open now, or null. <paramref name="ready"/>: Shizuku can open windows.
        /// <paramref name="hold"/>: do not open anything this moment (the app list is open, home space is suspended).
        /// </summary>
        public string Tick(float now, bool ready, bool hold, RestorePhase current)
        {
            if (_current != null)
            {
                if (current == RestorePhase.Pending && now - _openedAt < PendingTimeout) return null;
                _current = null;
            }
            if (_queue.Count == 0 || IsBlocked || hold) return null;
            if (!ready)
            {
                if (now - _startedAt >= GraceSeconds) IsBlocked = true;
                return null;
            }
            _current = _queue[0];
            _queue.RemoveAt(0);
            _openedAt = now;
            _startedAt = now;
            return _current;
        }
    }
}
