namespace DiyVr.Notifications
{
    /// <summary>
    /// Joins the pieces: takes events from the phone, filters them, applies privacy, fills the history and the toast
    /// queue. Pure C#, so it is fully testable. The Unity side only feeds it events and draws the toast.
    /// </summary>
    public sealed class NotificationHub
    {
        /// <summary>Notifications older than this when we see them (app was paused) go to the history without a toast.</summary>
        public const long MaxToastAgeMs = 15000;

        public readonly NotificationHistory History = new NotificationHistory();
        public readonly ToastQueue Toasts = new ToastQueue();

        private readonly string _ownPackage;

        /// <summary>When false, events still fill the history but no toasts are queued.</summary>
        public bool ToastsEnabled = true;

        /// <summary>Show only app names, for when someone else watches a screen share. Default off.</summary>
        public bool HideText;

        public NotificationHub(string ownPackage)
        {
            _ownPackage = ownPackage;
        }

        public void Ingest(NotificationEvent ev, long nowMs)
        {
            NotificationItem item = ev.Item;
            if (item == null) return;

            if (ev.Op == NotificationOp.Remove)
            {
                History.Remove(item.Key);
                Toasts.Remove(item.Key);
                return;
            }

            if (!NotificationFilter.ShouldShow(item, _ownPackage))
            {
                // It may have been shown before it turned ongoing; drop any older copy.
                History.Remove(item.Key);
                Toasts.Remove(item.Key);
                return;
            }

            NotificationItem safe = NotificationFilter.ApplyPrivacy(item, HideText);
            NotificationItem previous = History.Find(safe.Key);
            History.AddOrUpdate(safe);

            if (ev.Op == NotificationOp.Seed || !ToastsEnabled) return;
            if (nowMs - safe.TimeMs > MaxToastAgeMs) return;
            // The same text posted again (progress ticks, re-posts) is an update, not news.
            if (previous != null && SameContent(previous, safe)) return;
            Toasts.Enqueue(safe);
        }

        // Private notifications have no text to compare, so they count as the same only when posted at the same moment.
        private static bool SameContent(NotificationItem a, NotificationItem b)
        {
            if (a.Hidden != b.Hidden) return false;
            if (b.Hidden) return a.TimeMs == b.TimeMs;
            return a.Title == b.Title && a.Text == b.Text;
        }
    }
}
