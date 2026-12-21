using DiyVr.Hands;
using NUnit.Framework;

namespace DiyVr.Tests.Thermal
{
    public class HandRateLimiterTests
    {
        [Test]
        public void NoLimit_AlwaysReady()
        {
            var l = new HandRateLimiter();
            l.Started(0);
            Assert.IsTrue(l.IsReady(0.001));
        }

        [Test]
        public void Limit_BlocksUntilTheIntervalPassed()
        {
            var l = new HandRateLimiter { MaxRate = 10f };
            Assert.IsTrue(l.IsReady(5.0));
            l.Started(5.0);
            Assert.IsFalse(l.IsReady(5.05));
            Assert.IsTrue(l.IsReady(5.1));
        }

        [Test]
        public void RateOverTime_IsAboutTheLimit_AtSixtyHertzFrames()
        {
            var l = new HandRateLimiter { MaxRate = 15f };
            int started = 0;
            for (int f = 0; f < 600; f++) // 10 s at 60 fps
            {
                double t = f / 60.0;
                if (l.IsReady(t)) { l.Started(t); started++; }
            }
            Assert.That(started, Is.InRange(140, 155));
        }

        [Test]
        public void ReadyCheckWithoutStarted_DoesNotConsumeASlot()
        {
            var l = new HandRateLimiter { MaxRate = 10f };
            l.Started(1.0);
            Assert.IsTrue(l.IsReady(1.2));
            Assert.IsTrue(l.IsReady(1.25));
        }

        [Test]
        public void Reset_AllowsAnImmediateStart()
        {
            var l = new HandRateLimiter { MaxRate = 1f };
            l.Started(10);
            l.Reset();
            Assert.IsTrue(l.IsReady(10.01));
        }
    }
}
