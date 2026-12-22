using System;
using System.IO;
using DiyVr.Core;
using DiyVr.Eyes;
using DiyVr.Eyes.App;
using DiyVr.Home;
using DiyVr.Interaction;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DiyVr.Tests.EyesApp
{
    public class EyePolicyTests
    {
        [TestCase(false, 0, false, false, EyeRun.Off, 0f)]
        [TestCase(true, 0, false, false, EyeRun.Running, 0f)]
        [TestCase(true, 1, false, false, EyeRun.Running, 0f)]
        [TestCase(true, 2, false, false, EyeRun.Running, 30f)]
        [TestCase(true, 4, false, false, EyeRun.PausedHeat, 30f)]
        [TestCase(true, 0, true, false, EyeRun.PausedPc, 0f)]
        [TestCase(true, 0, false, true, EyeRun.Running, 30f)]
        public void Decides(bool on, int heat, bool pc, bool film, EyeRun expected, float rate)
        {
            Assert.AreEqual(expected, EyePolicy.Decide(on, heat, pc, film, out var max));
            Assert.AreEqual(rate, max);
        }

        [Test]
        public void APcGameOnTheBigScreen_SlowsButDoesNotPause()
        {
            bool before = PcPicture.Shown;
            try
            {
                PcPicture.Shown = true;
                var c = EyeConditions.Now();
                Assert.IsTrue(c.FilmPlaying);
                Assert.IsFalse(c.PcMode);
                EyePolicy.Decide(true, 0, c.PcMode, c.FilmPlaying, out var rate);
                Assert.AreEqual(EyePolicy.SlowRate, rate);
            }
            finally { PcPicture.Shown = before; }
        }

        [Test]
        public void AnEstimateThatWasNeverMade_IsLost()
        {
            Assert.IsFalse(GazeSample.Usable(default));
        }
    }

    /// <summary>The whole chain with drawn test eyes: service, processing, dot screens, pointer switch.</summary>
    public class EyeServiceTests
    {
        const double Frame = 1.0 / 30;

        string folder;
        GameObject head;
        double now;
        EyeConditions conditions;
        EyeService service;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Application.temporaryCachePath, "eyes-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            head = new GameObject("head");
            now = 0;
            conditions = default;
            service = Make();
        }

        [TearDown]
        public void TearDown()
        {
            service.Dispose();
            Object.DestroyImmediate(head);
            Directory.Delete(folder, true);
        }

        EyeService Make() => new EyeService(EyeSourceKind.TestEyes, folder, head.transform, () => now)
        {
            Conditions = () => conditions,
        };

        void RunFor(double seconds)
        {
            for (double end = now + seconds; now < end; now += Frame) service.Tick();
        }

        void Finish(DotRunKind kind, double limit)
        {
            Assert.IsTrue(service.StartRun(kind), service.Message);
            Assert.IsTrue(ControllerModal.IsOwnedBy(service));
            Assert.IsTrue(ActionClaim.Claimed);
            double start = now;
            while (service.Run != null && now - start < limit) { service.Tick(); now += Frame; }
            Assert.IsNull(service.Run, "the dot screen did not end");
            Assert.IsFalse(ControllerModal.IsOwnedBy(service));
            Assert.IsFalse(ActionClaim.Claimed);
            Assert.IsNull(GameObject.Find("EyeDots"));
        }

        [Test]
        public void CalibrateSaveReloadCheckAndQuickFix()
        {
            RunFor(1);
            Assert.IsFalse(service.TryGetGaze(out _, out _, out _, out _), "no direction without a calibration");

            double start = now;
            Finish(DotRunKind.Calibrate, 45);
            Assert.Less(now - start, 30, "about 20 seconds");
            Assert.IsTrue(service.Calibrated, service.Message);
            Assert.Less(service.CalibrationError, DotRun.GoodDegrees, service.Message);
            StringAssert.StartsWith("Good", service.Message);
            Assert.IsTrue(File.Exists(service.CalibrationPath));
            Assert.AreEqual(1, Directory.GetFiles(folder).Length, "only the numbers are saved");
            Assert.Less(new FileInfo(service.CalibrationPath).Length, 2000, "numbers, not pictures");

            Finish(DotRunKind.Check, 30);
            StringAssert.Contains("good enough", service.Message);

            service.Dispose();
            service = Make();
            Assert.IsTrue(service.Calibrated, "loaded after a restart");
            StringAssert.Contains("Quick fix", service.Message);
            RunFor(1);
            Finish(DotRunKind.QuickFix, 10);
            Assert.AreEqual("Quick fix done", service.Message);

            service.Forget();
            Assert.IsFalse(service.Calibrated);
            Assert.IsFalse(File.Exists(service.CalibrationPath));
        }

        [Test]
        public void Cancel_ChangesNothing()
        {
            RunFor(0.5);
            Assert.IsTrue(service.StartRun(DotRunKind.Calibrate));
            RunFor(3);
            service.CancelRun();
            Assert.IsFalse(service.Calibrated);
            Assert.IsFalse(ControllerModal.IsOwnedBy(service));
            Assert.IsFalse(ActionClaim.Claimed);
        }

        [Test]
        public void ThePointerNeedsACalibration()
        {
            RunFor(0.5);
            service.SetPointer(true);
            Assert.IsFalse(service.PointerWanted);
            Assert.AreEqual("Calibrate first", service.Message);
            Assert.IsFalse(service.StartRun(DotRunKind.QuickFix));
        }

        [Test]
        public void HeatAndPcMode_StopTheSource_AndItComesBack()
        {
            RunFor(0.5);
            Assert.IsTrue(service.Working);
            conditions.HeatStep = 2;
            RunFor(0.5);
            Assert.AreEqual(EyePolicy.SlowRate, service.Processor.MaxRate);
            conditions.HeatStep = 4;
            RunFor(0.2);
            Assert.IsFalse(service.Working);
            Assert.AreEqual(EyeRun.PausedHeat, service.State);
            conditions = new EyeConditions { PcMode = true };
            RunFor(0.2);
            Assert.AreEqual(EyeRun.PausedPc, service.State);
            conditions = default;
            RunFor(0.2);
            Assert.IsTrue(service.Working);
        }

        [Test]
        public void NothingIsAliveWhileOff()
        {
            Assert.IsNull(EyeService.Current);
            Assert.IsNull(GameObject.Find("Eyes"));
            Assert.IsFalse(EyeGaze.TryGet(out _, out _, out _));
            Assert.AreEqual("Off", EyeService.ShortStatus);

            var on = EyeService.TurnOn(EyeSourceKind.TestEyes);
            on.Conditions = () => default;
            on.Tick();
            Assert.IsNotNull(GameObject.Find("Eyes"));
            Assert.IsTrue(on.WorkerAlive);
            EyeService.TurnOff();
            Assert.IsFalse(on.WorkerAlive, "the worker thread stops");
            Assert.IsFalse(on.Working);
            Assert.IsNull(EyeService.Current);
            Assert.IsNull(GameObject.Find("Eyes"));
        }

        [Test]
        public void TheTile_IsShortAndSaysOff()
        {
            EyeBootstrap.RegisterTiles();
            EyeBootstrap.RegisterTiles();
            int found = 0;
            foreach (var entry in HomeMenu.Entries)
                if (entry.Id == "tools.eyes")
                {
                    found++;
                    Assert.AreEqual("Off", entry.StatusText());
                    foreach (var text in new[] { "On (test eyes)", "Stopped (error)", "Paused (heat)", "On (cameras)" })
                        Assert.LessOrEqual(text.Length, 19);
                }
            Assert.AreEqual(1, found);
            Assert.IsNull(EyeService.Current);
        }

        [Test]
        public void ThePanel_ShowsBothPictures_AndLeavesNothingBehind()
        {
            var panel = new EyePanel();
            var on = EyeService.TurnOn(EyeSourceKind.TestEyes);
            on.Dispose();
            panel.Refresh();
            panel.RefreshPictures();
            panel.Close();
            Assert.IsNull(EyePanel.Open);
            Assert.IsNull(GameObject.Find("Eye picture"));
        }
    }

    public class GazeAssistTests
    {
        static readonly object Button = "button";

        // A "button" 2 degrees wide around yaw 10.
        static object Probe(Vector3 d) => Vector3.Angle(d, GazeAssist.Local(10, 0)) < 2f ? Button : null;

        static Vector3 Run(GazeAssist assist, float yaw, bool usable = true, bool holding = false, int frames = 30)
        {
            var result = Vector3.forward;
            for (int i = 0; i < frames; i++)
                result = assist.Direction(Vector3.forward, usable, holding, GazeAssist.Local(yaw, 0), 2f, 1f / 60, Probe);
            return result;
        }

        [Test]
        public void EyesLost_TheHeadTakesOverSmoothly()
        {
            var assist = new GazeAssist();
            Assert.Less(Vector3.Angle(Run(assist, 20), GazeAssist.Local(20, 0)), 0.1f);
            var first = Run(assist, 20, usable: false, frames: 1);
            Assert.Greater(Vector3.Angle(first, Vector3.forward), 15f, "no jump");
            Assert.Less(Vector3.Angle(Run(assist, 20, usable: false), Vector3.forward), 0.01f);
            Assert.AreEqual(0f, assist.Weight);
        }

        [Test]
        public void ABlinkHolds_AndNeverStartsThePointer()
        {
            var assist = new GazeAssist();
            Assert.Less(Vector3.Angle(Run(assist, 20, holding: true), Vector3.forward), 0.01f);
            Run(assist, 20);
            Assert.Less(Vector3.Angle(Run(assist, -20, holding: true), GazeAssist.Local(20, 0)), 0.1f);
        }

        [Test]
        public void StaysOnATargetThroughJitter_AndLeavesWhenTheEyeDoes()
        {
            var assist = new GazeAssist();
            Assert.AreSame(Button, Probe(Run(assist, 9)));
            Assert.AreSame(Button, Probe(Run(assist, 7.5f)), "1.5 degrees of jitter stays");
            Assert.IsNull(Probe(Run(assist, 0)));
        }

        [Test]
        public void SnapsToATargetWithinTheCalibrationError_NotFurther()
        {
            Assert.AreSame(Button, Probe(Run(new GazeAssist(), 6.5f)));
            Assert.IsNull(Probe(Run(new GazeAssist(), 4f)));
        }
    }

    public class EyeAdviceTests
    {
        static string Advise(byte[] gray, float unseen = 0, float x = 160, float y = 120)
        {
            var stats = EyeAdvice.Measure(gray, 320, 240, 320, new int[256]);
            return EyeAdvice.Advise(stats, unseen, x, y, 320, 240);
        }

        static byte[] Eye()
        {
            var gray = new byte[320 * 240];
            new SyntheticEye().Render(0, 0, 1, gray, 320);
            return gray;
        }

        [Test]
        public void ADrawnEyeLooksGood() => Assert.AreEqual(EyeAdvice.Good, Advise(Eye()));

        [Test]
        public void NamesWhatIsWrong()
        {
            var dark = Eye();
            for (int i = 0; i < dark.Length; i++) dark[i] /= 6;
            Assert.AreEqual(EyeAdvice.TooDark, Advise(dark));

            var bright = Eye();
            for (int i = 0; i < bright.Length; i++) bright[i] = (byte)Math.Min(255, bright[i] * 4);
            Assert.AreEqual(EyeAdvice.TooBright, Advise(bright));

            var flat = new byte[320 * 240];
            for (int y = 0; y < 240; y++)
                for (int x = 0; x < 320; x++) flat[y * 320 + x] = (byte)(60 + x / 3);
            Assert.AreEqual(EyeAdvice.Blurry, Advise(flat));

            Assert.AreEqual(EyeAdvice.NotInPicture, Advise(Eye(), unseen: 3));
            Assert.AreEqual(EyeAdvice.NotInPicture, Advise(Eye(), x: 5));
        }

        [Test]
        public void ThePictureViewOutlinesThePupil_TopRowOnTop()
        {
            var gray = new byte[320 * 240];
            gray[0] = 200;
            var pixels = new Color32[320 * 240];
            EyePictureView.Paint(gray, 320, 240, 1,
                new PupilResult { Found = true, X = 160, Y = 100, Major = 20, Minor = 15 }, pixels);
            Assert.AreEqual(200, pixels[239 * 320].r);
            Assert.AreEqual(255, pixels[(239 - 100) * 320 + 180].g);
        }
    }
}
