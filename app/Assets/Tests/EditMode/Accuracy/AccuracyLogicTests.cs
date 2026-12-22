using System.Collections.Generic;
using System.IO;
using DiyVr.Core;
using DiyVr.Room;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DiyVr.Tests
{
    public class AccuracyLogicTests
    {
        private string _path;

        [SetUp]
        public void SetUp()
        {
            _path = Path.Combine(Application.temporaryCachePath, "accuracy-" + System.Guid.NewGuid().ToString("N") + ".json");
        }

        [TearDown]
        public void TearDown()
        {
            if (File.Exists(_path)) File.Delete(_path);
            ControllerModal.IsOpen = false;
        }

        // ---- check A ----

        [Test]
        public void Size_TwoPoints_GiveScanDistanceToTheMillimetre()
        {
            var s = new SizeCheckLogic();
            s.Begin();
            Assert.IsNull(s.SetPoint(new Vector3(0f, 1f, 0f)));
            Assert.AreEqual(SizePhase.NeedSecond, s.Phase);
            Assert.IsNull(s.SetPoint(new Vector3(3.4123f, 1f, 0f)));
            Assert.AreEqual(SizePhase.Adjust, s.Phase);
            Assert.AreEqual(3.412f, s.ScanMeters, 1e-4f);
            Assert.AreEqual(3.412f, s.TapeMeters, 1e-4f);
        }

        [Test]
        public void Size_RefusesPointsCloserThanOneAndAHalfMetres()
        {
            var s = new SizeCheckLogic();
            s.Begin();
            s.SetPoint(Vector3.zero);
            Assert.IsNotNull(s.SetPoint(new Vector3(1.2f, 0f, 0f)));
            Assert.AreEqual(SizePhase.NeedSecond, s.Phase);
        }

        [Test]
        public void Size_DifferenceAndPercent_AndAverage()
        {
            var s = new SizeCheckLogic();
            s.Begin();
            s.SetPoint(Vector3.zero);
            s.SetPoint(new Vector3(3.400f, 0f, 0f));
            s.AdjustTape(-0.012f); // tape says 3.388
            Assert.AreEqual(3.388f, s.TapeMeters, 1e-4f);
            Assert.IsTrue(s.Save());
            SizeCheckLogic.Pair p = s.Pairs[0];
            Assert.AreEqual(1.2f, p.DiffCm, 0.01f);
            Assert.AreEqual(0.354f, p.Percent, 0.005f);
            Assert.IsTrue(p.Passes);
            s.SetPoint(Vector3.zero);
            s.SetPoint(new Vector3(2f, 0f, 0f));
            s.AdjustTape(0.04f); // scan 4 cm short
            Assert.IsTrue(s.Save());
            float pct, cm;
            Assert.IsTrue(s.AverageError(out pct, out cm));
            Assert.AreEqual((0.354f - 1.961f) / 2f, pct, 0.01f);
            Assert.AreEqual(2.6f, cm, 0.01f);
            Assert.IsFalse(s.Pairs[1].Passes);
        }

        [Test]
        public void Size_KeepsAtMostFivePairs_AndTapeOffsetIsLimited()
        {
            var s = new SizeCheckLogic();
            for (int i = 0; i < 5; i++)
            {
                s.Begin(); s.SetPoint(Vector3.zero); s.SetPoint(new Vector3(2f, 0f, 0f));
                Assert.IsTrue(s.Save());
            }
            s.Begin(); s.SetPoint(Vector3.zero); s.SetPoint(new Vector3(2f, 0f, 0f));
            Assert.IsFalse(s.Save());
            s.SetTapeOffset(9f);
            Assert.AreEqual(SizeCheckLogic.MaxTapeOffset, s.TapeOffset, 1e-5f);
            s.ClearPairs();
            Assert.AreEqual(0, s.Pairs.Count);
            Assert.AreEqual("No pairs saved yet.", s.SummaryText());
        }

        // ---- check C ----

        private static readonly Vector3 SmallError = new Vector3(0.01f, 0.005f, -0.01f);

        [Test]
        public void Starts_OneResultPerStart_LatestWins()
        {
            var log = new AccuracyLog(_path, 100);
            log.RegisterStart("2026-01-01 10:00");
            log.Record("living", "2026-01-01 10:05", new Vector3(0.2f, 0f, 0f), 3f);
            log.Record("living", "2026-01-01 10:20", SmallError, 0.3f);
            var lines = new List<AccuracyLog.Line>();
            log.LastStarts("living", lines);
            Assert.AreEqual(1, lines.Count);
            Assert.IsTrue(lines[0].HasResult);
            Assert.IsTrue(lines[0].Passed, "the later, better result replaced the first");
        }

        [Test]
        public void Starts_FiveOfFive_AndOneBadStartBreaksIt()
        {
            var lines = new List<AccuracyLog.Line>();
            for (int i = 0; i < 5; i++)
            {
                var log = new AccuracyLog(_path, 100 + i);
                log.RegisterStart("2026-01-0" + (i + 1) + " 10:00");
                log.Record("living", "d", i == 3 ? new Vector3(0.05f, 0f, 0f) : SmallError, 0.2f);
            }
            var last = new AccuracyLog(_path, 105);
            last.LastStarts("living", lines);
            Assert.AreEqual(5, lines.Count);
            Assert.AreEqual("4 of 5 passed", AccuracyLog.SummaryText(lines));
            Assert.IsFalse(lines[3].Passed);

            var fixedLog = new AccuracyLog(_path, 103);
            fixedLog.Record("living", "d", SmallError, 0.2f);
            fixedLog.LastStarts("living", lines);
            Assert.AreEqual("5 of 5 passed: DONE", AccuracyLog.SummaryText(lines));
        }

        [Test]
        public void Starts_OnlyTheLastFiveAreShown_StartsWithoutACheckAreListed_AndScansAreSeparate()
        {
            for (int i = 0; i < 7; i++)
            {
                var log = new AccuracyLog(_path, 200 + i);
                log.RegisterStart("start " + i);
                if (i != 5) log.Record("living", "d", SmallError, 0f);
            }
            var lines = new List<AccuracyLog.Line>();
            new AccuracyLog(_path, 300).LastStarts("living", lines);
            Assert.AreEqual(5, lines.Count);
            Assert.AreEqual("start 2", lines[0].Date);
            Assert.IsFalse(lines[3].HasResult, "start 5 had no check");
            StringAssert.Contains("no position check", AccuracyLog.LineText(4, lines[3]));
            new AccuracyLog(_path, 300).LastStarts("bedroom", lines);
            Assert.IsFalse(lines[0].HasResult);
        }

        [Test]
        public void Starts_FewerThanFive_SaysHowFarItIs()
        {
            var log = new AccuracyLog(_path, 1);
            log.RegisterStart("a");
            log.Record("x", "a", SmallError, 0f);
            var lines = new List<AccuracyLog.Line>();
            log.LastStarts("x", lines);
            StringAssert.Contains("1 of 1", AccuracyLog.SummaryText(lines));
        }

        [Test]
        public void Log_SurvivesADamagedFile()
        {
            File.WriteAllText(_path, "{ not json");
            var log = new AccuracyLog(_path, 1);
            Assert.IsTrue(log.RegisterStart("a"));
        }

        // ---- the controller ----

        [Test]
        public void Controller_BuildsItsThreePanels_ClosedByDefault_AndTakesNoButtonsWhileClosed()
        {
            ControllerModal.IsOpen = false;
            var go = new GameObject("Accuracy (test)");
            try
            {
                var c = go.AddComponent<AccuracyController>();
                c.Init(_path, 5);
                c.Build();
                Assert.IsNotNull(c.SizePanel);
                Assert.IsNotNull(c.PositionPanel);
                Assert.IsNotNull(c.StartsPanel);
                Assert.IsFalse(c.SizePanel.IsShown);
                Assert.IsFalse(AccuracyController.IsOpen);
                Assert.IsFalse(File.Exists(_path), "closed and unused: no file written");
                c.Open();
                Assert.IsTrue(c.SizePanel.IsShown);
                c.ShowTab(AccuracyController.Tab.Position);
                Assert.IsTrue(c.PositionPanel.IsShown);
                Assert.IsFalse(c.SizePanel.IsShown);
                c.ShowTab(AccuracyController.Tab.Starts);
                c.RunUpdate(1f, null);
                c.Close();
                Assert.IsFalse(c.StartsPanel.IsShown);
                c.Teardown();
            }
            finally
            {
                Object.DestroyImmediate(go);
                var input = Object.FindFirstObjectByType<DiyVr.Ui.UiInput>();
                if (input != null) Object.DestroyImmediate(input.gameObject);
            }
        }
    }
}
