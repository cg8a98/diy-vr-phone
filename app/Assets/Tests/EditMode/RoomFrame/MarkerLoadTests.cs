using DiyVr.Room;
using NUnit.Framework;

namespace DiyVr.Tests
{
    /// <summary>1.26: markers were added while the AR session was still starting, and one refusal was final.</summary>
    public class MarkerLoadTests
    {
        [Test]
        public void NothingIsAdded_BeforeTheSessionTracks()
        {
            var load = new MarkerLoad(2);
            Assert.IsFalse(load.ShouldStart(0, 100f, false));
            Assert.IsTrue(load.ShouldStart(0, 100f, true));
            load.Started(0);
            Assert.IsFalse(load.ShouldStart(0, 100f, true), "not twice");
            load.Succeeded(0);
            Assert.IsFalse(load.AllAdded);
            load.Started(1);
            load.Succeeded(1);
            Assert.IsTrue(load.AllAdded);
        }

        [Test]
        public void ARefusal_IsTriedAgainAfterAPause_AndOnlyTheLastOneFails()
        {
            var load = new MarkerLoad(1);
            float now = 0f;
            for (int attempt = 1; attempt <= MarkerLoad.MaxAttempts; attempt++)
            {
                Assert.IsTrue(load.ShouldStart(0, now, true), "attempt " + attempt);
                load.Started(0);
                Assert.AreEqual(attempt == MarkerLoad.MaxAttempts, load.Rejected(0, now));
                Assert.IsFalse(load.ShouldStart(0, now + MarkerLoad.RetryDelaySeconds * 0.5f, true), "pause first");
                now += MarkerLoad.RetryDelaySeconds;
            }
        }
    }
}
