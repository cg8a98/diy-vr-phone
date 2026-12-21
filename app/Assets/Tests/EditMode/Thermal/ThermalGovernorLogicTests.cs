using DiyVr.Thermal;
using NUnit.Framework;

namespace DiyVr.Tests.Thermal
{
    public class ThermalGovernorLogicTests
    {
        private static ThermalInput In(int status, float headroom = float.NaN, float battery = float.NaN)
        {
            return new ThermalInput(status, headroom, battery);
        }

        // Feeds the same reading every 2 s from t0 until t1 (inclusive); returns the last level.
        private static int Run(ThermalGovernorLogic g, double t0, double t1, ThermalInput input)
        {
            int level = g.Level;
            for (double t = t0; t <= t1; t += 2.0) level = g.Update(t, input);
            return level;
        }

        [Test]
        public void StartsAtZero_AndStaysWhileCool()
        {
            var g = new ThermalGovernorLogic();
            Assert.AreEqual(0, Run(g, 0, 600, In(0, 0.3f)));
        }

        [Test]
        public void Moderate_StepsDownOneLevelEvery15Seconds_ToMaxFour()
        {
            var g = new ThermalGovernorLogic();
            Assert.AreEqual(1, g.Update(0, In(2)));
            Assert.AreEqual(1, g.Update(10, In(2)), "too soon for the next step");
            Assert.AreEqual(2, g.Update(15, In(2)));
            Assert.AreEqual(3, g.Update(30, In(2)));
            Assert.AreEqual(4, g.Update(45, In(2)));
            Assert.AreEqual(4, g.Update(200, In(2)), "never past the last level");
        }

        [Test]
        public void HeadroomOnly_HotStepsDown()
        {
            var g = new ThermalGovernorLogic();
            Assert.AreEqual(1, g.Update(0, In(-1, 0.86f)));
            Assert.AreEqual(2, g.Update(16, In(-1, 0.9f)));
            Assert.IsTrue(g.HasHeadroom);
            Assert.IsFalse(g.HasStatus);
        }

        [Test]
        public void StatusOnly_Works()
        {
            var g = new ThermalGovernorLogic();
            Assert.AreEqual(1, g.Update(0, In(2)));
            Assert.IsTrue(g.HasStatus);
            Assert.IsFalse(g.HasHeadroom);
        }

        [Test]
        public void BatteryOnly_Works()
        {
            var g = new ThermalGovernorLogic();
            Assert.AreEqual(1, g.Update(0, In(-1, float.NaN, 43f)));
        }

        [Test]
        public void NoSensors_StaysAtZero()
        {
            var g = new ThermalGovernorLogic();
            Assert.AreEqual(0, Run(g, 0, 1000, ThermalInput.None));
            Assert.IsFalse(g.HasAnySensor);
        }

        [Test]
        public void NaNHeadroom_IsIgnored_AndLastGoodValueIsKeptForAWhile()
        {
            var g = new ThermalGovernorLogic();
            g.Update(0, In(-1, 0.9f));
            Assert.AreEqual(1, g.Level);
            // NaN readings arrive on the other polls: the hot value still counts, so the next step happens.
            Assert.AreEqual(2, g.Update(16, In(-1, float.NaN)));
            // After 40 s without a fresh value it is forgotten; with nothing else to go on, nothing changes.
            Assert.AreEqual(2, g.Update(100, In(-1, float.NaN)));
            Assert.AreEqual(2, g.Update(500, In(-1, float.NaN)));
        }

        [Test]
        public void SevereJump_StepsEvery5Seconds()
        {
            var g = new ThermalGovernorLogic();
            Assert.AreEqual(1, g.Update(0, In(3)));
            Assert.AreEqual(1, g.Update(3, In(3)));
            Assert.AreEqual(2, g.Update(5, In(3)));
            Assert.AreEqual(3, g.Update(10, In(3)));
            Assert.AreEqual(4, g.Update(15, In(3)));
            Assert.IsTrue(g.Severe);
        }

