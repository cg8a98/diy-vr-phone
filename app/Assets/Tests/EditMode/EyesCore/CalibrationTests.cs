using System.Collections.Generic;
using System.IO;
using DiyVr.Eyes;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class CalibrationTests
    {
        static void Check(string name, List<float> errors, float median, float p95)
        {
            float m = errors[errors.Count / 2], p = errors[(int)(errors.Count * 0.95f)];
            TestContext.WriteLine($"{name}: median {m:F2} deg, 95% {p:F2} deg, worst {errors[errors.Count - 1]:F2} deg");
            Assert.Less(m, median, name);
            Assert.Less(p, p95, name);
        }

        [Test]
        public void GazeIsAccurateBetweenTheCalibrationPoints()
        {
            var rig = new EyeTestRig(() => new SyntheticEyeSettings());
            Assert.IsTrue(rig.Calibrate());
            Assert.Less(rig.Channels[0].Calibration.ErrorDegrees, 2, "left-out error");
            Check("normal", rig.Errors(), 1, 3);
        }

        [Test]
        public void GazeIsAccurateWithHeavyNoiseReflectionsAndLashes()
        {
            var rig = new EyeTestRig(() => new SyntheticEyeSettings
            { Noise = 8, Glints = 4, Lashes = 30, UnevenLight = 0.4f, DarkCorner = 0.8f, Seed = 5 });
            Assert.IsTrue(rig.Calibrate());
            Check("hard", rig.Errors(), 1, 3);
        }

        [Test]
        public void TheOnePointFixRepairsASlippedHeadset()
        {
            var rig = new EyeTestRig(() => new SyntheticEyeSettings());
            Assert.IsTrue(rig.Calibrate());
            foreach (var eye in rig.Eyes) { eye.Settings.SlipX = 2; eye.Settings.SlipY = -1.4f; }
            var before = rig.Errors();
            Assert.Greater(before[before.Count / 2], 5, "the slip should matter");

            for (int i = 0; i < 2; i++)
            {
                var collector = new CalibrationCollector();
                for (int k = 0; k < 10; k++)
                {
                    rig.See(i, 0, 0);
                    collector.Add(rig.Channels[i].Pupil, 320, 240);
                }
                Assert.IsTrue(collector.TryGet(0, 0, out var now));
                Assert.IsTrue(rig.Channels[i].Calibration.TryCorrect(now.U, now.V, 0, 0));
            }
            Check("after slip and fix", rig.Errors(), 1, 3);
        }

        [Test]
        public void APointWhereTheWearerLookedElsewhereIsDropped()
        {
            var rig = new EyeTestRig(() => new SyntheticEyeSettings());
            var samples = rig.Collect(0, out var count);
            Assert.AreEqual(9, count);
            samples[5].Yaw += 12;
            Assert.IsTrue(EyeCalibration.TryFit(samples, count, out var calibration));
            Assert.AreEqual(1, calibration.Rejected);
            Assert.AreEqual(8, calibration.Points);
            Assert.Less(calibration.ErrorDegrees, 2);
        }

        [Test]
        public void FivePointsFitAndFewerDoNot()
        {
            var rig = new EyeTestRig(() => new SyntheticEyeSettings());
            var all = rig.Collect(0, out _);
            var five = new[] { all[0], all[2], all[4], all[6], all[8] };
            Assert.IsFalse(EyeCalibration.TryFit(five, 4, out _));
            Assert.IsTrue(EyeCalibration.TryFit(five, 5, out var calibration));
            Assert.Greater(calibration.ErrorDegrees, 0);
            var same = new[] { all[0], all[0], all[0], all[0], all[0] };
            Assert.IsFalse(EyeCalibration.TryFit(same, 5, out _), "the pupil never moved");
        }

        [Test]
        public void ItSavesAndLoadsAndRefusesWhatItCannotRead()
        {
            var rig = new EyeTestRig(() => new SyntheticEyeSettings());
            Assert.IsTrue(rig.Calibrate());
            var original = rig.Channels[0].Calibration;
            string path = Path.Combine(Path.GetTempPath(), "diyvr-eyecal-test.txt");
            try
            {
                CalibrationStore.Save(path, original, null);
                Assert.IsTrue(CalibrationStore.TryLoad(path, out var left, out var right));
                Assert.IsNull(right);
                original.Map(0.05f, -0.03f, out var yaw, out var pitch);
                left.Map(0.05f, -0.03f, out var yaw2, out var pitch2);
                Assert.AreEqual(yaw, yaw2, 1e-4f);
                Assert.AreEqual(pitch, pitch2, 1e-4f);
                Assert.AreEqual(original.ErrorDegrees, left.ErrorDegrees, 1e-4f);
            }
            finally { File.Delete(path); }
            Assert.IsFalse(CalibrationStore.TryLoad(path, out _, out _), "no file");
            var line = original.Serialize();
            Assert.IsFalse(EyeCalibration.TryParse(line.Replace("eyecal 1", "eyecal 99"), out _));
            Assert.IsFalse(EyeCalibration.TryParse(line.Substring(0, line.Length / 2), out _));
            Assert.IsFalse(EyeCalibration.TryParse(null, out _));
        }
    }
}
