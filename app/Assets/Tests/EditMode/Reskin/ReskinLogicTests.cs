using System.Collections.Generic;
using DiyVr.Room;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    public class ReskinLogicTests
    {
        private static FloorPointSource Grid(float roomX, float roomZ, int seed, float floorY = 0f)
        {
            var rng = new System.Random(seed);
            return (out Vector3 p) =>
            {
                p = new Vector3((float)rng.NextDouble() * roomX, floorY, (float)rng.NextDouble() * roomZ);
                return true;
            };
        }

        [Test]
        public void Plan_GivesEightSpacedPointsAtTheRightHeight()
        {
            List<Vector3> pts = CollectiblePlanner.Plan(Grid(5f, 4f, 1, 0.1f), 42);
            Assert.AreEqual(8, pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                Assert.GreaterOrEqual(pts[i].y, 0.1f + 1.0f - 1e-4f);
                Assert.LessOrEqual(pts[i].y, 0.1f + 1.4f + 1e-4f);
                for (int k = i + 1; k < pts.Count; k++)
                {
                    float dx = pts[i].x - pts[k].x, dz = pts[i].z - pts[k].z;
                    Assert.GreaterOrEqual(Mathf.Sqrt(dx * dx + dz * dz), 0.8f - 1e-4f);
                }
            }
        }

        [Test]
        public void Plan_IsDeterministicForTheSameSeedAndSource()
        {
            List<Vector3> a = CollectiblePlanner.Plan(Grid(5f, 4f, 7), 5);
            List<Vector3> b = CollectiblePlanner.Plan(Grid(5f, 4f, 7), 5);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) Assert.AreEqual(a[i], b[i]);
            List<Vector3> c = CollectiblePlanner.Plan(Grid(5f, 4f, 7), 6);
            bool different = false;
            for (int i = 0; i < a.Count; i++) if (a[i].y != c[i].y) different = true;
            Assert.IsTrue(different, "another seed gives other heights");
        }

        [Test]
        public void Plan_SmallRoomGivesFewerPoints()
        {
            List<Vector3> pts = CollectiblePlanner.Plan(Grid(0.9f, 0.9f, 3), 1);
            Assert.Greater(pts.Count, 0);
            Assert.Less(pts.Count, 8);
            for (int i = 0; i < pts.Count; i++)
                for (int k = i + 1; k < pts.Count; k++)
                {
                    float dx = pts[i].x - pts[k].x, dz = pts[i].z - pts[k].z;
                    Assert.GreaterOrEqual(Mathf.Sqrt(dx * dx + dz * dz), 0.44f, "never closer than the smallest spacing");
                }
        }

        [Test]
        public void Plan_NoFreeSpotGivesNothing()
        {
            Assert.AreEqual(0, CollectiblePlanner.Plan((out Vector3 p) => { p = Vector3.zero; return false; }, 1).Count);
            Assert.AreEqual(0, CollectiblePlanner.Plan(null, 1).Count);
        }

        [Test]
        public void Game_CollectsWithinRadiusOnly()
        {
            var g = new ReskinGame();
            Assert.IsTrue(g.Start(new[] { new Vector3(0, 1, 0), new Vector3(3, 1, 0) }));
            var actors = new[] { new Vector3(0.3f, 1f, 0f) };
            var seen = new List<int>();
            g.Collected += seen.Add;
            Assert.AreEqual(1, g.Tick(0.1f, actors, 1, false));
            Assert.AreEqual(1, g.CollectedCount);
            Assert.AreEqual(new List<int> { 0 }, seen);
            Assert.AreEqual(0, g.Tick(0.1f, actors, 1, false), "already collected");
            actors[0] = new Vector3(0.4f, 1f, 0f);
            Assert.AreEqual(0, g.Tick(0.1f, new[] { new Vector3(3.4f, 1f, 0f) }, 1, false), "36 cm is out of reach");
            Assert.AreEqual("1/2 collected", g.Describe());
        }

        [Test]
        public void Game_HandAndHeadBothCollect_FinishesAndStopsTheClock()
        {
            var g = new ReskinGame();
            g.Start(new[] { new Vector3(0, 1, 0), new Vector3(2, 1, 0) });
            var actors = new[] { new Vector3(0, 1.6f, 0), new Vector3(2.1f, 1f, 0) }; // head far above, hand near the second
            g.Tick(1f, actors, 2, false);
            Assert.AreEqual(1, g.CollectedCount);
            actors[0] = new Vector3(0.1f, 1f, 0f);
            g.Tick(2f, actors, 2, false);
            Assert.AreEqual(ReskinState.Finished, g.State);
            Assert.AreEqual(3f, g.Elapsed, 1e-4f);
            g.Tick(5f, actors, 2, false);
            Assert.AreEqual(3f, g.Elapsed, 1e-4f, "time stops at the end");
            Assert.AreEqual("Done: 2/2 in 0:03", g.Describe());
        }

        [Test]
        public void Game_PausedNeitherCollectsNorCountsTime()
        {
            var g = new ReskinGame();
            g.Start(new[] { Vector3.zero });
            Assert.AreEqual(0, g.Tick(4f, new[] { Vector3.zero }, 1, true));
            Assert.AreEqual(0f, g.Elapsed);
            Assert.AreEqual(ReskinState.Running, g.State);
        }

        [Test]
        public void Game_StartWithNothingFailsAndStopResets()
        {
            var g = new ReskinGame();
            Assert.IsFalse(g.Start(new List<Vector3>()));
            Assert.AreEqual(ReskinState.Off, g.State);
            g.Start(new[] { Vector3.zero });
            g.Stop();
            Assert.AreEqual(ReskinState.Off, g.State);
            Assert.AreEqual(0, g.Total);
        }

        [Test]
        public void FormatTime_MinutesAndSeconds()
        {
            Assert.AreEqual("0:00", ReskinGame.FormatTime(0f));
            Assert.AreEqual("1:12", ReskinGame.FormatTime(72.2f));
            Assert.AreEqual("10:05", ReskinGame.FormatTime(605f));
        }

        [Test]
        public void Themes_CycleAndWrap()
        {
            Assert.AreEqual(2, ReskinTheme.Count);
            Assert.AreEqual(1, ReskinTheme.Next(0));
            Assert.AreEqual(0, ReskinTheme.Next(1));
            Assert.AreEqual(ReskinTheme.Get(1), ReskinTheme.Get(-1));
            Assert.AreNotEqual(ReskinTheme.Get(0).Name, ReskinTheme.Get(1).Name);
        }

        [Test]
        public void PopScale_GrowsThenShrinksToZero()
        {
            Assert.AreEqual(1f, ReskinScene.PopScale(0f), 1e-4f);
            Assert.AreEqual(1.8f, ReskinScene.PopScale(0.3f), 1e-4f);
            Assert.AreEqual(0f, ReskinScene.PopScale(1f), 1e-4f);
            Assert.Less(ReskinScene.PopScale(0.8f), ReskinScene.PopScale(0.5f));
        }

        [Test]
        public void RoomReskin_WithoutAControllerSaysLoadAScanAndDoesNothing()
        {
            Assert.IsFalse(RoomReskin.IsOn);
            Assert.AreEqual("Load and align a scan first", RoomReskin.Status);
            RoomReskin.Toggle();
            Assert.IsFalse(RoomReskin.IsOn);
            int before = RoomReskin.ThemeIndex;
            RoomReskin.NextTheme();
            Assert.AreNotEqual(before, RoomReskin.ThemeIndex);
            RoomReskin.NextTheme();
            Assert.AreEqual(before, RoomReskin.ThemeIndex);
        }
    }
}
