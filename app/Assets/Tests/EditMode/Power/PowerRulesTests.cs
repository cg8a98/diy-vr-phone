using DiyVr.Power;
using DiyVr.Room;
using DiyVr.Thermal;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.Power
{
    public class PowerRulesTests
    {
        private static StillnessDetector Idle()
        {
            return new StillnessDetector(EcoRules.IdleSeconds, EcoRules.IdleMetres, EcoRules.IdleDegrees);
        }

        [Test]
        public void Idle_AfterAMinuteStill_AndAnyMovementWakesAtOnce()
        {
            var d = Idle();
            for (int i = 0; i <= 59; i++) Assert.IsFalse(d.Update(i, Vector3.zero, Quaternion.identity, true, false));
            Assert.IsTrue(d.Update(60, new Vector3(0.002f, 0f, 0f), Quaternion.Euler(0f, 0.2f, 0f), true, false));
            Assert.IsFalse(d.Update(60.02, Vector3.zero, Quaternion.Euler(0f, 2f, 0f), true, false));
        }

        [Test]
        public void Idle_Never_WhileAWornHeadMovesSlowly_OrInput_OrLostTracking()
        {
            var drift = Idle();
            var input = Idle();
            var lost = Idle();
            for (int i = 0; i < 300; i++)
            {
                // 2 degrees of slow sway.
                Assert.IsFalse(drift.Update(i, Vector3.zero, Quaternion.Euler(Mathf.Sin(i * 0.2f) * 2f, 0f, 0f), true, false));
                Assert.IsFalse(input.Update(i, Vector3.zero, Quaternion.identity, true, i % 30 == 0));
                Assert.IsFalse(lost.Update(i, Vector3.zero, Quaternion.identity, false, false));
            }
        }

        [Test]
        public void Idle_StartsOverAfterTheAppWasAway()
        {
            var d = Idle();
            d.Update(0, Vector3.zero, Quaternion.identity, true, false);
            Assert.IsFalse(d.Update(500, Vector3.zero, Quaternion.identity, true, false));
        }

        [Test]
        public void HalfRate_OnlyAtTheLastStepWithASevereForecast_AndNotWhileBusy()
        {
            var h = new HalfRateLogic();
            for (int t = 0; t < 100; t += 2) Assert.IsFalse(h.Update(t, 3, true, true, false));
            for (int t = 100; t < 200; t += 2) Assert.IsFalse(h.Update(t, 4, false, true, false));
            for (int t = 200; t < 220; t += 2) Assert.IsFalse(h.Update(t, 4, true, true, false));
            Assert.IsTrue(h.Update(220, 4, true, true, false));
            Assert.IsTrue(h.Update(222, 4, false, true, false), "still hot: stays");
            Assert.IsTrue(h.Update(224, 4, false, false, false));
            Assert.IsTrue(h.Update(283, 4, false, false, false));
            Assert.IsFalse(h.Update(284, 4, false, false, false));
            for (int t = 300; t < 340; t += 2) Assert.IsFalse(h.Update(t, 4, true, true, true));
        }

        [Test]
        public void Governor_HalfRate_ShowsInStatus_AndLiftsForAFilm()
        {
            ThermalGovernor.ResetForTests();
            try
            {
                for (int t = 0; t <= 80; t += 2) ThermalGovernor.Step(t, new ThermalInput(3, 1.1f, float.NaN));
                Assert.IsTrue(ThermalGovernor.HalfRate);
                StringAssert.Contains("30 fps", ThermalGovernor.Status);
                Assert.AreEqual(ThermalGovernor.HalfRateShortStatus, ThermalGovernor.ShortStatus);
                BusyRegistry.Set("pcvr", true);
                Assert.IsFalse(ThermalGovernor.HalfRate);
            }
            finally { ThermalGovernor.ResetForTests(); }
        }

        [Test]
        public void FrameCap_HalfRateGoesOnAndComesOff()
        {
            int before = Application.targetFrameRate;
            ThermalLevelApplier.ForgetSavedFrameCap();
            try
            {
                Application.targetFrameRate = 120;
                ThermalLevelApplier.ApplyFrameCap(4, true);
                Assert.AreEqual(30, Application.targetFrameRate);
                ThermalLevelApplier.ApplyFrameCap(4, false);
                Assert.AreEqual(60, Application.targetFrameRate);
                ThermalLevelApplier.ApplyFrameCap(0);
                Assert.AreEqual(120, Application.targetFrameRate);
            }
            finally
            {
                Application.targetFrameRate = before;
                ThermalLevelApplier.ForgetSavedFrameCap();
            }
        }

        [Test]
        public void Eco_PlanesStopOnlyWhenNothingNeedsThem()
        {
            Assert.IsTrue(EcoRules.PlanesNeeded(false, 1000, false, false, false, false));
            Assert.IsTrue(EcoRules.PlanesNeeded(true, 10, false, false, false, false));
            Assert.IsFalse(EcoRules.PlanesNeeded(true, 1000, false, false, false, false));
            Assert.IsTrue(EcoRules.PlanesNeeded(true, 1000, true, false, false, false));
            Assert.IsTrue(EcoRules.PlanesNeeded(true, 1000, false, true, false, false));
            Assert.IsTrue(EcoRules.PlanesNeeded(true, 1000, false, false, true, false));
            Assert.IsTrue(EcoRules.PlanesNeeded(true, 1000, false, false, false, true));
        }

        [Test]
        public void Eco_DepthSlowsOnlyWhenNothingIsNear()
        {
            Assert.AreEqual(0.4f, DepthController.Interval(EcoRules.StillDepthInterval, false, 0));
            Assert.AreEqual(DepthController.SampleInterval, DepthController.Interval(EcoRules.StillDepthInterval, true, 0));
            Assert.AreEqual(DepthController.SampleInterval, DepthController.Interval(EcoRules.StillDepthInterval, false, 1));
            Assert.AreEqual(DepthController.SampleInterval, DepthController.Interval(0f, false, 0));
        }

        [Test]
        public void Eco_Limits_TakeTheStricterValue()
        {
            Assert.AreEqual(15f, PowerLimits.CombineRate(0f, 15f));
            Assert.AreEqual(10f, PowerLimits.CombineRate(10f, 15f));
            Assert.AreEqual(20f, PowerLimits.CombineRate(20f, 0f));
        }

        [Test]
        public void Stats_HistoryMergesAndEstimates()
        {
            var s = new SessionStats();
            for (int i = 0; i < 400; i++) s.Add(i * 60.0, i == 5 ? 4 : 1, 1f - i * 0.002f, false, i == 9 ? 41.5f : 30f);
            Assert.LessOrEqual(s.Count, SessionStats.Capacity);
            Assert.AreEqual(4, s.Step(1), "the hot minute survives merging");
            Assert.AreEqual(41.5f, s.MaxTemperature);
            Assert.AreEqual(399, s.Minutes);
            Assert.AreEqual(1f, s.StartBattery);
            Assert.That(s.MinutesLeft, Is.InRange(99, 103));
            s.Refresh(400 * 60.0, 0.2f, true, float.NaN);
            Assert.AreEqual(-1, s.MinutesLeft);
        }

        [Test]
        public void ReportPanel_BuildsAndRefreshes()
        {
            var panel = new SessionReportPanel(() => { });
            try
            {
                var s = new SessionStats();
                s.Add(0, 2, 0.9f, false, 35f);
                panel.Refresh(s, true);
                Assert.Greater(panel.Panel.Height, SessionReportPanel.BarHeight);
            }
            finally { panel.Dispose(); }
        }

        [Test]
        public void IdleDimmer_ShowsAndHides()
        {
            var head = new GameObject("head");
            var dimmer = new IdleDimmer();
            try
            {
                dimmer.Set(true, head.transform);
                Assert.IsTrue(dimmer.Shown);
                dimmer.Set(false, head.transform);
                Assert.IsFalse(dimmer.Shown);
            }
            finally
            {
                dimmer.Dispose();
                Object.DestroyImmediate(head);
            }
        }
    }
}
