using DiyVr.Room;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    public class DepthCropAndMemoryTests
    {
        private static DepthHazardLogic NewLogic() { return new DepthHazardLogic(DepthTestSupport.Cols, DepthTestSupport.Rows); }

        // ---- aspect crop ----

        [Test]
        public void Crop_EqualAspect_IsNoOp()
        {
            var k = new DepthCameraModel(500f, 500f, 320f, 180f, 640f, 360f);
            DepthCameraModel r = DepthCameraCrop.ForDepthImage(k, 160, 90);
            Assert.AreEqual(k.Width, r.Width); Assert.AreEqual(k.Height, r.Height);
            Assert.AreEqual(k.Cx, r.Cx); Assert.AreEqual(k.Cy, r.Cy);
            Assert.AreEqual(k.Fx, r.Fx); Assert.AreEqual(k.Fy, r.Fy);
        }

        [Test]
        public void Crop_FourByThreeCameraSixteenByNineDepth_CutsTopAndBottom()
        {
            var k = new DepthCameraModel(500f, 500f, 320f, 240f, 640f, 480f);
            DepthCameraModel r = DepthCameraCrop.ForDepthImage(k, 160, 90);
            Assert.AreEqual(640f, r.Width, 1e-3f);
            Assert.AreEqual(360f, r.Height, 1e-3f, "640 * 90 / 160");
            Assert.AreEqual(180f, r.Cy, 1e-3f, "120 px removed, 60 from the top");
            Assert.AreEqual(320f, r.Cx, 1e-3f);

            // Hand calculation: the top edge of the depth image is camera row 60, 180 px above the principal point:
            // tan(angle) = 180 / 500 = 0.36, angle = 19.80 degrees (not 25.6 degrees, which the full 4:3 image would give).
            Vector3 top = r.Ray(320f, 0f);
            Assert.AreEqual(19.80f, Mathf.Atan2(top.y, top.z) * Mathf.Rad2Deg, 0.01f);
            // And through the grid: the centre of the top cell (row 0 of 9) is at v = 20 of 360 -> y = 160 / 500.
            var logic = NewLogic();
            Vector3 cell = logic.CellLocalDirection(8, 0, new DepthCameraModel(r.Fx, r.Fy, r.Cx, r.Cy, r.Width, r.Height));
            Assert.AreEqual(0.32f / Mathf.Sqrt(1f + 0.32f * 0.32f + 0.04f * 0.04f), cell.y, 0.01f);
        }

        [Test]
        public void Crop_NarrowerDepth_CutsTheSides()
        {
            var k = new DepthCameraModel(900f, 900f, 640f, 360f, 1280f, 720f);
            DepthCameraModel r = DepthCameraCrop.ForDepthImage(k, 120, 90); // 4:3 inside 16:9
            Assert.AreEqual(960f, r.Width, 1e-3f);
            Assert.AreEqual(720f, r.Height, 1e-3f);
            Assert.AreEqual(480f, r.Cx, 1e-3f, "160 px removed from each side");
            Assert.AreEqual(360f, r.Cy, 1e-3f);
            // Left edge of the crop: 480 px left of the principal point.
            Vector3 left = r.Ray(0f, 360f);
            Assert.AreEqual(-480f / 900f, left.x, 1e-4f);
        }

        // ---- remembered hazards ----

        private static void Establish(DepthHazardLogic logic, IScanProbe scan)
        {
            DepthTestSupport.Run(logic, DepthTestSupport.Flat(logic, 0.45f), 3, Vector3.zero, Quaternion.identity, scan);
            Assert.IsTrue(logic.Active);
            Assert.IsFalse(logic.Remembered);
        }

        [Test]
        public void TurningAway_KeepsTheHazardForThreeSeconds_ThenClears()
        {
            var logic = NewLogic();
            Establish(logic, null);
            Quaternion away = Quaternion.Euler(0f, 90f, 0f);
            float[] far = DepthTestSupport.Flat(logic, 3f);
            DepthTestSupport.Run(logic, far, 10, Vector3.zero, away);
            Assert.IsTrue(logic.Active, "10 samples = 2 s: still remembered");
            Assert.IsTrue(logic.Remembered);
            Assert.Greater(Vector3.Dot(logic.Direction, Vector3.forward), 0.98f, "still points at where it was, in the world");
            DepthTestSupport.Run(logic, far, 6, Vector3.zero, away);
            Assert.IsFalse(logic.Active, "after 3 s it is forgotten");
            Assert.IsFalse(logic.Remembered);
        }

        [Test]
        public void WalkingWhileRemembered_UpdatesDirectionAndDistance()
        {
            var logic = NewLogic();
            var scan = new FakeScan();
            Establish(logic, scan);
            Vector3 hazard = logic.Position;
            Vector3 cam = new Vector3(1f, 0f, 0.45f);
            // Facing away (+x is the camera's forward after yaw 90; the hazard is to its left).
            DepthTestSupport.Run(logic, DepthTestSupport.Flat(logic, 3f), 2, cam, Quaternion.Euler(0f, 90f, 0f), scan);
            Assert.IsTrue(logic.Remembered);
            Assert.AreEqual(Vector3.Distance(cam, hazard), logic.Distance, 1e-3f);
            Assert.AreEqual(-1f, Vector3.Dot(logic.Direction, Vector3.right), 0.05f, "hazard is behind in -x");
        }

        [Test]
        public void WalkingFarAway_ClearsARememberedHazard()
        {
            var logic = NewLogic();
            Establish(logic, null);
            DepthTestSupport.Run(logic, DepthTestSupport.Flat(logic, 3f), 1, new Vector3(0f, 0f, -3f), Quaternion.Euler(0f, 180f, 0f));
            Assert.IsFalse(logic.Active);
        }

        [Test]
        public void LookingBackAtTheEmptyPlace_ClearsAfterClearSamples()
        {
            var logic = NewLogic();
            Establish(logic, null);
            float[] far = DepthTestSupport.Flat(logic, 3f);
            DepthTestSupport.Run(logic, far, 5, Vector3.zero, Quaternion.Euler(0f, 90f, 0f));
            Assert.IsTrue(logic.Remembered);
            DepthTestSupport.Run(logic, far, 2, Vector3.zero, Quaternion.identity);
            Assert.IsTrue(logic.Active, "two misses in view are not enough");
            Assert.IsFalse(logic.Remembered, "it is in view now, so it is not just remembered");
            DepthTestSupport.Run(logic, far, 1, Vector3.zero, Quaternion.identity);
            Assert.IsFalse(logic.Active, "gone from where it was: cleared");
        }

        [Test]
        public void SeenAgain_AfterTurningBack_ResetsTheMemory()
        {
            var logic = NewLogic();
            Establish(logic, null);
            DepthTestSupport.Run(logic, DepthTestSupport.Flat(logic, 3f), 8, Vector3.zero, Quaternion.Euler(0f, 90f, 0f));
            DepthTestSupport.Run(logic, DepthTestSupport.Flat(logic, 0.45f), 1, Vector3.zero, Quaternion.identity);
            Assert.IsTrue(logic.Active);
            Assert.IsFalse(logic.Remembered);
        }

        [Test]
        public void InCameraView_Basics()
        {
            DepthCameraModel k = DepthTestSupport.Model;
            Assert.IsTrue(DepthHazardLogic.InCameraView(k, Vector3.zero, Quaternion.identity, new Vector3(0f, 0f, 1f)));
            Assert.IsFalse(DepthHazardLogic.InCameraView(k, Vector3.zero, Quaternion.identity, new Vector3(0f, 0f, -1f)));
            Assert.IsFalse(DepthHazardLogic.InCameraView(k, Vector3.zero, Quaternion.identity, new Vector3(1f, 0f, 1f)), "45 degrees to the side");
            Assert.IsTrue(DepthHazardLogic.InCameraView(k, Vector3.zero, Quaternion.Euler(0f, 90f, 0f), new Vector3(1f, 0f, 0f)));
        }
    }
}
