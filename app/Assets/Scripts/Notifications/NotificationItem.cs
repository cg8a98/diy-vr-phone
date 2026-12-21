namespace DiyVr.Notifications
{
    /// <summary>What kind of event the phone sent.</summary>
    public enum NotificationOp
    {
        /// <summary>Posted or updated.</summary>
        Post,
        /// <summary>Was already in the shade when we connected: history only, no toast.</summary>
        Seed,
        /// <summary>Dismissed or cancelled.</summary>
        Remove
    }

    /// <summary>One notification as the headset knows it. Lives in memory only.</summary>
    public sealed class NotificationItem
    {
        // Notification.flags bits (android.app.Notification).
        public const int FlagOngoingEvent = 0x00000002;
        public const int FlagForegroundService = 0x00000040;
        public const int FlagGroupSummary = 0x00000200;

        // Notification.visibility values.
        public const int VisibilitySecret = -1;
        public const int VisibilityPrivate = 0;
        public const int VisibilityPublic = 1;

        public string Key = string.Empty;
        public string Package = string.Empty;
        public string AppName = string.Empty;
        public string Title = string.Empty;
        public string Text = string.Empty;
        /// <summary>Post time, milliseconds since 1970 (UTC).</summary>
        public long TimeMs;
        public int Flags;
        public int Visibility = VisibilityPublic;
        /// <summary>True when title and text were hidden because the notification is private or secret.</summary>
        public bool Hidden;

        public NotificationItem Clone()
        {
            return (NotificationItem)MemberwiseClone();
        }
    }

    /// <summary>A parsed message from the phone side.</summary>
    public struct NotificationEvent
    {
        public NotificationOp Op;
        public NotificationItem Item;
    }
}
