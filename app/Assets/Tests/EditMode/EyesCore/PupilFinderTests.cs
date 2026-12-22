using System;
using System.Collections.Generic;
using DiyVr.Eyes;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class PupilFinderTests
    {
        static SyntheticEyeSettings Normal() => new SyntheticEyeSettings();

        static SyntheticEyeSettings Hard() => new SyntheticEyeSettings
        { Noise = 8, Glints = 4, Lashes = 30, UnevenLight = 0.4f, DarkCorner = 0.8f };

        static SyntheticEyeSettings Big() => new SyntheticEyeSettings { Width = 640, Height = 480 };

        // Errors are against the projected centre of the drawn pupil; the outline's centre is up to about a
        // pixel away from it through perspective, which calibration absorbs.
        static void Grid(SyntheticEyeSettings settings, float median, float p95)
        {
            var eye = new SyntheticEye(settings);
            var finder = new PupilFinder();
            var gray = new byte[settings.Width * settings.Height];
            var errors = new List<float>();
            int total = 0;
            for (int yaw = -20; yaw <= 20; yaw += 5)
                for (int pitch = -15; pitch <= 15; pitch += 5)
                {
                    eye.Render(yaw, pitch, 1, gray, settings.Width);
                    finder.Reset();
                    var found = finder.Find(EyeTestRig.Frame(gray, settings.Width, settings.Height));
                    total++;
                    if (found.Found && found.Confidence >= 0.5f)
                        errors.Add(EyeTestRig.Distance(found.X - eye.TruePupilX, found.Y - eye.TruePupilY));
                }
            errors.Sort();
            Assert.GreaterOrEqual(errors.Count, total * 0.95f, "found in too few pictures");
            float scale = settings.Width / 320f;
            Assert.Less(errors[errors.Count / 2], median * scale);
            Assert.Less(errors[(int)(errors.Count * 0.95f)], p95 * scale);
        }

        [Test] public void FindsThePupilOverAGridOfAngles() => Grid(Normal(), 0.8f, 1.5f);
        [Test] public void SurvivesReflectionsLashesNoiseAndDarkCorners() => Grid(Hard(), 0.8f, 1.5f);
        [Test] public void WorksOnLargerPictures() => Grid(Big(), 0.8f, 1.5f);

        [Test]
        public void SayingNothingIsBetterThanGuessing()
        {
            var finder = new PupilFinder();
            var gray = new byte[320 * 240];
            foreach (var level in new byte[] { 0, 128, 255 })
            {
                for (int i = 0; i < gray.Length; i++) gray[i] = level;
                Assert.Less(finder.Find(EyeTestRig.Frame(gray, 320, 240)).Confidence, 0.2f, "flat " + level);
            }
            new Random(3).NextBytes(gray);
            Assert.Less(finder.Find(EyeTestRig.Frame(gray, 320, 240)).Confidence, 0.2f, "noise");
            Assert.IsFalse(finder.Find(default).Found);
            Assert.IsFalse(finder.Find(EyeTestRig.Frame(new byte[10], 320, 240)).Found, "short buffer");
        }

        [Test]
        public void RowsLongerThanThePictureGiveTheSameAnswer()
        {
            var eye = new SyntheticEye();
            var tight = new byte[320 * 240];
            eye.Render(6, -4, 1, tight, 320);
            var padded = new byte[336 * 240];
            for (int y = 0; y < 240; y++) Array.Copy(tight, y * 320, padded, y * 336, 320);
            var a = new PupilFinder().Find(EyeTestRig.Frame(tight, 320, 240));
            var frame = EyeTestRig.Frame(padded, 320, 240);
            frame.Stride = 336;
            var b = new PupilFinder().Find(frame);
            Assert.AreEqual(a.X, b.X, 0.01f);
            Assert.AreEqual(a.Y, b.Y, 0.01f);
        }

        [Test]
        public void FollowingFromTheLastPictureStaysAccurate()
        {
            var eye = new SyntheticEye();
            var finder = new PupilFinder();
            var gray = new byte[320 * 240];
            for (float yaw = -15; yaw <= 15; yaw += 1.5f)
            {
                eye.Render(yaw, yaw / 3, 1, gray, 320);
                var found = finder.Find(EyeTestRig.Frame(gray, 320, 240));
                Assert.GreaterOrEqual(found.Confidence, 0.5f, "yaw " + yaw);
                Assert.Less(EyeTestRig.Distance(found.X - eye.TruePupilX, found.Y - eye.TruePupilY), 1.5f, "yaw " + yaw);
            }
        }

        [Test]
        public void TheDrawnEyeIsTheSameEveryTime()
        {
            var a = new byte[320 * 240];
            var b = new byte[320 * 240];
            new SyntheticEye().Render(3, 2, 1, a, 320);
            new SyntheticEye().Render(3, 2, 1, b, 320);
            CollectionAssert.AreEqual(a, b);
        }
    }
}
