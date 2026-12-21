using DiyVr.Notifications;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class NotificationFilterTests
    {
        [Test]
        public void NormalNotification_IsShown()
        {
            Assert.IsTrue(NotificationFilter.ShouldShow(N.Item("k"), "com.diyvr"));
        }

        [Test]
        public void Ongoing_ForegroundService_GroupSummary_AreSkipped()
        {
            var a = N.Item("a"); a.Flags = NotificationItem.FlagOngoingEvent;
            var b = N.Item("b"); b.Flags = NotificationItem.FlagForegroundService;
            var c = N.Item("c"); c.Flags = NotificationItem.FlagGroupSummary;
            Assert.IsFalse(NotificationFilter.ShouldShow(a, "x"));
            Assert.IsFalse(NotificationFilter.ShouldShow(b, "x"));
            Assert.IsFalse(NotificationFilter.ShouldShow(c, "x"));
        }

        [Test]
        public void OwnNotifications_AreSkipped()
        {
            Assert.IsFalse(NotificationFilter.ShouldShow(N.Item("k", pkg: "com.diyvr"), "com.diyvr"));
        }

        [Test]
        public void MissingKeyOrNull_IsSkipped()
        {
            Assert.IsFalse(NotificationFilter.ShouldShow(null, "x"));
            Assert.IsFalse(NotificationFilter.ShouldShow(N.Item(""), "x"));
        }

        [Test]
        public void Secret_ShowsOnlyTheAppName()
        {
            foreach (int vis in new[] { NotificationItem.VisibilitySecret })
            {
                var item = N.Item("k", "Bank", "Your code is 1234");
                item.Visibility = vis;
                var safe = NotificationFilter.ApplyPrivacy(item);
                Assert.AreEqual("", safe.Title);
                Assert.AreEqual("", safe.Text);
                Assert.IsTrue(safe.Hidden);
                Assert.AreEqual("Chat", safe.AppName);
                Assert.AreEqual("Your code is 1234", item.Text, "the input must not be changed");
            }
        }

        [Test]
        public void PrivateAndNoVisibilitySet_ShowTheirText()
        {
            // Android's default visibility is PRIVATE (0), so an app that sets nothing must still show its text.
            var plain = new NotificationItem { Key = "k", Package = "p", AppName = "Mail", Title = "Bob", Text = "Lunch?" };
            plain.Visibility = 0;
            var safe = NotificationFilter.ApplyPrivacy(plain);
            Assert.AreEqual("Lunch?", safe.Text);
            Assert.IsFalse(safe.Hidden);
            plain.Visibility = NotificationItem.VisibilityPublic;
            Assert.AreEqual("Lunch?", NotificationFilter.ApplyPrivacy(plain).Text);
        }

        [Test]
        public void HideAllText_HidesEvenPublic_AndDoesNotChangeTheInput()
        {
            var item = N.Item("k", "Anna", "Hi");
            var safe = NotificationFilter.ApplyPrivacy(item, true);
            Assert.IsTrue(safe.Hidden);
            Assert.AreEqual("", safe.Text);
            Assert.AreEqual("Hi", item.Text);
        }

        [Test]
        public void Public_KeepsText()
        {
            var safe = NotificationFilter.ApplyPrivacy(N.Item("k", "Anna", "Hi"));
            Assert.AreEqual("Hi", safe.Text);
            Assert.IsFalse(safe.Hidden);
        }
    }
}
