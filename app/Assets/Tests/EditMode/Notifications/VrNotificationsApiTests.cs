using DiyVr.Notifications;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class VrNotificationsApiTests
    {
        private bool _before;

        [SetUp]
        public void SetUp()
        {
            _before = VrNotifications.Enabled;
            VrNotifications.Hub.History.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            VrNotifications.SetEnabled(_before);
            VrNotifications.Hub.History.Clear();
            VrNotifications.Hub.Toasts.Clear();
        }

        [Test]
        public void Toggle_FlipsAndSecondToggleFlipsBack()
        {
            VrNotifications.SetEnabled(true);
            Assert.IsFalse(VrNotifications.Toggle());
            Assert.IsFalse(VrNotifications.Enabled);
            Assert.IsTrue(VrNotifications.Toggle());
        }

        [Test]
        public void Toggle_Off_ClearsToastsButNotHistory()
        {
            VrNotifications.SetEnabled(true);
            VrNotifications.Hub.Ingest(N.Post(N.Item("a", time: 1000)), 1000);
            VrNotifications.Toggle();
            Assert.AreEqual(0, VrNotifications.Hub.Toasts.PendingCount);
            Assert.AreEqual(1, VrNotifications.History.Count);
        }

        [Test]
        public void Changed_FiresForHistoryChanges_AndCanBeUnsubscribed()
        {
            int count = 0;
            System.Action handler = () => count++;
            VrNotifications.Changed += handler;
            VrNotifications.Hub.Ingest(N.Post(N.Item("a", time: 1000)), 1000);
            VrNotifications.Hub.Ingest(N.Remove("a"), 1000);
            VrNotifications.Changed -= handler;
            VrNotifications.Hub.Ingest(N.Post(N.Item("b", time: 1000)), 1000);
            Assert.AreEqual(2, count);
        }

        [Test]
        public void NotOnThePhone_IsNotAvailable_AndStatusSaysWhy()
        {
            Assert.IsFalse(VrNotifications.IsAvailable);
            StringAssert.Contains("only on the phone", VrNotifications.Status);
            StringAssert.Contains("phone", VrNotifications.RequestAccess());
        }

        [Test]
        public void Status_SaysWhatIsMissing()
        {
            string noListener = VrNotifications.BuildStatus(true, true, false, false, false, DndState.NoAccess);
            StringAssert.Contains("notification access", noListener);
            StringAssert.Contains("Allow restricted settings", noListener);

            string noDnd = VrNotifications.BuildStatus(true, true, true, true, false, DndState.NoAccess);
            StringAssert.Contains("Do Not Disturb access missing", noDnd);

            string fine = VrNotifications.BuildStatus(true, true, true, true, true, DndState.Engaged);
            Assert.AreEqual("Notifications: on", fine);

            Assert.AreEqual("Notifications: off", VrNotifications.BuildStatus(true, false, true, true, true, DndState.Idle));
            StringAssert.Contains("already on", VrNotifications.BuildStatus(true, true, true, true, true, DndState.UserHadDnd));
        }

        [Test]
        public void ShortStatus_SaysTheStateInAFewWords()
        {
            Assert.AreEqual("Phone only", VrNotifications.ShortStatus);
            Assert.AreEqual("Off", VrNotifications.BuildShortStatus(true, false, true, true, true, DndState.Idle));
            Assert.AreEqual("Needs access", VrNotifications.BuildShortStatus(true, true, false, false, false, DndState.NoAccess));
            Assert.AreEqual("On, connecting", VrNotifications.BuildShortStatus(true, true, true, false, true, DndState.Engaged));
            Assert.AreEqual("On, banners show", VrNotifications.BuildShortStatus(true, true, true, true, false, DndState.NoAccess));
            Assert.AreEqual("On", VrNotifications.BuildShortStatus(true, true, true, true, true, DndState.Engaged));
        }

        [Test]
        public void TileSelect_AsksForMissingAccess_OtherwiseToggles()
        {
            var ask = VrNotifications.SelectAction.RequestAccess;
            var toggle = VrNotifications.SelectAction.Toggle;
            Assert.AreEqual(ask, VrNotifications.DecideSelect(true, false, false, false));
            Assert.AreEqual(ask, VrNotifications.DecideSelect(false, false, true, true));
            Assert.AreEqual(ask, VrNotifications.DecideSelect(true, true, false, false));
            Assert.AreEqual(toggle, VrNotifications.DecideSelect(true, true, false, true), "Do Not Disturb access is asked only once");
            Assert.AreEqual(toggle, VrNotifications.DecideSelect(true, true, true, false));
            Assert.AreEqual(toggle, VrNotifications.DecideSelect(false, true, false, false), "switching on comes first");
        }

        [Test]
        public void HideText_DefaultOffAndToggles()
        {
            bool before = VrNotifications.HideText;
            try
            {
                VrNotifications.SetHideText(false);
                Assert.IsTrue(VrNotifications.ToggleHideText());
                VrNotifications.Hub.Ingest(N.Seed(N.Item("a", "A", "secret text", time: 1)), 1000);
                Assert.AreEqual("", VrNotifications.History[0].Text);
                Assert.IsFalse(VrNotifications.ToggleHideText());
            }
            finally { VrNotifications.SetHideText(before); }
        }

        [Test]
        public void History_IsReadOnlyNewestFirst()
        {
            VrNotifications.Hub.Ingest(N.Seed(N.Item("a", time: 1)), 1000);
            VrNotifications.Hub.Ingest(N.Seed(N.Item("b", time: 2)), 1000);
            Assert.AreEqual("b", VrNotifications.History[0].Key);
        }
    }
}
