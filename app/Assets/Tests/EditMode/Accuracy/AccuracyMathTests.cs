using System.Collections.Generic;
using DiyVr.Room;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    /// <summary>Invented rooms only: no real measurements anywhere in these tests.</summary>
    public class AccuracyMathTests
    {
        // Real room: wall A faces -Z (at z = 2.5), wall B faces -X (at x = 2.0), floor at y = 0.
        private static readonly Vector3 NA = new Vector3(0f, 0f, -1f), PA = new Vector3(0.3f, 1.2f, 2.5f);
        private static readonly Vector3 NB = new Vector3(-1f, 0f, 0f), PB = new Vector3(2.0f, 1.1f, 0.4f);
        private static readonly Vector3 NF = Vector3.up, PF = new Vector3(0.2f, 0f, 0.5f);
        private static readonly Vector3 NA2 = new Vector3(0f, 0f, 1f), PA2 = new Vector3(0.1f, 1.0f, -2.0f); // opposite wall

        // The scan is the real room moved by: turn about Q, then translation T.
        private static Vector3 Transform(Vector3 x, Vector3 q, float yaw, Vector3 t)
        {
            return q + Quaternion.AngleAxis(yaw, Vector3.up) * (x - q) + t;
        }

        private static SurfaceResult Measure(SurfaceKind kind, Vector3 n, Vector3 p, Vector3 q, float yaw, Vector3 t, float offsetNoise = 0f)
        {
            Vector3 scanPoint = Transform(p, q, yaw, t);
            Vector3 m = Quaternion.AngleAxis(yaw, Vector3.up) * n;
            // Where a ray along n from p meets the scan plane.
            float d = Vector3.Dot(m, scanPoint - p) / Vector3.Dot(m, n);
            return new SurfaceResult { Kind = kind, Normal = n, Point = p, Offset = d + offsetNoise, ScanNormal = m, Used = 20, Total = 20 };
        }

        private static float Residual(OffsetSolution s, Vector3 q, float yaw, Vector3 t, Vector3 probe)
        {
            Vector3 moved = Transform(probe, q, yaw, t);
            ScanPose back = Correction.Apply(new ScanPose(moved, 0f), s);
            // A point at yaw 0 moves like any scan point; compare with the original place.
            return Vector3.Distance(back.Position, probe);
        }

        [Test]
        public void KnownOffsetAndTurn_AreRecovered_ToOneMillimetre_AndFiveHundredthsOfADegree()
        {
            var q = new Vector3(0.5f, 0f, -0.3f);
            float yaw = 2.7f;
            var t = new Vector3(0.021f, -0.004f, 0.033f);
            var list = new List<SurfaceResult>
            {
                Measure(SurfaceKind.Wall, NA, PA, q, yaw, t),
                Measure(SurfaceKind.Wall, NB, PB, q, yaw, t),
                Measure(SurfaceKind.Floor, NF, PF, q, yaw, t),
            };
            OffsetSolution s = OffsetSolver.Solve(list);
            Assert.IsTrue(s.IsComplete);
            Assert.AreEqual(-yaw, s.TurnCorrection, 0.05f);
            foreach (Vector3 probe in new[] { new Vector3(0f, 1f, 0f), new Vector3(1.5f, 0.2f, 1.5f), PA, PB })
                Assert.Less(Residual(s, q, yaw, t, probe), 0.001f);
        }

        [Test]
        public void NegativeTurnAndOtherDirections_AreRecovered()
        {
            var q = new Vector3(-0.4f, 0f, 0.8f);
            float yaw = -1.9f;
            var t = new Vector3(-0.05f, 0.012f, -0.017f);
            var list = new List<SurfaceResult>
            {
                Measure(SurfaceKind.Wall, NB, PB, q, yaw, t),
                Measure(SurfaceKind.Wall, NA, PA, q, yaw, t),
                Measure(SurfaceKind.Floor, NF, PF, q, yaw, t),
            };
            OffsetSolution s = OffsetSolver.Solve(list);
            Assert.AreEqual(-yaw, s.TurnCorrection, 0.05f);
            Assert.Less(Residual(s, q, yaw, t, new Vector3(1f, 1f, 1f)), 0.001f);
        }

        [Test]
        public void OnePercentNoise_StaysWithinFiveMillimetres_AfterAveraging()
        {
            var rng = new System.Random(7);
            var q = new Vector3(0.2f, 0f, 0.1f);
            float yaw = 1.2f;
            var t = new Vector3(0.02f, 0.01f, -0.03f);
            var list = new List<SurfaceResult>();
            var specs = new[]
            {
                new object[] { SurfaceKind.Wall, NA, PA },
                new object[] { SurfaceKind.Wall, NB, PB },
                new object[] { SurfaceKind.Floor, NF, PF },
            };
            foreach (object[] sp in specs)
            {
                var acc = new SurfaceAccumulator();
                SurfaceResult clean = Measure((SurfaceKind)sp[0], (Vector3)sp[1], (Vector3)sp[2], q, yaw, t);
                for (int i = 0; i < 60; i++)
                {
                    float noise = Gauss(rng) * 0.01f;
                    if (i % 10 == 3) noise += 0.12f; // a stray reading (a chair, a picture)
                    Vector3 sn = Quaternion.AngleAxis(Gauss(rng) * 0.3f, Vector3.up) * clean.ScanNormal;
                    acc.Add(new SurfaceSample { RealNormal = clean.Normal, RealPoint = clean.Point, ScanOffset = clean.Offset + noise, ScanNormal = sn });
                }
                SurfaceResult avg;
                Assert.IsTrue(acc.TryFinish((SurfaceKind)sp[0], out avg));
                Assert.Less(avg.Used, avg.Total, "outliers dropped");
                list.Add(avg);
            }
            OffsetSolution s = OffsetSolver.Solve(list);
            Assert.AreEqual(-yaw, s.TurnCorrection, 0.2f);
            Assert.Less(Residual(s, q, yaw, t, new Vector3(0.5f, 1f, 0.5f)), 0.005f);
        }

        private static float Gauss(System.Random r)
        {
            double u1 = 1.0 - r.NextDouble(), u2 = r.NextDouble();
            return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u1)) * System.Math.Cos(2.0 * System.Math.PI * u2));
        }

        [Test]
        public void TwoParallelWalls_ReportOnlyWhatIsKnown()
        {
            var t = new Vector3(0.04f, 0.01f, 0.03f);
            var q = Vector3.zero;
            var list = new List<SurfaceResult>
            {
                Measure(SurfaceKind.Wall, NA, PA, q, 0f, t),
                Measure(SurfaceKind.Wall, NA2, PA2, q, 0f, t),
                Measure(SurfaceKind.Floor, NF, PF, q, 0f, t),
            };
            OffsetSolution s = OffsetSolver.Solve(list);
            Assert.AreEqual(1, s.HorizontalRank);
            Assert.IsFalse(s.IsComplete);
            Assert.AreEqual(-0.03f, s.HorizontalShift.y, 0.001f, "along the walls' normal");
            Assert.AreEqual(0f, s.HorizontalShift.x, 0.001f, "sideways is unknown, not guessed");
            Assert.AreEqual(-0.01f, s.HeightShift, 0.001f);
            StringAssert.Contains("same way", Correction.MissingText(s));
        }

        [Test]
        public void FloorOnly_GivesHeightOnly()
        {
            var list = new List<SurfaceResult> { Measure(SurfaceKind.Floor, NF, PF, Vector3.zero, 0f, new Vector3(1f, 0.02f, 1f)) };
            OffsetSolution s = OffsetSolver.Solve(list);
            Assert.IsTrue(s.HasHeight);
            Assert.IsFalse(s.HasTurn);
            Assert.AreEqual(0, s.HorizontalRank);
            Assert.AreEqual(-0.02f, s.HeightShift, 0.001f);
        }

        [Test]
        public void EmptyInput_HasNothing()
        {
            Assert.IsFalse(OffsetSolver.Solve(new List<SurfaceResult>()).HasAnything);
            Assert.IsFalse(OffsetSolver.Solve(null).HasAnything);
        }

        [Test]
        public void Description_SaysLeftHighAndTurned()
        {
            // First wall faces -Z, so "forward" is +Z and "right" is +X. Scan is 2 cm to the left (-X), 1 cm high.
            var t = new Vector3(-0.02f, 0.01f, 0f);
            var list = new List<SurfaceResult>
            {
                Measure(SurfaceKind.Wall, NA, PA, Vector3.zero, 0.5f, t),
                Measure(SurfaceKind.Wall, NB, PB, Vector3.zero, 0.5f, t),
                Measure(SurfaceKind.Floor, NF, PF, Vector3.zero, 0.5f, t),
            };
            string text = Correction.Describe(OffsetSolver.Solve(list));
            StringAssert.Contains("too far left", text);
            StringAssert.Contains("too high", text);
            StringAssert.Contains("turned 0.5 degrees clockwise", text);
        }

        [Test]
        public void Accumulator_DropsOutliers_AndNeedsEnoughReadings()
        {
            var acc = new SurfaceAccumulator();
            SurfaceResult r;
            for (int i = 0; i < 4; i++) acc.Add(Sample(0.02f));
            Assert.IsFalse(acc.TryFinish(SurfaceKind.Wall, out r), "too few");
            for (int i = 0; i < 10; i++) acc.Add(Sample(0.02f + (i % 2) * 0.002f));
            acc.Add(Sample(0.5f));
            Assert.IsTrue(acc.TryFinish(SurfaceKind.Wall, out r));
            Assert.AreEqual(0.021f, r.Offset, 0.002f);
            Assert.AreEqual(14, r.Used);
            Assert.AreEqual(15, r.Total);
        }

        private static SurfaceSample Sample(float off)
        {
            return new SurfaceSample { RealNormal = NA, RealPoint = PA, ScanOffset = off, ScanNormal = NA };
        }

        [Test]
        public void GazeAverager_SteadiesThePick_AndIgnoresStrayHits()
        {
            var g = new GazeAverager();
            var target = new Vector3(1f, 1f, 3f);
            Vector3 p;
            Assert.IsFalse(g.TryAverage(1f, out p), "nothing yet");
            for (int i = 0; i < 30; i++) g.Add(0.5f + i * 0.0166f, target + new Vector3(((i % 3) - 1) * 0.004f, 0f, 0f));
            g.Add(0.99f, target + new Vector3(0.8f, 0f, 0f)); // gaze slipped
            Assert.IsTrue(g.TryAverage(1f, out p));
            Assert.Less(Vector3.Distance(p, target), 0.005f);
            Assert.IsFalse(g.TryAverage(3f, out p), "old hits do not count");
        }

        [Test]
        public void PlaneFit_FindsWallInDepthPoints()
        {
            var pts = new Vector3[144];
            var rng = new System.Random(3);
            for (int i = 0; i < 144; i++)
            {
                float u = (i % 16) * 0.2f - 1.5f, v = (i / 16) * 0.25f;
                pts[i] = new Vector3(u, v, 2f + Gauss(rng) * 0.005f);
                if (i % 12 == 5) pts[i].z = 1.2f; // something in front
            }
            Vector3 n, p;
            Assert.IsTrue(PlaneFit.FindSurface(pts, 144, SurfaceKind.Wall, out n, out p));
            Assert.AreEqual(1f, Mathf.Abs(n.z), 0.01f);
            Assert.AreEqual(2f, p.z, 0.01f);
            Assert.IsFalse(PlaneFit.FindSurface(pts, 144, SurfaceKind.Floor, out n, out p));
        }

        [Test]
        public void Limits_RefuseBigCorrections()
        {
            var ok = new OffsetSolution { HasHeight = true, HeightShift = 0.2f, HasTurn = true, TurnCorrection = 9f };
            Assert.IsNull(Correction.Refusal(ok));
            var far = new OffsetSolution { HasHeight = true, HeightShift = 0.31f };
            StringAssert.Contains("by hand", Correction.Refusal(far));
            var turned = new OffsetSolution { HasTurn = true, TurnCorrection = -10.5f };
            Assert.IsNotNull(Correction.Refusal(turned));
            Assert.IsNotNull(Correction.Refusal(new OffsetSolution()));
        }

        [Test]
        public void PassMark_IsThreeCentimetresAndOneDegree()
        {
            Assert.IsTrue(Correction.Passes(0.03f, 1f));
            Assert.IsFalse(Correction.Passes(0.031f, 0f));
            Assert.IsFalse(Correction.Passes(0f, 1.1f));
            Assert.IsTrue(Correction.Passes(0.01f, -0.5f));
        }

        // ---- apply and undo ----

        private sealed class FakeTarget : IScanPoseTarget
        {
            public bool Ok = true;
            public bool Saves = true;
            public ScanPose RoomPose = new ScanPose(new Vector3(1.234f, 0.5f, -2.5f), 12.5f);
            public bool Has = true;
            public bool Available { get { return Ok; } }
            public ScanPose World { get { return new ScanPose(RoomPose.Position + new Vector3(10f, 0f, 0f), RoomPose.YawDegrees + 30f); } }
            public ScanPose ToRoom(ScanPose w) { return new ScanPose(w.Position - new Vector3(10f, 0f, 0f), w.YawDegrees - 30f); }
            public bool HasSaved { get { return Has; } }
            public ScanPose Saved { get { return RoomPose; } }
            public bool SetSaved(ScanPose p) { if (!Saves) return false; RoomPose = p; Has = true; return true; }
        }

        private static OffsetSolution SmallSolution()
        {
            return new OffsetSolution
            {
                HasHeight = true, HeightShift = 0.02f, HasTurn = true, TurnCorrection = 0.7f,
                HorizontalRank = 2, HorizontalShift = new Vector2(0.03f, -0.01f), Pivot = new Vector3(0.5f, 1f, 1f),
            };
        }

        [Test]
        public void ApplyThenUndo_RestoresTheSavedPoseExactly()
        {
            var target = new FakeTarget();
            ScanPose before = target.RoomPose;
            var h = new CorrectionHistory();
            Assert.IsNull(h.Apply(target, SmallSolution()));
            Assert.AreNotEqual(before.Position, target.RoomPose.Position);
            Assert.IsTrue(h.CanUndo);
            Assert.IsNull(h.Undo(target));
            Assert.AreEqual(before.Position, target.RoomPose.Position);
            Assert.AreEqual(before.YawDegrees, target.RoomPose.YawDegrees);
            Assert.IsFalse(h.CanUndo);
            Assert.IsNotNull(h.Undo(target), "second undo has nothing to do");
        }

        [Test]
        public void Apply_RefusesTooBig_NoScan_AndFailedSave_WithoutChangingAnything()
        {
            var target = new FakeTarget();
            ScanPose before = target.RoomPose;
            var h = new CorrectionHistory();
            var big = SmallSolution();
            big.HeightShift = 0.5f;
            StringAssert.Contains("by hand", h.Apply(target, big));
            target.Ok = false;
            Assert.IsNotNull(h.Apply(target, SmallSolution()));
            target.Ok = true; target.Saves = false;
            Assert.IsNotNull(h.Apply(target, SmallSolution()));
            Assert.AreEqual(before.Position, target.RoomPose.Position);
            Assert.IsFalse(h.CanUndo);
        }

        [Test]
        public void Apply_MovesTheScanByTheShift()
        {
            var s = new OffsetSolution { HasHeight = true, HeightShift = 0.05f, HorizontalRank = 2, HorizontalShift = new Vector2(0.1f, -0.2f) };
            ScanPose moved = Correction.Apply(new ScanPose(new Vector3(1f, 0f, 1f), 20f), s);
            Assert.AreEqual(1.1f, moved.Position.x, 1e-5f);
            Assert.AreEqual(0.05f, moved.Position.y, 1e-5f);
            Assert.AreEqual(0.8f, moved.Position.z, 1e-5f);
            Assert.AreEqual(20f, moved.YawDegrees, 1e-5f);
        }
    }
}
