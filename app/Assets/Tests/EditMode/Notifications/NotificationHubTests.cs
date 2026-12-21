using DiyVr.Notifications;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class NotificationHubTests
    {
        private const long Now = 100000;

        private static NotificationHub NewHub() { return new NotificationHub("com.diyvr"); }

        [Test]
        public void NewNotification_GoesToHistoryAndToast()
        {
            var hub = NewHub();
            hub.Ingest(N.Post(N.Item("a", time: Now - 500)), Now);
            Assert.AreEqual(1, hub.History.Count);
            Assert.AreEqual(1, hub.Toasts.PendingCount);
        }

        [Test]
        public void Update_ChangesTextAndQueuesOnlyWhenTextChanged()
        {
            var hub = NewHub();
            hub.Ingest(N.Post(N.Item("a", text: "one", time: Now)), Now);
            hub.Ingest(N.Post(N.Item("a", text: "one", time: Now)), Now);
            Assert.AreEqual(1, hub.Toasts.PendingCount);
            hub.Ingest(N.Post(N.Item("a", text: "two", time: Now)), Now);
            Assert.AreEqual(1, hub.History.Count);
            Assert.AreEqual("two", hub.History.Items[0].Text);
            Assert.AreEqual(1, hub.Toasts.PendingCount, "same key updates the waiting toast in place");
        }

        [Test]
        public void Remove_ClearsHistoryAndToast()
        {
            var hub = NewHub();
            hub.Ingest(N.Post(N.Item("a", time: Now)), Now);
            hub.Ingest(N.Remove("a"), Now);
            Assert.AreEqual(0, hub.History.Count);
            Assert.AreEqual(0, hub.Toasts.PendingCount);
        }

        [Test]
        public void OngoingOwnAndSummary_AreIgnored()
        {
            var hub = NewHub();
            var ongoing = N.Item("a", time: Now); ongoing.Flags = NotificationItem.FlagOngoingEvent;
            var summary = N.Item("b", time: Now); summary.Flags = NotificationItem.FlagGroupSummary;
            hub.Ingest(N.Post(ongoing), Now);
            hub.Ingest(N.Post(summary), Now);
            hub.Ingest(N.Post(N.Item("c", pkg: "com.diyvr", time: Now)), Now);
            Assert.AreEqual(0, hub.History.Count);
            Assert.AreEqual(0, hub.Toasts.PendingCount);
        }

        [Test]
        public void NotificationThatTurnsOngoing_IsDropped()
        {
            var hub = NewHub();
            hub.Ingest(N.Post(N.Item("a", time: Now)), Now);
            var ongoing = N.Item("a", text: "x", time: Now); ongoing.Flags = NotificationItem.FlagOngoingEvent;
            hub.Ingest(N.Post(ongoing), Now);
            Assert.AreEqual(0, hub.History.Count);
        }

        [Test]
        public void Private_StoredWithoutText_AndEveryNewPostStillToasts()
        {
            var hub = NewHub();
            var p1 = N.Item("a", "Bank", "code 1234", time: Now - 100); p1.Visibility = NotificationItem.VisibilitySecret;
            var p2 = N.Item("a", "Bank", "code 5678", time: Now); p2.Visibility = NotificationItem.VisibilitySecret;
            hub.Ingest(N.Post(p1), Now);
            Assert.AreEqual("", hub.History.Items[0].Text);
            Assert.IsTrue(hub.History.Items[0].Hidden);
            hub.Toasts.Tick(0.016f);
            Assert.IsTrue(hub.Toasts.Current.Hidden);
            hub.Ingest(N.Post(p2), Now);
            Assert.AreEqual(Now, hub.Toasts.Current.TimeMs, "second private message updated the showing toast");
        }

        [Test]
        public void HideTextSwitch_HidesText_DefaultOff()
        {
            var hub = NewHub();
            Assert.IsFalse(hub.HideText);
            hub.Ingest(N.Post(N.Item("a", "Anna", "Hi", time: Now)), Now);
            Assert.AreEqual("Hi", hub.History.Items[0].Text);
            hub.HideText = true;
            hub.Ingest(N.Post(N.Item("b", "Anna", "Hi", time: Now)), Now);
            Assert.AreEqual("", hub.History.Items[0].Text);
            Assert.IsTrue(hub.History.Items[0].Hidden);
        }

        [Test]
        public void PrivateVisibilityNotification_ShowsTextThroughTheHub()
        {
            var hub = NewHub();
            var item = N.Item("a", "Bob", "Lunch?", time: Now); item.Visibility = NotificationItem.VisibilityPrivate;
            hub.Ingest(N.Post(item), Now);
            Assert.AreEqual("Lunch?", hub.History.Items[0].Text);
        }

        [Test]
        public void SeedAndOldNotifications_AreHistoryOnly()
        {
            var hub = NewHub();
            hub.Ingest(N.Seed(N.Item("a", time: Now)), Now);
            hub.Ingest(N.Post(N.Item("b", time: Now - NotificationHub.MaxToastAgeMs - 1)), Now);
            Assert.AreEqual(2, hub.History.Count);
            Assert.AreEqual(0, hub.Toasts.PendingCount);
        }

        [Test]
        public void WhenOff_HistoryStillFillsButNoToasts()
        {
            var hub = NewHub();
            hub.ToastsEnabled = false;
            hub.Ingest(N.Post(N.Item("a", time: Now)), Now);
            Assert.AreEqual(1, hub.History.Count);
            Assert.AreEqual(0, hub.Toasts.PendingCount);
        }

        [Test]
        public void HistoryLimit_Is50ThroughTheHub()
        {
            var hub = NewHub();
            for (int i = 0; i < 70; i++) hub.Ingest(N.Post(N.Item("k" + i, time: Now)), Now);
            Assert.AreEqual(50, hub.History.Count);
        }
    }
}
