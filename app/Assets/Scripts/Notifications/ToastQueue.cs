using System.Collections.Generic;

namespace DiyVr.Notifications
{
    /// <summary>
    /// Which notification is on the toast panel now and which are waiting. Pure logic: the view asks for Current and
    /// calls Tick every frame. Each toast shows for ShowSeconds, with a short gap between toasts. At most MaxPending
    /// wait; when more arrive the oldest waiting one is dropped (it is still in the history).
    /// </summary>
    public sealed class ToastQueue
    {
        public const float ShowSeconds = 5f;
        public const float GapSeconds = 0.35f;
        public const int MaxPending = 6;

        private readonly List<NotificationItem> _pending = new List<NotificationItem>();
        private NotificationItem _current;
        private float _shownFor;
        private float _gap;

        /// <summary>The toast to draw now, or null.</summary>
        public NotificationItem Current { get { return _current; } }
        public int PendingCount { get { return _pending.Count; } }
        public bool IsIdle { get { return _current == null && _pending.Count == 0; } }

        /// <summary>Bumped when the current toast changed (new one, replaced text or gone), so the view rebuilds only then.</summary>
        public int Version { get; private set; }

        /// <summary>
        /// Queues a toast. If the same key is already waiting or showing it is updated in place (a chat that gets
        /// another line should not queue ten copies); a showing toast gets its full time again.
        /// </summary>
        public void Enqueue(NotificationItem item)
        {
            if (item == null) return;
            if (_current != null && _current.Key == item.Key)
            {
                _current = item;
                _shownFor = 0f;
                Version++;
                return;
            }
            for (int i = 0; i < _pending.Count; i++)
            {
                if (_pending[i].Key == item.Key)
                {
                    _pending[i] = item;
                    return;
                }
            }
            _pending.Add(item);
            while (_pending.Count > MaxPending) _pending.RemoveAt(0);
        }

        /// <summary>The phone dismissed the notification: it stops waiting and, if showing, goes away.</summary>
        public void Remove(string key)
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
                if (_pending[i].Key == key) _pending.RemoveAt(i);
            if (_current != null && _current.Key == key)
            {
                _current = null;
                _gap = GapSeconds;
                Version++;
            }
        }

        public void Clear()
        {
            _pending.Clear();
            if (_current != null) Version++;
            _current = null;
        }

        public void Tick(float dt)
        {
            if (dt < 0f) dt = 0f;
            if (_current != null)
            {
                _shownFor += dt;
                if (_shownFor >= ShowSeconds)
                {
                    _current = null;
                    _gap = GapSeconds;
                    Version++;
                }
                return;
            }
            if (_pending.Count == 0) return;
            if (_gap > 0f)
            {
                _gap -= dt;
                if (_gap > 0f) return;
            }
            _current = _pending[0];
            _pending.RemoveAt(0);
            _shownFor = 0f;
            Version++;
        }
    }
}