        [Test]
        public void HeadroomOver1_CountsAsSevere()
        {
            var g = new ThermalGovernorLogic();
            g.Update(0, In(0, 1.05f));
            Assert.AreEqual(2, g.Update(5, In(0, 1.05f)));
        }

        [Test]
        public void CoolDown_StepsUpSlowlyOneAtATime()
        {
            var g = new ThermalGovernorLogic();
            Run(g, 0, 60, In(2)); // level 4
            Assert.AreEqual(4, g.Level);
            Assert.AreEqual(4, Run(g, 62, 120, In(0, 0.3f)), "not cool long enough yet");
            Run(g, 122, 140, In(0, 0.3f));
            Assert.AreEqual(3, g.Level, "one level after about 75 s of cool");
            Run(g, 142, 200, In(0, 0.3f));
            Assert.AreEqual(3, g.Level);
            Run(g, 202, 220, In(0, 0.3f));
            Assert.AreEqual(2, g.Level);
        }

        [Test]
        public void DeadBand_HoldsLevel_AndRestartsTheCoolTimer()
        {
            var g = new ThermalGovernorLogic();
            g.Update(0, In(0, 0.9f)); // level 1
            // Headroom 0.78: neither hot nor cool.
            Assert.AreEqual(1, Run(g, 2, 600, In(0, 0.78f)));
            // Cool for 60 s, then a dead-band reading resets the wait.
            Run(g, 602, 660, In(0, 0.3f));
            g.Update(662, In(0, 0.78f));
            Run(g, 664, 720, In(0, 0.3f));
            Assert.AreEqual(1, g.Level, "the timer started over");
        }

        [Test]
        public void StatusLight_IsCoolEnoughToStepUp_ButModerateIsNot()
        {
            var g = new ThermalGovernorLogic();
            g.Update(0, In(2));
            Run(g, 2, 200, In(1));
            Assert.AreEqual(0, g.Level);
        }

        [Test]
        public void NoFlapping_BorderlineReadingsNeverMoveMoreThanOnePerWindow()
        {
            var g = new ThermalGovernorLogic();
            int changes = 0;
            int last = 0;
            // Headroom wobbling around the hot line every 2 s for 20 minutes.
            for (double t = 0; t <= 1200; t += 2.0)
            {
                float h = ((int)(t / 2) % 2 == 0) ? 0.87f : 0.66f;
                int l = g.Update(t, In(0, h));
                if (l != last) { changes++; last = l; }
            }
            // Cool readings alternate with hot ones, so the cool timer never completes: it only goes down.
            Assert.LessOrEqual(changes, ThermalGovernorLogic.MaxLevel);
            Assert.AreEqual(ThermalGovernorLogic.MaxLevel, g.Level);
        }

        [Test]
        public void FailedStepUp_DoublesTheWaitBeforeTheNextOne()
        {
            var g = new ThermalGovernorLogic();
            g.Update(0, In(2));                 // level 1
            Run(g, 2, 80, In(0, 0.3f));         // steps up to 0 at about 77 s
            Assert.AreEqual(0, g.Level);
            g.Update(100, In(2));               // too hot again soon after: level 1, step up was too early
            Assert.AreEqual(1, g.Level);
            Assert.AreEqual(150.0, g.StepUpHoldSeconds, 0.001);
            Run(g, 102, 240, In(0, 0.3f));
            Assert.AreEqual(1, g.Level, "needs 150 s now");
            Run(g, 242, 270, In(0, 0.3f));
            Assert.AreEqual(0, g.Level);
        }

        [Test]
        public void Reset_GoesBackToZero()
        {
            var g = new ThermalGovernorLogic();
            Run(g, 0, 60, In(3));
            g.Reset();
            Assert.AreEqual(0, g.Level);
            Assert.IsFalse(g.HasAnySensor);
        }

        [Test]
        public void OutOfRangeStatus_IsTreatedAsMissing()
        {
            var g = new ThermalGovernorLogic();
            Assert.AreEqual(0, Run(g, 0, 100, In(99)));
            Assert.IsFalse(g.HasStatus);
        }
    }
}
