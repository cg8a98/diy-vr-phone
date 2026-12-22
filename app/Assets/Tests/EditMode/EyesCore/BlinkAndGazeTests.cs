using DiyVr.Eyes;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class BlinkAndGazeTests
    {
        [Test]
        public void ABlinkHoldsTheLastDirectionAndALongOneIsLost()
        {
            var rig = new EyeTestRig(() => new SyntheticEyeSettings());
            Assert.IsTrue(rig.Calibrate());
            var estimator = new GazeEstimator();
            GazeEstimate gaze = default;
            for (int k = 0; k < 10; k++) gaze = rig.Step(estimator, 10, 5);
            Assert.AreEqual(10, gaze.Yaw, 1);
            Assert.AreEqual(LidState.Open, rig.Channels[0].Blink.State);

            bool closing = false;
            foreach (var open in new[] { 0.8f, 0.55f, 0.35f, 0.15f, 0f, 0f, 0.15f, 0.35f, 0.6f, 0.85f })
            {
                gaze = rig.Step(estimator, 10, 5, open);
                closing |= rig.Channels[0].Blink.State == LidState.Closing;
                Assert.IsFalse(gaze.Lost, "open " + open);
                Assert.AreEqual(10, gaze.Yaw, 2, "open " + open);
                Assert.AreEqual(5, gaze.Pitch, 2, "open " + open);
                if (open == 0) Assert.AreEqual(LidState.Closed, rig.Channels[0].Blink.State);
                if (open == 0) Assert.IsTrue(gaze.Holding);
            }
            Assert.IsTrue(closing);

            for (int k = 0; k < 5; k++) gaze = rig.Step(estimator, 10, 5);
            Assert.AreEqual(LidState.Open, rig.Channels[0].Blink.State);
            Assert.IsFalse(gaze.Holding);

            for (int k = 0; k < 60; k++) gaze = rig.Step(estimator, 10, 5, 0);
            Assert.IsTrue(gaze.Lost);
            Assert.AreEqual(0, gaze.Confidence);
        }

        static EyeReading Reading(double time, float yaw, float pitch, bool usable = true) => new EyeReading
        { Usable = usable, Time = time, Yaw = yaw, Pitch = pitch, Confidence = 1, ErrorDegrees = 1 };

        [Test]
        public void LosingOneEyeDoesNotMakeTheGazeJump()
        {
            var estimator = new GazeEstimator();
            GazeEstimate gaze = default;
            double t = 0;
            for (int k = 0; k < 30; k++) { t += 1 / 60.0; gaze = estimator.Update(t, Reading(t, 7, 0), Reading(t, 3, 0)); }
            Assert.AreEqual(5, gaze.Yaw, 0.01f);
            for (int side = 0; side < 2; side++)
                for (int k = 0; k < 30; k++)
                {
                    t += 1 / 60.0;
                    gaze = estimator.Update(t, Reading(t, 7, 0, side == 0), Reading(t, 3, 0, side == 1));
                    Assert.AreEqual(5, gaze.Yaw, 0.1f);
                    Assert.IsFalse(gaze.Lost);
                    Assert.AreEqual(side == 0, gaze.LeftUsed);
                    Assert.AreEqual(side == 1, gaze.RightUsed);
                }
        }

        [Test]
        public void TheFilterIsSteadyWhenStillAndQuickWhenJumping()
        {
            var filter = new GazeFilter();
            var random = new System.Random(2);
            double t = 0;
            float worst = 0;
            for (int k = 0; k < 200; k++)
            {
                t += 1 / 60.0;
                filter.Add(t, (float)(random.NextDouble() - 0.5) * 1.2f, 0);
                if (k > 60) worst = System.Math.Max(worst, System.Math.Abs(filter.Yaw));
            }
            Assert.Less(worst, 0.25f, "noise of 0.6 degrees either way should be mostly gone");

            t += 1 / 60.0; filter.Add(t, 15, 0);
            Assert.Less(System.Math.Abs(filter.Yaw), 1, "one wild picture is ignored");
            t += 1 / 60.0; filter.Add(t, 0, 0);
            t += 1 / 60.0; filter.Add(t, 15, 0);
            t += 1 / 60.0; filter.Add(t, 15, 0);
            Assert.AreEqual(15, filter.Yaw, 0.1f, "a real jump arrives by the second picture");
        }

        [Test]
        public void TheDirectionIsAUnitVector()
        {
            var gaze = new GazeEstimator().Update(1, Reading(1, 20, 10), Reading(1, 20, 10));
            Assert.AreEqual(1, gaze.X * gaze.X + gaze.Y * gaze.Y + gaze.Z * gaze.Z, 1e-4f);
            Assert.Greater(gaze.X, 0);
            Assert.Greater(gaze.Y, 0);
        }

        [Test]
        public void TheWholeChainRunsFromTheTestEyeSource()
        {
            double now = 0;
            var source = new SyntheticEyeSource(framesPerSecond: 60, clock: () => now);
            var tracker = new EyeTracker();
            var frame = new EyeFrame();
            Assert.IsFalse(source.TryGetLatest(EyeSide.Left, 0, ref frame), "nothing before Start");
            source.Start();
            var rig = new EyeTestRig(() => new SyntheticEyeSettings());
            Assert.IsTrue(rig.Calibrate());
            tracker.Left.Calibration = rig.Channels[0].Calibration;
            tracker.Right.Calibration = rig.Channels[1].Calibration;

            source.Look(-8, 6);
            GazeEstimate gaze = default;
            for (int k = 0; k < 8; k++) { now += 1 / 60.0; gaze = tracker.Update(source, now); }
            Assert.IsFalse(gaze.Lost);
            Assert.AreEqual(-8, gaze.Yaw, 1);
            Assert.AreEqual(6, gaze.Pitch, 1);
            Assert.IsTrue(source.TryGetLatest(EyeSide.Left, 0, ref frame));
            Assert.IsFalse(source.TryGetLatest(EyeSide.Left, frame.Number, ref frame), "no new picture yet");

            source.Stop();
            now += 2;
            Assert.IsTrue(tracker.Update(source, now).Lost, "pictures stopped arriving");
        }
    }
}
