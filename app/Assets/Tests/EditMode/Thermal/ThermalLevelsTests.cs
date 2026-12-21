using DiyVr.Thermal;
using NUnit.Framework;

namespace DiyVr.Tests.Thermal
{
    public class ThermalLevelsTests
    {
        [TestCase(0, 30)]
        [TestCase(1, 20)]
        [TestCase(2, 15)]
        [TestCase(3, 10)]
        [TestCase(4, 10)]
        public void HandRate_PerLevel(int level, int rate)
        {
            Assert.AreEqual(rate, ThermalLevels.HandRate(level));
        }

        [TestCase(0, 1.0f)]
        [TestCase(1, 1.0f)]
        [TestCase(2, 0.85f)]
        [TestCase(3, 0.7f)]
        [TestCase(4, 0.7f)]
        public void Resolution_PerLevel(int level, float scale)
        {
            Assert.AreEqual(scale, ThermalLevels.ResolutionScale(level), 0.0001f);
        }

        [Test]
        public void FrameCap_OnlyAtTheLastLevel()
        {
            for (int l = 0; l < 4; l++) Assert.AreEqual(0, ThermalLevels.FrameCap(l));
            Assert.AreEqual(60, ThermalLevels.FrameCap(4));
        }

        [Test]
        public void HandsComeFirst_ResolutionAfter_FramesLast()
        {
            Assert.Less(ThermalLevels.HandRate(1), ThermalLevels.HandRate(0));
            Assert.AreEqual(1.0f, ThermalLevels.ResolutionScale(1));
            Assert.AreEqual(0, ThermalLevels.FrameCap(3));
        }

        [Test]
        public void OutOfRangeLevels_AreClamped()
        {
            Assert.AreEqual(30, ThermalLevels.HandRate(-5));
            Assert.AreEqual(10, ThermalLevels.HandRate(99));
        }

        [Test]
        public void HandLimiterRate_ZeroMeansNoLimit()
        {
            Assert.AreEqual(0f, ThermalLevels.HandLimiterRate(0));
            Assert.AreEqual(20f, ThermalLevels.HandLimiterRate(1));
        }

        [Test]
        public void Describe_MatchesTheOverlayExample()
        {
            Assert.AreEqual("Heat: step 2, hands 15/s, picture 85%", ThermalLevels.Describe(2));
            StringAssert.Contains("fps cap 60", ThermalLevels.Describe(4));
        }
    }
}
