using System.Diagnostics;
using System.IO;
using DiyVr.Room;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    public class PlayAreaTests
    {
        private static PlayArea BuildOk(SyntheticRoom room)
        {
            PlayAreaResult r = room.Build();
            Assert.IsTrue(r.Ok, r.Error);
            return r.Area;
        }

        [Test]
        public void BoxRoom_FindsFloorHeightAreaAndOutline()
        {
            PlayArea a = BuildOk(SyntheticRoom.BoxRoom(5f, 4f, 0.3f, 2.5f));
            Assert.AreEqual(0.3f, a.FloorY, 0.02f);
            Assert.AreEqual(20f, a.AreaSquareMeters, 2.5f);
            Assert.IsTrue(a.IsFree(2.5f, 2f));
            Assert.IsFalse(a.IsFree(-1f, 2f), "outside the room");
            Assert.IsFalse(a.IsFree(2.5f, 4.5f), "outside the room");
            Assert.IsFalse(a.IsFree(0.02f, 2f), "inside the wall cell");
            Assert.LessOrEqual(a.Outline.Length, 8, "a rectangle should simplify to a few corners");
            Assert.AreEqual(a.AreaSquareMeters, OutlineTracer.SignedArea(a.Outline), 1.5f);
            Assert.Greater(OutlineTracer.SignedArea(a.Outline), 0f, "outer outline runs counter-clockwise");
            Assert.AreEqual(1, a.Loops.Count);
        }

        [Test]
        public void BoxRoom_NearestBoundaryDistanceAndDirection()
        {
            PlayArea a = BuildOk(SyntheticRoom.BoxRoom(5f, 4f, 0f, 2.5f));
            float d;
            Vector2 dir;
            bool inside = a.Nearest(2.5f, 1f, out d, out dir); // 1 m from the z=0 wall
            Assert.IsTrue(inside);
            Assert.AreEqual(1f, d, 0.2f);
            Assert.AreEqual(-1f, dir.y, 0.05f);
            Assert.AreEqual(0f, dir.x, 0.05f);

            inside = a.Nearest(4.2f, 2f, out d, out dir); // 0.8 m from the x=5 wall
            Assert.IsTrue(inside);
            Assert.AreEqual(0.8f, d, 0.2f);
            Assert.AreEqual(1f, dir.x, 0.05f);

            inside = a.Nearest(-3f, 2f, out d, out dir);
            Assert.IsFalse(inside);
        }

        [Test]
        public void LShapedRoom_CutOutIsNotFreeAndOutlineHasSixCorners()
        {
            // 6 x 6 room with the 3 x 3 corner at x>3, z>3 missing.
            var r = new SyntheticRoom();
            r.Horizontal(0, 0, 6, 3, 0f);
            r.Horizontal(0, 3, 3, 6, 0f);
            r.Wall(0, 0, 6, 0, 0, 2.5f);
            r.Wall(6, 0, 6, 3, 0, 2.5f);
            r.Wall(6, 3, 3, 3, 0, 2.5f);
            r.Wall(3, 3, 3, 6, 0, 2.5f);
            r.Wall(3, 6, 0, 6, 0, 2.5f);
            r.Wall(0, 6, 0, 0, 0, 2.5f);
            PlayArea a = BuildOk(r);
            Assert.AreEqual(27f, a.AreaSquareMeters, 3.5f);
            Assert.IsTrue(a.IsFree(1.5f, 1.5f));
            Assert.IsTrue(a.IsFree(5f, 1.5f));
            Assert.IsTrue(a.IsFree(1.5f, 5f));
            Assert.IsFalse(a.IsFree(4.5f, 4.5f), "the missing corner");
            Assert.GreaterOrEqual(a.Outline.Length, 6);
            Assert.LessOrEqual(a.Outline.Length, 10);
            Assert.AreEqual(27f, OutlineTracer.SignedArea(a.Outline), 3.5f);
        }

        [Test]
        public void TableAndBed_AreObstaclesWithOwnLoops()
        {
            SyntheticRoom r = SyntheticRoom.BoxRoom(6f, 5f, 0f, 2.5f);
            r.Box(1f, 0.74f, 1f, 2.2f, 0.78f, 1.8f);  // table top on 4 thin legs
            r.Box(1f, 0f, 1f, 1.05f, 0.74f, 1.05f);
            r.Box(2.15f, 0f, 1f, 2.2f, 0.74f, 1.05f);
            r.Box(1f, 0f, 1.75f, 1.05f, 0.74f, 1.8f);
            r.Box(2.15f, 0f, 1.75f, 2.2f, 0.74f, 1.8f);
            r.Box(3.5f, 0f, 3f, 5.5f, 0.55f, 4f);       // bed
            PlayArea a = BuildOk(r);
            Assert.AreEqual(0f, a.FloorY, 0.03f, "the bed and table tops are not the floor");
            Assert.IsFalse(a.IsFree(1.6f, 1.4f), "under the table top: head height blocked");
            Assert.IsFalse(a.IsFree(4.5f, 3.5f), "on the bed");
            Assert.IsTrue(a.IsFree(3f, 2.5f));
            Assert.IsTrue(a.IsFree(0.8f, 4f));
            Assert.GreaterOrEqual(a.Loops.Count, 3, "outline + table + bed");
            float d;
            Vector2 dir;
            a.Nearest(4.5f, 2.2f, out d, out dir); // 0.8 m in front of the bed
            Assert.AreEqual(0.8f, d, 0.2f);
            Assert.AreEqual(1f, dir.y, 0.1f);
        }

        [Test]
        public void SmallFloorHole_IsFilled_BigHoleIsBlocked()
        {
            var r = new SyntheticRoom();
            r.Horizontal(0, 0, 6, 5, 0f, new Vector4(1.0f, 1.0f, 1.3f, 1.3f), new Vector4(3.5f, 2f, 5f, 3.5f));
            r.Wall(0, 0, 6, 0, 0, 2.5f);
            r.Wall(6, 0, 6, 5, 0, 2.5f);
            r.Wall(6, 5, 0, 5, 0, 2.5f);
            r.Wall(0, 5, 0, 0, 0, 2.5f);
            PlayArea a = BuildOk(r);
            Assert.IsTrue(a.IsFree(1.15f, 1.15f), "a 30 cm hole in the scan is just a gap in the scan");
            Assert.IsFalse(a.IsFree(4.2f, 2.7f), "a 1.5 m hole means no floor known there");
            Assert.IsTrue(a.IsFree(2f, 2.7f));
            Assert.GreaterOrEqual(a.Loops.Count, 2);
        }

        [Test]
        public void CeilingLampAndNoiseSpeck_DoNotBlock()
        {
            SyntheticRoom r = SyntheticRoom.BoxRoom(5f, 4f, 0f, 2.6f);
            r.Box(2f, 2.1f, 1.5f, 2.4f, 2.5f, 1.9f); // lamp, above head height
            // One tiny floating triangle (noise) at 1 m height.
            int i = r.Vertices.Count;
            r.Vertices.Add(new Vector3(3.54f, 1f, 2.54f));
            r.Vertices.Add(new Vector3(3.57f, 1f, 2.54f));
            r.Vertices.Add(new Vector3(3.54f, 1.03f, 2.57f));
            r.Indices.Add(i); r.Indices.Add(i + 1); r.Indices.Add(i + 2);
            PlayArea a = BuildOk(r);
            Assert.IsTrue(a.IsFree(2.2f, 1.7f), "lamp is overhead");
            Assert.IsTrue(a.IsFree(3.5f, 2.5f), "an isolated speck is noise");
            Assert.AreEqual(1, a.Loops.Count);
        }

        [Test]
        public void ThingsBelowStepHeight_AreWalkedOver()
        {
            SyntheticRoom r = SyntheticRoom.BoxRoom(5f, 4f, 0f, 2.5f);
            r.Box(2f, 0f, 1f, 3f, 0.08f, 3f); // a rug
            PlayArea a = BuildOk(r);
            Assert.IsTrue(a.IsFree(2.5f, 2f));
            Assert.AreEqual(1, a.Loops.Count);
        }

        [Test]
        public void Region_IsTheConnectedPartWithTheUser()
        {
            // Two rooms joined by nothing: a 5x4 and a separate 3x3.
            var r = new SyntheticRoom();
            r.Horizontal(0, 0, 5, 4, 0f);
            r.Wall(0, 0, 5, 0, 0, 2.5f); r.Wall(5, 0, 5, 4, 0, 2.5f); r.Wall(5, 4, 0, 4, 0, 2.5f); r.Wall(0, 4, 0, 0, 0, 2.5f);
            r.Horizontal(8, 0, 11, 3, 0f);
            r.Wall(8, 0, 11, 0, 0, 2.5f); r.Wall(11, 0, 11, 3, 0, 2.5f); r.Wall(11, 3, 8, 3, 0, 2.5f); r.Wall(8, 3, 8, 0, 0, 2.5f);
            Vector3[] v = r.V;
            int[] t = r.I;
            PlayArea largest = PlayAreaBuilder.Build(v, t).Area;
            Assert.IsTrue(largest.IsFree(2.5f, 2f));
            Assert.IsFalse(largest.IsFree(9.5f, 1.5f));
            PlayArea seeded = PlayAreaBuilder.Build(v, t, true, 9.5f, 1.5f).Area;
            Assert.IsTrue(seeded.IsFree(9.5f, 1.5f));
            Assert.IsFalse(seeded.IsFree(2.5f, 2f));
        }

        [Test]
        public void RandomFreePoint_IsAlwaysFreeAndRespectsMargin()
        {
            PlayArea a = BuildOk(SyntheticRoom.BoxRoom(5f, 4f, 0f, 2.5f));
            var rng = new System.Random(7);
            for (int i = 0; i < 200; i++)
            {
                Vector2 p;
                Assert.IsTrue(a.RandomFreePoint(rng, 0.5f, out p));
                Assert.IsTrue(a.IsFree(p.x, p.y, 0.5f));
                float d;
                Vector2 dir;
                a.Nearest(p.x, p.y, out d, out dir);
                Assert.GreaterOrEqual(d, 0.35f);
            }
            Vector2 none;
            Assert.IsFalse(a.RandomFreePoint(rng, 5f, out none), "no spot has 5 m of room");
        }

        [Test]
        public void NoFloorAtAll_GivesAReadableError()
        {
            var r = new SyntheticRoom();
            r.Wall(0, 0, 4, 0, 0, 2.5f);
            PlayAreaResult res = r.Build();
            Assert.IsFalse(res.Ok);
            Assert.IsNotEmpty(res.Error);
            Assert.IsFalse(PlayAreaBuilder.Build(new Vector3[0], new int[0]).Ok);
        }

        [Test]
        public void RotatedAlignment_QueriesFollowTheScan()
        {
            PlayArea a = BuildOk(SyntheticRoom.BoxRoom(5f, 4f, 0f, 2.5f));
            Matrix4x4 m = Matrix4x4.TRS(new Vector3(3f, 0.2f, -1f), Quaternion.Euler(0f, 37f, 0f), Vector3.one);
            var view = new PlayAreaView(a, m);
            Assert.AreEqual(0.2f, view.FloorY, 0.03f);

            Vector3 centreWorld = m.MultiplyPoint3x4(new Vector3(2.5f, 1.5f, 2f));
            Assert.IsTrue(view.IsFree(centreWorld));
            Assert.IsFalse(view.IsFree(m.MultiplyPoint3x4(new Vector3(-1f, 0f, 2f))));
            Assert.IsFalse(view.IsFree(new Vector3(3f, 0f, -1f) + new Vector3(-3f, 0f, 0f)), "outside the rotated room");

            float d;
            Vector3 dir;
            Assert.IsTrue(view.Nearest(m.MultiplyPoint3x4(new Vector3(2.5f, 0f, 1f)), out d, out dir));
            Assert.AreEqual(1f, d, 0.2f);
            Vector3 expected = m.MultiplyVector(new Vector3(0f, 0f, -1f)).normalized;
            Assert.AreEqual(1f, Vector3.Dot(dir, expected), 0.01f);
            Assert.AreEqual(0f, dir.y, 1e-5f);

            for (int i = 0; i < 100; i++)
            {
                Vector3 p;
                Assert.IsTrue(view.RandomFreePoint(out p, 0.3f));
                Assert.IsTrue(view.IsFree(p, 0.3f));
                Assert.AreEqual(view.FloorY, p.y, 1e-3f);
            }

            // Move the scan (aligned again): answers move with it.
            Matrix4x4 m2 = Matrix4x4.TRS(new Vector3(-4f, 0f, 2f), Quaternion.Euler(0f, 200f, 0f), Vector3.one);
            view.SetPlacement(m2);
            Assert.IsTrue(view.IsFree(m2.MultiplyPoint3x4(new Vector3(2.5f, 0f, 2f))));
            Assert.IsFalse(view.IsFree(centreWorld));
            Assert.AreEqual(a.Outline.Length, view.Outline.Length);
            for (int i = 0; i < view.Outline.Length; i++)
                Assert.AreEqual(m2.MultiplyPoint3x4(new Vector3(a.Outline[i].x, a.FloorY, a.Outline[i].y)).x, view.Outline[i].x, 1e-4f);
        }

        [Test]
        public void SaveAndLoad_GiveTheSameAnswers_AndWrongKeyIsRejected()
        {
            PlayArea a = BuildOk(SyntheticRoom.BoxRoom(5f, 4f, 0.1f, 2.5f));
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) a.Write(w, "key-1");
                ms.Position = 0;
                PlayArea b;
                using (var r = new BinaryReader(ms, System.Text.Encoding.UTF8, true)) b = PlayArea.Read(r, "key-1");
                Assert.IsNotNull(b);
                Assert.AreEqual(a.FloorY, b.FloorY);
                Assert.AreEqual(a.Outline.Length, b.Outline.Length);
                Assert.AreEqual(a.FreeCellCount, b.FreeCellCount);
                Assert.IsTrue(b.IsFree(2.5f, 2f));
                ms.Position = 0;
                using (var r = new BinaryReader(ms, System.Text.Encoding.UTF8, true)) Assert.IsNull(PlayArea.Read(r, "other"));
            }
            using (var ms = new MemoryStream(new byte[] { 1, 2, 3, 4, 5 }))
            using (var r = new BinaryReader(ms)) Assert.IsNull(PlayArea.Read(r, "key-1"));
        }

        [Test]
        public void Cache_SavesInAPrivateFolderAndKeyChangesWithTheFile()
        {
            string dir = Path.Combine(Path.GetTempPath(), "diyvr-boundary-test-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var cache = new PlayAreaCache(dir);
                PlayArea a = BuildOk(SyntheticRoom.BoxRoom(4f, 4f, 0f, 2.5f));
                string key = PlayAreaCache.KeyFor("room.glb", 1234, 99);
                Assert.IsNull(cache.TryLoad(key));
                Assert.IsTrue(cache.TrySave(key, a));
                PlayArea b = cache.TryLoad(key);
                Assert.IsNotNull(b);
                Assert.AreEqual(a.FreeCellCount, b.FreeCellCount);
                Assert.IsNull(cache.TryLoad(PlayAreaCache.KeyFor("room.glb", 1235, 99)), "a changed file is a new key");
                StringAssert.DoesNotContain("room", Path.GetFileName(cache.PathFor(key)), "file name does not reveal the scan name");
                Assert.AreNotEqual(PlayAreaCache.Hash("a"), PlayAreaCache.Hash("b"));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Test]
        public void BigScan_StaysFast()
        {
            // About 110k triangles: a 24 x 18 m hall with a ceiling, walls, and some furniture.
            SyntheticRoom r = SyntheticRoom.BoxRoom(24f, 18f, 0f, 3f, 0.1f);
            for (int i = 0; i < 6; i++) r.Box(3f + i * 3f, 0f, 5f, 4.5f + i * 3f, 0.8f, 7f);
            Assert.GreaterOrEqual(r.TriangleCount, 100000);
            Vector3[] v = r.V;
            int[] t = r.I;
            var sw = Stopwatch.StartNew();
            PlayAreaResult res = PlayAreaBuilder.Build(v, t);
            sw.Stop();
            Assert.IsTrue(res.Ok, res.Error);
            Assert.Less(sw.ElapsedMilliseconds, 8000, "worked out in " + sw.ElapsedMilliseconds + " ms");
            Assert.AreEqual(24f * 18f - 6f * 1.5f * 2f, res.Area.AreaSquareMeters, 30f);
        }

        [Test]
        public void Tracer_GivesOuterLoopCounterClockwiseAndHolesClockwise()
        {
            // A 5 x 5 block of free cells with one blocked cell in the middle (1 m cells).
            var region = new bool[7 * 7];
            for (int z = 1; z <= 5; z++) for (int x = 1; x <= 5; x++) region[z * 7 + x] = true;
            region[3 * 7 + 3] = false;
            var loops = OutlineTracer.Trace(region, 7, 7, 1f, 0f, 0f);
            Assert.AreEqual(2, loops.Count);
            Assert.AreEqual(25f, OutlineTracer.SignedArea(loops[0]), 0.01f);
            Assert.AreEqual(-1f, OutlineTracer.SignedArea(loops[1]), 0.01f);
        }
    }
}
