using System.IO;
using DiyVr.Diagnostics;
using DiyVr.Stereo;
using DiyVr.Thermal;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.Thermal
{
    public class ThermalGovernorTests
    {
        [SetUp]
        public void Setup()
        {
            ThermalGovernor.ResetForTests();
        }

        [TearDown]
        public void Teardown()
        {
            ThermalGovernor.ResetForTests();
            ThermalLevelApplier.ForgetSavedFrameCap();
            OverlayExtraLines.Provider = null;
        }

        [Test]
        public void ShortStatus_FollowsTheSwitchAndTheStep()
        {
            Assert.AreEqual("On, no sensor", ThermalGovernor.ShortStatus, "nothing read yet");
            ThermalGovernor.Step(0, new ThermalInput(2, 0.9f, float.NaN));
            Assert.AreEqual("On, step 1 of 4", ThermalGovernor.ShortStatus);
            ThermalGovernor.Toggle();
            Assert.AreEqual("Off", ThermalGovernor.ShortStatus);
            ThermalGovernor.Toggle();
            Assert.AreEqual("On", ThermalGovernor.ShortStatus);
            ThermalGovernor.ResetForTests();
            ThermalGovernor.Step(0, ThermalInput.None);
            Assert.AreEqual("On, no sensor", ThermalGovernor.ShortStatus);
        }

        [Test]
        public void NoSensors_StatusSaysSo_AndLevelStaysZero()
        {
            ThermalGovernor.Step(0, ThermalInput.None);
            ThermalGovernor.Step(100, ThermalInput.None);
            Assert.AreEqual(0, ThermalGovernor.Level);
            StringAssert.Contains("no sensor", ThermalGovernor.Status);
        }

        [Test]
        public void HotPhone_StepsDown_RaisesChanged_AndWritesStatus()
        {
            int raised = 0;
            ThermalGovernor.Changed += () => raised++;
            ThermalGovernor.Step(0, new ThermalInput(2, 0.9f, float.NaN));
            Assert.AreEqual(1, ThermalGovernor.Level);
            Assert.AreEqual(1, raised);
            StringAssert.StartsWith("Heat: step 1, hands 20/s, picture 100%", ThermalGovernor.Status);
            StringAssert.Contains("0.90", ThermalGovernor.HeadroomText);
            StringAssert.Contains("hr 0.90", ThermalGovernor.OverlayLine);
            Assert.IsFalse(ThermalGovernor.Capabilities.ShouldReduceLoad);
            ThermalGovernor.Step(16, new ThermalInput(2, 0.9f, float.NaN));
            Assert.IsTrue(ThermalGovernor.Capabilities.ShouldReduceLoad);
            Assert.AreEqual(15, ThermalGovernor.Capabilities.HandRate);
        }

        [Test]
        public void Toggle_Off_ReportsLevelZero_AndOnAgainStartsFresh()
        {
            ThermalGovernor.Step(0, new ThermalInput(3, 1.1f, float.NaN));
            Assert.Greater(ThermalGovernor.Level, 0);
            ThermalGovernor.Toggle();
            Assert.IsFalse(ThermalGovernor.IsOn);
            Assert.AreEqual(0, ThermalGovernor.Level);
            Assert.AreEqual("Heat: off", ThermalGovernor.Status);
            Assert.IsFalse(ThermalGovernor.Capabilities.ShouldReduceLoad);
            ThermalGovernor.Toggle();
            Assert.AreEqual(0, ThermalGovernor.Level);
        }

        [Test]
        public void Simulation_FeedsHotInput_ThenStops()
        {
            ThermalGovernor.SimulateHeat(2, 0.95f, 30f);
            Assert.IsTrue(ThermalGovernor.IsSimulating);
            ThermalInput input;
            Assert.IsTrue(ThermalGovernor.TryGetSimulatedInput(Time.unscaledTimeAsDouble, out input));
            Assert.AreEqual(2, input.Status);
            ThermalGovernor.StopSimulation();
            Assert.IsFalse(ThermalGovernor.IsSimulating);
        }

        [Test]
        public void OverlayHook_ShowsTheLine()
        {
            Assert.AreEqual(string.Empty, OverlayExtraLines.Line());
            OverlayExtraLines.Provider = () => ThermalGovernor.OverlayLine;
            ThermalGovernor.Step(0, new ThermalInput(2, float.NaN, float.NaN));
            StringAssert.StartsWith("Heat: step 1", OverlayExtraLines.Line());
        }

        [Test]
        public void Runner_Tick_RunsWithoutErrors_AndAppliesLevelZeroWhenNoSensors()
        {
            var go = new GameObject("RunnerTest");
            try
            {
                var runner = go.AddComponent<ThermalGovernorRunner>();
                runner.LogEnabled = false;
                runner.Tick(0);
                runner.Tick(100);
                Assert.AreEqual(0, ThermalGovernor.Level);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Applier_SetsHandRateAndPictureScale_AndRestoresAtLevelZero()
        {
            var go = new GameObject("RigTest");
            try
            {
                var rig = go.AddComponent<StereoRig>();
                ThermalLevelApplier.Apply(3, null, rig);
                Assert.AreEqual(0.7f, rig.ResolutionScale, 0.0001f);
                ThermalLevelApplier.Apply(0, null, rig);
                Assert.AreEqual(1f, rig.ResolutionScale, 0.0001f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void FrameCap_LowersOnlyAtLastLevel_AndRestores()
        {
            int before = Application.targetFrameRate;
            try
            {
                Application.targetFrameRate = 120;
                ThermalLevelApplier.ApplyFrameCap(3);
                Assert.AreEqual(120, Application.targetFrameRate);
                ThermalLevelApplier.ApplyFrameCap(4);
                Assert.AreEqual(60, Application.targetFrameRate);
                ThermalLevelApplier.ApplyFrameCap(1);
                Assert.AreEqual(120, Application.targetFrameRate);
            }
            finally
            {
                Application.targetFrameRate = before;
                ThermalLevelApplier.ForgetSavedFrameCap();
            }
        }

        [Test]
        public void SessionLog_WritesHeaderAndRows_AndKeepsOnlyRecentFiles()
        {
            string folder = Path.Combine(Path.GetTempPath(), "thermal-test-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(folder);
                for (int i = 1; i <= 7; i++)
                    File.WriteAllText(Path.Combine(folder, "thermal-2026010" + i + "-000000.csv"), "x");
                var log = new ThermalSessionLog(folder);
                log.Start(0);
                log.AddRow(10, 1, 2, 0.9f, 37.5f, 59f, false);
                Assert.IsTrue(log.IsActive);
                string[] lines = File.ReadAllLines(log.Path);
                Assert.AreEqual(ThermalCsv.Header, lines[0]);
                Assert.AreEqual("10,1,2,0.90,37.5,59.0,20,100,0", lines[1]);
                Assert.AreEqual(ThermalCsv.KeepFiles, Directory.GetFiles(folder).Length);
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
}
