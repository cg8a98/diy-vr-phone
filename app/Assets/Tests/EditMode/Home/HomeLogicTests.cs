using DiyVr.Home;
using NUnit.Framework;

namespace DiyVr.Tests.Home
{
    public class HomeMenuLogicTests
    {
        [Test]
        public void StartToggles_OpenThenClosed()
        {
            var l = new HomeMenuLogic();
            Assert.IsFalse(l.IsOpen);
            Assert.IsTrue(l.Toggle());
            Assert.IsTrue(l.IsOpen);
            Assert.IsFalse(l.Toggle());
            Assert.IsFalse(l.IsOpen);
            Assert.AreEqual(1, l.OpenCount);
        }

        [Test]
        public void B_ClosesAnOpenMenu_AndIsNotUsedWhenClosed()
        {
            var l = new HomeMenuLogic();
            Assert.IsFalse(l.Back(), "closed: B belongs to whoever else wants it");
            l.Open();
            Assert.IsTrue(l.Back());
            Assert.IsFalse(l.IsOpen);
        }

        [Test]
        public void OpenTwice_CountsOnce()
        {
            var l = new HomeMenuLogic();
            Assert.IsTrue(l.Open());
            Assert.IsFalse(l.Open());
            Assert.AreEqual(1, l.OpenCount);
            l.Close();
            l.Open();
            Assert.AreEqual(2, l.OpenCount);
        }
    }

    public class PinchHoldOpenTests
    {
        private static bool Run(PinchHoldOpen h, float seconds, bool pinching, bool interactive)
        {
            bool fired = false;
            for (float t = 0f; t < seconds; t += 0.1f) fired |= h.Update(pinching, interactive, 0.1f);
            return fired;
        }

        [Test]
        public void HoldingAboutASecondOnNothing_Fires_Once()
        {
            var h = new PinchHoldOpen();
            Assert.IsFalse(Run(h, 0.8f, true, false));
            Assert.IsTrue(Run(h, 0.4f, true, false));
            Assert.IsFalse(Run(h, 3f, true, false), "keeps holding: no second open");
        }

        [Test]
        public void ReleasingResetsTheCount_AndRearms()
        {
            var h = new PinchHoldOpen();
            Run(h, 0.8f, true, false);
            h.Update(false, false, 0.1f);
            Assert.IsFalse(Run(h, 0.8f, true, false), "count restarted");
            Assert.IsTrue(Run(h, 0.4f, true, false));
            h.Update(false, false, 0.1f);
            Assert.IsTrue(Run(h, 1.2f, true, false), "fires again after a release");
        }

        [Test]
        public void LookingAtSomethingInteractive_NeverOpens_AndRestartsTheCount()
        {
            var h = new PinchHoldOpen();
            Assert.IsFalse(Run(h, 5f, true, true));
            Run(h, 0.8f, true, false);
            Run(h, 0.1f, true, true);
            Assert.AreEqual(0f, h.Held);
            Assert.IsFalse(Run(h, 0.8f, true, false));
        }
    }
}
