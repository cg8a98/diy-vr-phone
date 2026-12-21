using DiyVr.Notifications;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class ToastQueueTests
    {
        private static void Run(ToastQueue q, float seconds)
        {
            for (float t = 0; t < seconds; t += 0.05f) q.Tick(0.05f);
        }

        [Test]
        public void FirstToastStartsOnNextTick()
        {
            var q = new ToastQueue();
            q.Enqueue(N.Item("a"));
            Assert.IsNull(q.Current);
            q.Tick(0.016f);
            Assert.AreEqual("a", q.Current.Key);
        }

        [Test]
        public void ShowsAboutFiveSecondsThenTheNext()
        {
            var q = new ToastQueue();
            q.Enqueue(N.Item("a"));
            q.Enqueue(N.Item("b"));
            q.Tick(0.016f);
            Run(q, 4.5f);
            Assert.AreEqual("a", q.Current.Key);
            Run(q, 0.6f);
            Assert.IsNull(q.Current, "short gap between toasts");
            Run(q, 0.5f);
            Assert.AreEqual("b", q.Current.Key);
            Run(q, 5.5f);
            Assert.IsTrue(q.IsIdle);
        }

        [Test]
        public void SeveralQueueInOrder()
        {
            var q = new ToastQueue();
            for (int i = 0; i < 3; i++) q.Enqueue(N.Item("k" + i));
            var seen = new System.Collections.Generic.List<string>();
            for (float t = 0; t < 30f; t += 0.05f)
            {
                q.Tick(0.05f);
                if (q.Current != null && (seen.Count == 0 || seen[seen.Count - 1] != q.Current.Key)) seen.Add(q.Current.Key);
            }
            CollectionAssert.AreEqual(new[] { "k0", "k1", "k2" }, seen);
        }

        [Test]
        public void UpdateOfWaitingToastReplacesItInPlace()
        {
            var q = new ToastQueue();
            q.Enqueue(N.Item("a"));
            q.Enqueue(N.Item("b", text: "old"));
            q.Enqueue(N.Item("b", text: "new"));
            Assert.AreEqual(2, q.PendingCount);
            q.Tick(0.016f);
            Run(q, 6f);
            Assert.AreEqual("new", q.Current.Text);
        }

        [Test]
        public void UpdateOfShowingToastRefreshesItAndBumpsVersion()
        {
            var q = new ToastQueue();
            q.Enqueue(N.Item("a", text: "one"));
            q.Tick(0.016f);
            Run(q, 4f);
            int v = q.Version;
            q.Enqueue(N.Item("a", text: "two"));
            Assert.AreEqual("two", q.Current.Text);
            Assert.Greater(q.Version, v);
            Run(q, 4f);
            Assert.IsNotNull(q.Current, "got a fresh five seconds");
        }

        [Test]
        public void RemoveDropsWaitingAndEndsShowing()
        {
            var q = new ToastQueue();
            q.Enqueue(N.Item("a"));
            q.Enqueue(N.Item("b"));
            q.Tick(0.016f);
            q.Remove("b");
            Assert.AreEqual(0, q.PendingCount);
            q.Remove("a");
            Assert.IsNull(q.Current);
            Assert.IsTrue(q.IsIdle);
        }

        [Test]
        public void TooManyWaiting_DropsTheOldest()
        {
            var q = new ToastQueue();
            for (int i = 0; i < 20; i++) q.Enqueue(N.Item("k" + i));
            Assert.AreEqual(ToastQueue.MaxPending, q.PendingCount);
            q.Tick(0.016f);
            Assert.AreEqual("k14", q.Current.Key);
        }
    }
}
