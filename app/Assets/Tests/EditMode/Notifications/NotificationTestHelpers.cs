using DiyVr.Notifications;

namespace DiyVr.Tests
{
    internal static class N
    {
        public static NotificationItem Item(string key, string title = "Anna", string text = "Hello there", string pkg = "com.chat", long time = 1000)
        {
            return new NotificationItem
            {
                Key = key, Package = pkg, AppName = "Chat", Title = title, Text = text, TimeMs = time,
                Flags = 0, Visibility = NotificationItem.VisibilityPublic
            };
        }

        public static NotificationEvent Post(NotificationItem item) { return new NotificationEvent { Op = NotificationOp.Post, Item = item }; }
        public static NotificationEvent Seed(NotificationItem item) { return new NotificationEvent { Op = NotificationOp.Seed, Item = item }; }
        public static NotificationEvent Remove(string key) { return new NotificationEvent { Op = NotificationOp.Remove, Item = new NotificationItem { Key = key } }; }
    }
}
