using DiyVr.Room;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    public class DepthHazardLogicTests
    {
        private static DepthHazardLogic NewLogic() { return new DepthHazardLogic(DepthTestSupport.Cols, DepthTestSupport.Rows); }

        [Test]
        public void CellDirections_CentreIsForward_TopLeftIsLeftAndUp()
        {
            var logic = NewLogic();
            Vector3 centre = DepthTestSupport.Model.Ray(320f, 180f);
            Assert.AreEqual(0f, centre.x, 1e-5f);
            Assert.AreEqual(0f, centre.y, 1e-5f);
            Vector3 topLeft = logic.CellLocalDirection(0, 0, DepthTestSupport.Model);
            Assert.Less(topLeft.x, 0f, "image left is camera left");
            Assert.Greater(topLeft.y, 0f, "image top is camera up");
            Vector3 bottomRight = logic.CellLocalDirection(DepthTestSupport.Cols - 1, DepthTestSupport.Rows - 1, DepthTestSupport.Model);
            Assert.Greater(bottomRight.x, 0f);
            Assert.Less(bottomRight.y, 0f);
            Assert.AreEqual(1f, topLeft.magnitude, 1e-4f);
        }

        [Test]
        public void DepthIsAlongZ_CornerRangeIsLongerThanItsDepth()
        {
            var logic = NewLogic();
            // A flat wall 0.55 m away (z depth) and no scan: the centre is 0.55 m away, a corner 0.55 / cos away.
            float[] grid = DepthTestSupport.Flat(logic, 0.55f);
            DepthTestSupport.Run(logic, grid, 3, Vector3.zero, Quaternion.identity);
            Assert.IsTrue(logic.Active);
            Assert.AreEqual(0.55f, logic.Distance, 0.03f, "nearest is the middle of the wall");
            Vector3 corner = logic.CellLocalDirection(0, 0, DepthTestSupport.Model);
            Assert.Greater(0.55f / corner.z, 0.6f, "a corner cell would be beyond the no-scan limit");
        }

        [Test]
        public void ObjectInTopLeftCells_GivesDirectionLeftAndUp()
        {
            var logic = NewLogic();
            float[] grid = DepthTestSupport.Grid(logic, (u, c, r) => c < 5 && r < 4 ? 0.5f : 3f);
            DepthTestSupport.Run(logic, grid, 3, Vector3.zero, Quaternion.identity);
            Assert.IsTrue(logic.Active);
            Assert.Less(logic.Direction.x, -0.1f);
            Assert.Greater(logic.Direction.y, 0.05f);
            Assert.Greater(logic.Direction.z, 0f);
            Assert.AreEqual(0.5f, logic.Distance, 0.05f);
        }

        [Test]
        public void CameraPose_TurnsDirectionIntoWorld()
        {
            var logic = NewLogic();
            float[] grid = DepthTestSupport.Grid(logic, (u, c, r) => Mathf.Abs(c - 8) < 3 && Mathf.Abs(r - 4) < 3 ? 0.5f : 3f);
            // Camera at (1, 1.5, 2) turned 90 degrees to the right: forward is world +x.
            DepthTestSupport.Run(logic, grid, 3, new Vector3(1f, 1.5f, 2f), Quaternion.Euler(0f, 90f, 0f));
            Assert.IsTrue(logic.Active);
            Assert.AreEqual(1f, Vector3.Dot(logic.Direction, Vector3.right), 0.03f);
        }

        [Test]
        public void NoScan_OnlyWarnsCloserThanSixtyCentimetres()
        {
            var logic = NewLogic();
            DepthTestSupport.Run(logic, DepthTestSupport.Flat(logic, 0.8f), 6, Vector3.zero, Quaternion.identity);
            Assert.IsFalse(logic.Active, "0.8 m is fine without a scan");
            DepthTestSupport.Run(logic, DepthTestSupport.Flat(logic, 0.5f), 3, Vector3.zero, Quaternion.identity);
            Assert.IsTrue(logic.Active);
        }

        [Test]
        public void WithScan_WarnsUpToOneMetre()
        {
            var logic = NewLogic();
            var scan = new FakeScan(); // scan loaded, nothing in the way
            DepthTestSupport.Run(logic, DepthTestSupport.Flat(logic, 0.8f), 3, Vector3.zero, Quaternion.identity, scan);
            Assert.IsTrue(logic.Active);
            Assert.IsTrue(logic.LastUsedScan);
        }

        [Test]
        public void PointsExplainedByTheScan_AreIgnored()
        {
            var logic = NewLogic();
            var scan = new FakeScan { WallZ = 0.9f };
            // The depth camera sees exactly the wall the scan has.
            float[] wall = DepthTestSupport.Grid(logic, (u, c, r) => 0.9f / u.z);
            DepthTestSupport.Run(logic, wall, 8, Vector3.zero, Quaternion.identity, scan);
            Assert.IsFalse(logic.Active);
            Assert.AreEqual(0, logic.LastCandidateCells);
            // Within tolerance (a few cm of scan error) is still explained.
            float[] wallNear = DepthTestSupport.Grid(logic, (u, c, r) => (0.9f - 0.1f) / u.z);
            DepthTestSupport.Run(logic, wallNear, 8, Vector3.zero, Quaternion.identity, scan);
            Assert.IsFalse(logic.Active);
        }

        [Test]
        public void ThingInFrontOfTheScanWall_IsAHazard()
        {
            var logic = NewLogic();
            var scan = new FakeScan { WallZ = 2.0f };
            float[] chair = DepthTestSupport.Grid(logic, (u, c, r) => Mathf.Abs(c - 8) < 3 ? 0.7f : 2.0f / u.z);
            DepthTestSupport.Run(logic, chair, 3, Vector3.zero, Quaternion.identity, scan);
            Assert.IsTrue(logic.Active);
            Assert.AreEqual(0.7f, logic.Distance, 0.05f);
        }

        [Test]
        public void ScanToleranceGrowsWithDistance()
        {
            var logic = NewLogic();
            Assert.Greater(logic.ScanTolerance(3f), logic.ScanTolerance(0.5f));
            Assert.GreaterOrEqual(logic.ScanTolerance(0.1f), 0.25f);
        }

        [Test]
        public void Floor_IsDropped_AndNotWithoutKnownFloor()
        {
            var logic = NewLogic();
            // Head 0.8 m above the floor, looking steeply down: the floor is within 1 m.
            Vector3 pos = new Vector3(0f, 0.8f, 0f);
            Quaternion rot = Quaternion.Euler(70f, 0f, 0f);
            float[] floor = DepthTestSupport.Grid(logic, (u, c, r) =>
            {
                Vector3 w = rot * u;
                return w.y < -0.05f ? 0.8f / -w.y : 0f;
            });
            var scan = new FakeScan { Floor = true, FloorHeight = 0f };
            DepthTestSupport.Run(logic, floor, 8, pos, rot, scan);
            Assert.IsFalse(logic.Active, "floor must not warn");

            var noFloor = new FakeScan { Floor = false };
            DepthTestSupport.Run(logic, floor, 3, pos, rot, noFloor);
            Assert.IsTrue(logic.Active, "with no floor known the floor looks like an obstacle (scan present, nothing explains it)");
        }

        [Test]
        public void Ceiling_IsDropped()
        {
            var logic = NewLogic();
            Vector3 pos = new Vector3(0f, 1.4f, 0f);
            Quaternion rot = Quaternion.Euler(-70f, 0f, 0f); // looking up
            // Ceiling 0.8 m above the head.
            float[] ceiling = DepthTestSupport.Grid(logic, (u, c, r) =>
            {
                Vector3 w = rot * u;
                return w.y > 0.05f ? 0.8f / w.y : 0f;
            });
            var scan = new FakeScan { Floor = true, FloorHeight = 0f };
            DepthTestSupport.Run(logic, ceiling, 8, pos, rot, scan);
            Assert.IsFalse(logic.Active, "ceiling must not warn");

            var open = NewLogic();
            open.Settings.OverheadAboveCamera = 10f;
            open.Settings.CeilingHeight = 10f;
            DepthTestSupport.Run(open, ceiling, 3, pos, rot, scan);
            Assert.IsTrue(open.Active, "the same points do warn when the ceiling rule is off");
        }

        [Test]
        public void HandsAndArms_AreDropped()
        {
            float[] Near(DepthHazardLogic l) { return DepthTestSupport.Grid(l, (u, c, r) => Mathf.Abs(c - 8) < 3 && Mathf.Abs(r - 4) < 3 ? 0.5f : 3f); }
            var control = NewLogic();
            DepthTestSupport.Run(control, Near(control), 3, Vector3.zero, Quaternion.identity);
            Assert.IsTrue(control.Active, "control: without hands this is a hazard");

            var logic = NewLogic();
            var hands = new DepthHandSet();
            hands.AddPoint(new Vector3(0f, 0f, 0.5f));
            hands.AddWrist(new Vector3(0f, 0f, 0.4f));
            DepthTestSupport.Run(logic, Near(logic), 8, Vector3.zero, Quaternion.identity, null, hands);
            Assert.IsFalse(logic.Active, "the wearer's hand must not warn");
        }

        [Test]
        public void ArmBetweenCameraAndWrist_IsDropped_ButAnObjectToTheSideIsNot()
        {
            var logic = NewLogic();
            var hands = new DepthHandSet();
            hands.AddWrist(new Vector3(0f, 0f, 0.6f)); // far from the cells that see the object
            // Arm: a surface at 0.35 m in the cone towards the wrist. Object: top-left corner at 0.5 m.
            float[] grid = DepthTestSupport.Grid(logic, (u, c, r) =>
            {
                if (c >= 6 && c <= 9 && r >= 3 && r <= 5) return 0.35f;
                if (c < 4 && r < 4) return 0.5f;
                return 3f;
            });
            DepthTestSupport.Run(logic, grid, 3, Vector3.zero, Quaternion.identity, null, hands);
            Assert.IsTrue(logic.Active, "the object off to the side stays a hazard");
            Assert.Less(logic.Direction.x, -0.1f, "the hazard is the left object, not the arm");
        }

        [Test]
        public void Hazard_NeedsSeveralNeighbouringCells()
        {
            var logic = NewLogic();
            float[] lone = DepthTestSupport.Grid(logic, (u, c, r) => (c == 3 && r == 2) || (c == 12 && r == 6) ? 0.4f : 3f);
            DepthTestSupport.Run(logic, lone, 10, Vector3.zero, Quaternion.identity);
            Assert.IsFalse(logic.Active, "two isolated cells are noise");
            Assert.AreEqual(2, logic.LastCandidateCells);
        }

        [Test]
        public void Hazard_NeedsSeveralSamplesInARow()
        {
            var logic = NewLogic();
            float[] close = DepthTestSupport.Flat(logic, 0.45f);
            float[] far = DepthTestSupport.Flat(logic, 3f);
            DepthTestSupport.Run(logic, close, 2, Vector3.zero, Quaternion.identity);
            Assert.IsFalse(logic.Active, "two samples are not enough");
            DepthTestSupport.Run(logic, far, 1, Vector3.zero, Quaternion.identity);
            DepthTestSupport.Run(logic, close, 2, Vector3.zero, Quaternion.identity);
            Assert.IsFalse(logic.Active, "an interrupted run starts again");
            DepthTestSupport.Run(logic, close, 1, Vector3.zero, Quaternion.identity);
            Assert.IsTrue(logic.Active);
        }

        [Test]
        public void Hysteresis_OneBadSampleDoesNotClear_AndABorderlineDistanceDoesNotFlicker()
        {
            var logic = NewLogic();
            var scan = new FakeScan();
            float[] close = DepthTestSupport.Flat(logic, 0.9f);
            DepthTestSupport.Run(logic, close, 3, Vector3.zero, Quaternion.identity, scan);
            Assert.IsTrue(logic.Active);

            DepthTestSupport.Run(logic, DepthTestSupport.Flat(logic, 3f), 1, Vector3.zero, Quaternion.identity, scan);
            Assert.IsTrue(logic.Active, "one dropout is not a clear");
            DepthTestSupport.Run(logic, DepthTestSupport.Flat(logic, 3f), 2, Vector3.zero, Quaternion.identity, scan);
            Assert.IsFalse(logic.Active, "three misses clear it");

            // Just beyond the enter limit: not started...
            float[] border = DepthTestSupport.Flat(logic, 1.05f);
            DepthTestSupport.Run(logic, border, 6, Vector3.zero, Quaternion.identity, scan);
            Assert.IsFalse(logic.Active);
            // ...but once active at 0.9 it stays through 1.05 (the exit margin).
            DepthTestSupport.Run(logic, close, 3, Vector3.zero, Quaternion.identity, scan);
            Assert.IsTrue(logic.Active);
            DepthTestSupport.Run(logic, border, 8, Vector3.zero, Quaternion.identity, scan);
            Assert.IsTrue(logic.Active, "1.05 m is inside the exit margin");
        }

        [Test]
        public void LowConfidenceCells_AreIgnored()
        {
            var logic = NewLogic();
            float[] close = DepthTestSupport.Flat(logic, 0.4f);
            float[] conf = new float[close.Length];
            for (int i = 0; i < 5; i++) logic.Process(close, conf, DepthTestSupport.Model, Vector3.zero, Quaternion.identity, null, null);
            Assert.IsFalse(logic.Active);
            for (int i = 0; i < conf.Length; i++) conf[i] = 0.9f;
            for (int i = 0; i < 3; i++) logic.Process(close, conf, DepthTestSupport.Model, Vector3.zero, Quaternion.identity, null, null);
            Assert.IsTrue(logic.Active);
        }

        [Test]
        public void InvalidDepth_IsNoHazard()
        {
            var logic = NewLogic();
            DepthTestSupport.Run(logic, DepthTestSupport.Flat(logic, 0f), 6, Vector3.zero, Quaternion.identity);
            Assert.IsFalse(logic.Active);
            logic.Process(null, null, DepthTestSupport.Model, Vector3.zero, Quaternion.identity, null, null); // must not throw
        }
    }
}
