using System.Collections.Generic;
using DiyVr.Tracking;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.Power
{
    public class PredictionFrameTimeTests
    {
        private const double Dt = 1.0 / 60.0;

        // Recorded-style head turn (yaw in degrees at time t): constant turn, then stop, then sensor jitter.
        private static float Yaw(int i, double t)
        {
            if (t < 1.0) return (float)(90.0 * t);
            if (t < 2.0) return 90f;
            return 90f + ((i * 7919) % 11 - 5) * 0.05f;
        }

        [Test]
        public void At60Fps_SameAsTheFixedHorizonPipeline()
        {
            var tracker = new HeadPoseTracker { FrameCap = 120 };
            var pos = new OneEuroPositionFilter();
            var rot = new OneEuroRotationFilter();
            var ahead = new PoseExtrapolator();
            var s = new HeadPoseSettings();
            pos.MinCutoff = s.positionMinCutoff; pos.Beta = s.positionBeta; pos.DerivativeCutoff = s.derivativeCutoff;
            rot.MinCutoff = s.rotationMinCutoff; rot.Beta = s.rotationBeta; rot.DerivativeCutoff = s.derivativeCutoff;

            double last = 0;
            for (int i = 0; i < 180; i++)
            {
                double t = i * Dt + ((i % 3) - 1) * 0.0004; // real frame times wobble a little
                var q = Quaternion.Euler(0f, Yaw(i, t), 0f);
                var p = new Vector3(Mathf.Min((float)t, 1f) * 0.3f, 1.6f, 0f);
                tracker.Update(t, p, q, true);

                float dt = i == 0 ? 0f : (float)(t - last);
                last = t;
                ahead.AddSample(t, pos.Filter(p, dt), rot.Filter(q, dt));
                ahead.Predict(s.predictionSeconds, out Vector3 ep, out Quaternion er);
                Assert.AreEqual(s.predictionSeconds, tracker.Horizon, "horizon at frame " + i);
                Assert.Less(Vector3.Distance(ep, tracker.Position), 1e-6f);
                Assert.Less(Quaternion.Angle(er, tracker.Rotation), 0.001f);
            }
        }

        [Test]
        public void At30Fps_LooksOneLongerFrameAhead()
        {
            var tracker = new HeadPoseTracker { FrameCap = 30 };
            for (int i = 0; i < 60; i++) tracker.Update(i / 30.0, Vector3.zero, Quaternion.identity, true);
            Assert.AreEqual(0.020f + 1f / 60f, tracker.Horizon, 1e-4f);
        }

        [Test]
        public void SwitchingTheCap_DuringATurn_DoesNotJump()
        {
            var tracker = new HeadPoseTracker { FrameCap = 120 };
            double t = 0;
            float previousLead = float.NaN;
            float horizonBefore = 0f;
            for (int i = 0; i < 240; i++)
            {
                bool half = i >= 90 && i < 160;
                tracker.FrameCap = half ? 30 : 120;
                t += half ? 1.0 / 30.0 : Dt;
                tracker.Update(t, Vector3.zero, Quaternion.Euler(0f, (float)(40.0 * t), 0f), true);
                if (i > 30)
                {
                    float lead = Mathf.DeltaAngle((float)(40.0 * t), tracker.Rotation.eulerAngles.y);
                    Assert.Less(Mathf.Abs(tracker.Horizon - horizonBefore), 0.0015f, "frame " + i);
                    if (!float.IsNaN(previousLead)) Assert.Less(Mathf.Abs(lead - previousLead), 0.5f, "frame " + i);
                    previousLead = lead;
                }
                horizonBefore = tracker.Horizon;
            }
            Assert.AreEqual(0.020f, tracker.Horizon, 1e-4f, "back to normal");
        }

        [Test]
        public void Estimator_IgnoresOneHitch()
        {
            var e = new DisplayTimeEstimator();
            for (int i = 0; i < 20; i++) e.Add(i == 10 ? 0.08f : 1f / 60f);
            Assert.AreEqual(1f / 60f, e.FrameSeconds(120));
        }
    }
}
