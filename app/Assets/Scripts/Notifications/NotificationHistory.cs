using System;
using System.Collections.Generic;

namespace DiyVr.Notifications
{
    /// <summary>
    /// The last notifications, newest first, in memory only (never saved). The home menu will show these.
    /// An update replaces the entry with the same key and moves it to the top; a removal on the phone removes it.
    /// </summary>
    public sealed class NotificationHistory
    {
        public const int Capacity = 50;

        private readonly List<NotificationItem> _items = new List<NotificationItem>(Capacity + 1);

        /// <summary>Raised after any change (add, update, remove, clear).</summary>
        public event Action Changed;

        public IReadOnlyList<NotificationItem> Items { get { return _items; } }
        public int Count { get { return _items.Count; } }

        /// <summary>Adds a new entry or replaces the one with the same key. Returns true when it replaced one.</summary>
        public bool AddOrUpdate(NotificationItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.Key)) return false;
            bool replaced = false;
            int index = IndexOf(item.Key);
            if (index >= 0)
            {
                _items.RemoveAt(index);
                replaced = true;
            }
            _items.Insert(0, item);
            while (_items.Count > Capacity) _items.RemoveAt(_items.Count - 1);
            RaiseChanged();
            return replaced;
        }

        public bool Remove(string key)
        {
            int index = IndexOf(key);
            if (index < 0) return false;
            _items.RemoveAt(index);
            RaiseChanged();
            return true;
        }

        public void Clear()
        {
            if (_items.Count == 0) return;
            _items.Clear();
            RaiseChanged();
        }

        public NotificationItem Find(string key)
        {
            int index = IndexOf(key);
            return index >= 0 ? _items[index] : null;
        }

        private int IndexOf(string key)
        {
            if (key == null) return -1;
            for (int i = 0; i < _items.Count; i++)
                if (_items[i].Key == key) return i;
            return -1;
        }

        private void RaiseChanged()
        {
            Action handler = Changed;
            if (handler != null) handler();
        }
    }
}
