using DiyVr.Notifications;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class NotificationHistoryTests
    {
        [Test]
        public void NewestFirst()
        {
            var h = new NotificationHistory();
            h.AddOrUpdate(N.Item("a"));
            h.AddOrUpdate(N.Item("b"));
            Assert.AreEqual("b", h.Items[0].Key);
            Assert.AreEqual("a", h.Items[1].Key);
        }

        [Test]
        public void SameKey_UpdatesAndMovesToTop()
        {
            var h = new NotificationHistory();
            h.AddOrUpdate(N.Item("a", text: "one"));
            h.AddOrUpdate(N.Item("b"));
            bool replaced = h.AddOrUpdate(N.Item("a", text: "two"));
            Assert.IsTrue(replaced);
            Assert.AreEqual(2, h.Count);
            Assert.AreEqual("a", h.Items[0].Key);
            Assert.AreEqual("two", h.Items[0].Text);
        }

        [Test]
        public void RemoveByKey()
        {
            var h = new NotificationHistory();
            h.AddOrUpdate(N.Item("a"));
            Assert.IsTrue(h.Remove("a"));
            Assert.IsFalse(h.Remove("a"));
            Assert.AreEqual(0, h.Count);
        }

        [Test]
        public void KeepsOnlyTheLast50()
        {
            var h = new NotificationHistory();
            for (int i = 0; i < 80; i++) h.AddOrUpdate(N.Item("k" + i));
            Assert.AreEqual(NotificationHistory.Capacity, h.Count);
            Assert.AreEqual("k79", h.Items[0].Key);
            Assert.AreEqual("k30", h.Items[49].Key);
            Assert.IsNull(h.Find("k29"));
        }

        [Test]
        public void ChangedFiresOncePerRealChange()
        {
            var h = new NotificationHistory();
            int count = 0;
            h.Changed += () => count++;
            h.AddOrUpdate(N.Item("a"));
            h.AddOrUpdate(N.Item("a"));
            h.Remove("a");
            h.Remove("a");      // nothing to remove: no event
            h.Clear();          // already empty: no event
            Assert.AreEqual(3, count);
        }
    }
}
