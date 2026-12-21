namespace DiyVr.Notifications
{
    /// <summary>Which notifications are worth showing in the headset, and how private ones are shown.</summary>
    public static class NotificationFilter
    {
        /// <summary>
        /// False for ongoing and foreground-service notifications (music players, downloads, our own services),
        /// group summaries (the individual messages come separately) and our own notifications.
        /// </summary>
        public static bool ShouldShow(NotificationItem item, string ownPackage)
        {
            if (item == null || string.IsNullOrEmpty(item.Key)) return false;
            if (!string.IsNullOrEmpty(ownPackage) && item.Package == ownPackage) return false;
            if ((item.Flags & NotificationItem.FlagOngoingEvent) != 0) return false;
            if ((item.Flags & NotificationItem.FlagForegroundService) != 0) return false;
            if ((item.Flags & NotificationItem.FlagGroupSummary) != 0) return false;
            return true;
        }

        /// <summary>
        /// Private and secret notifications show only the app name. Anything that is not clearly public is treated as
        /// private. Returns a copy; the input is not changed.
        /// </summary>
        public static NotificationItem ApplyPrivacy(NotificationItem item)
        {
            NotificationItem copy = item.Clone();
            if (copy.Visibility != NotificationItem.VisibilityPublic)
            {
                copy.Title = string.Empty;
                copy.Text = string.Empty;
                copy.Hidden = true;
            }
            return copy;
        }
    }
}
