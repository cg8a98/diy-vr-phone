using DiyVr.Room;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    public class BoundaryDisplayTests
    {
        [Test]
        public void Fade_IsZeroFar_StrongerWhenCloser_AndCapped()
        {
            Assert.AreEqual(0f, BoundaryFade.Alpha(BoundaryFade.StartDistance));
            Assert.AreEqual(0f, BoundaryFade.Alpha(2f));
            Assert.AreEqual(0f, BoundaryFade.Alpha(float.PositiveInfinity));
            Assert.AreEqual(0f, BoundaryFade.Alpha(float.NaN));
            Assert.AreEqual(BoundaryFade.MaxAlpha, BoundaryFade.Alpha(0.05f), 1e-5f);
            float last = 0f;
            for (float d = 0.59f; d >= 0.1f; d -= 0.01f)
            {
                float a = BoundaryFade.Alpha(d);
                Assert.GreaterOrEqual(a, last - 1e-6f, "never fades out as you get closer");
                last = a;
            }
            Assert.Greater(BoundaryFade.Alpha(0.3f), BoundaryFade.Alpha(0.5f));
            Assert.Greater(BoundaryFade.Alpha(0.5f), 0f);
            Assert.Less(BoundaryFade.MaxAlpha, 1f, "the wall stays see-through");
        }

        private static PlayArea Room()
        {
            return SyntheticRoom.BoxRoom(5f, 4f, 0f, 2.5f).Build().Area;
        }

        [Test]
        public void WallMesh_IsHiddenInTheMiddleAndShowsNearAWall()
        {
            PlayArea area = Room();
            BoundaryWallMesh wall = BoundaryWallMesh.Build(area);
            Assert.Greater(wall.Vertices.Length, 0);
            Assert.AreEqual(wall.Vertices.Length, wall.Uvs.Length);
            Assert.AreEqual(0, wall.Vertices.Length % 4);
            Assert.AreEqual(0, wall.Triangles.Length % 6);

            var colors = new Color32[wall.Vertices.Length];
            var probes = new Vector2[1];

            probes[0] = new Vector2(2.5f, 2f); // middle of the room, 2 m from the nearest wall
            Assert.IsFalse(wall.FillColors(colors, probes, 1));
            for (int i = 0; i < colors.Length; i++) Assert.AreEqual(0, colors[i].a);

            probes[0] = new Vector2(2.5f, 0.45f); // 0.4 m from the wall at z=0
            Assert.IsTrue(wall.FillColors(colors, probes, 1));
            int shown = 0, hidden = 0;
            byte strongest = 0;
            for (int i = 0; i < colors.Length; i++)
            {
                if (colors[i].a > 0) shown++; else hidden++;
                if (colors[i].a > strongest) strongest = colors[i].a;
            }
            Assert.Greater(shown, 0);
            Assert.Greater(hidden, shown, "only the part of the wall near you shows");

            byte nearStrongest = strongest;
            probes[0] = new Vector2(2.5f, 0.2f);
            wall.FillColors(colors, probes, 1);
            strongest = 0;
            for (int i = 0; i < colors.Length; i++) if (colors[i].a > strongest) strongest = colors[i].a;
            Assert.Greater(strongest, nearStrongest, "stronger as you get closer");

            Assert.IsFalse(wall.FillColors(colors, probes, 0), "no head and no hand: nothing shows");
        }

        [Test]
        public void Visuals_BuildOnTheDefaultLayerAndSwitchWithTheFade()
        {
            PlayArea area = Room();
            var parent = new GameObject("test parent");
            BoundaryVisuals v = null;
            try
            {
                v = BoundaryVisuals.Create(area, parent.transform);
                Assert.IsNotNull(v);
                Assert.AreEqual(0, v.WallObject.layer, "default layer so both eye cameras draw it");
                var renderer = v.WallObject.GetComponent<MeshRenderer>();
                Assert.IsNotNull(renderer);
                Assert.AreEqual(BoundaryVisuals.ShaderName, renderer.sharedMaterial.shader.name);
                Assert.IsFalse(renderer.enabled, "nothing drawn until something is near");

                var probes = new[] { new Vector2(2.5f, 2f) };
                v.Update(true, probes, 1);
                Assert.IsFalse(renderer.enabled, "hidden in the middle of the room");
                probes[0] = new Vector2(0.4f, 2f);
                v.Update(true, probes, 1);
                Assert.IsTrue(renderer.enabled, "visible near a wall");
                v.Update(false, probes, 1);
                Assert.IsFalse(renderer.enabled, "switched off");
            }
            finally
            {
                if (v != null) v.Destroy();
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void ColliderObjects_AreOnTheirOwnLayerAndRaycastsHitThem()
        {
            // A 4 x 4 floor quad one metre below the origin, as the "scan".
            var scan = new GameObject("test scan");
            var mesh = new Mesh();
            mesh.vertices = new[] { new Vector3(-2, -1, -2), new Vector3(2, -1, -2), new Vector3(2, -1, 2), new Vector3(-2, -1, 2) };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 }; // both faces
            scan.AddComponent<MeshFilter>().sharedMesh = mesh;
            scan.AddComponent<MeshRenderer>();
            GameObject root = ScanColliders.CreateRoot();
            ScanColliders.Bake bake = null;
            try
            {
                int unreadable;
                var parts = ScanColliders.FindParts(scan, out unreadable);
                Assert.AreEqual(1, parts.Count);
                Assert.AreEqual(0, unreadable);
                Vector3[] verts;
                int[] idx;
                ScanColliders.Flatten(parts, out verts, out idx);
                Assert.AreEqual(4, verts.Length);
                Assert.AreEqual(12, idx.Length);

                bake = ScanColliders.StartBake(parts);
                bake.Finish();
                bake.Finish(); // twice is fine
                MeshCollider c = ScanColliders.AddCollider(root, parts[0]);
                Assert.AreEqual(ScanColliders.Layer, c.gameObject.layer);
                Physics.SyncTransforms();
                RaycastHit hit;
                Assert.IsTrue(Physics.Raycast(new Ray(Vector3.zero, Vector3.down), out hit, 10f, ScanColliders.LayerMask));
                Assert.AreEqual(1f, hit.distance, 0.01f);
                Assert.IsFalse(Physics.Raycast(new Ray(Vector3.zero, Vector3.down), 10f, ~ScanColliders.LayerMask), "only on the scan layer");
            }
            finally
            {
                if (bake != null) bake.Finish();
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(scan);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void PublicApi_AnswersNotReadyWithoutAScan()
        {
            Assert.IsFalse(RoomBoundary.IsReady);
            Assert.IsFalse(RoomBoundary.IsFree(Vector3.zero));
            float d;
            Vector3 dir;
            Assert.IsFalse(RoomBoundary.NearestBoundary(Vector3.zero, out d, out dir));
            Assert.IsTrue(float.IsPositiveInfinity(d));
            Vector3 p;
            Assert.IsFalse(RoomBoundary.RandomFreePoint(out p));
            RaycastHit hit;
            Assert.IsFalse(RoomBoundary.Raycast(new Ray(Vector3.zero, Vector3.down), out hit));
            Assert.AreEqual(0, RoomBoundary.Outline.Length);
            Assert.AreEqual(ScanColliders.Layer, RoomBoundary.ColliderLayer);
            StringAssert.StartsWith("Boundary", RoomBoundary.Status);
            bool before = RoomBoundary.IsOn;
            RoomBoundary.SetOn(false);
            RoomBoundary.ReloadSettings();
            Assert.IsFalse(RoomBoundary.IsOn, "the switch is remembered");
            Assert.AreEqual("OFF, no wall", RoomBoundary.TileStatus);
            PlayerPrefs.DeleteKey("diyvr.boundary.on");
            RoomBoundary.ReloadSettings();
            Assert.IsTrue(RoomBoundary.IsOn, "default on");
            StringAssert.StartsWith("On", RoomBoundary.TileStatus);
            RoomBoundary.SetOn(before);
            Assert.AreNotEqual(before, RoomBoundary.Toggle());
            RoomBoundary.SetOn(before);
        }
    }
}
