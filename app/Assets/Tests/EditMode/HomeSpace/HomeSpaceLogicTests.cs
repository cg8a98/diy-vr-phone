using System;
using System.Collections.Generic;
using System.IO;
using DiyVr.HomeSpaceFeature;
using DiyVr.Notifications;
using DiyVr.Room;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.HomeSpaceFeature
{
    public class HomeLayoutTests
    {
        private static void AreClose(Vector3 a, Vector3 b) { Assert.Less((a - b).magnitude, 0.001f, a + " vs " + b); }

        [Test]
        public void HeadRelativePose_FollowsWhereTheHeadIsAtTheNextOpening()
        {
            var item = new LayoutItem();
            var first = new RoomPose(new Vector3(1f, 1.5f, 0f), 90f);
            item.Capture(new Vector3(3f, 1.5f, 0f), 90f, first, null); // 2 m straight ahead

            Vector3 p; float yaw;
            var second = new RoomPose(new Vector3(0f, 1.2f, 0f), 0f);
            Assert.IsTrue(item.TryResolve(second, null, out p, out yaw));
            AreClose(new Vector3(0f, 1.2f, 2f), p);
            Assert.AreEqual(0f, Mathf.DeltaAngle(0f, yaw), 0.001f);
        }

        [Test]
        public void RoomRelativePose_StaysAtTheSameRealPlace()
        {
            var room1 = new RoomPose(new Vector3(1f, 0f, 1f), 0f);
            var item = new LayoutItem();
            item.Capture(new Vector3(2f, 1f, 1f), 30f, new RoomPose(Vector3.zero, 0f), room1);
            Assert.IsTrue(item.hasRoom);

            // Next session the same real room has another origin and heading in world space.
            var room2 = new RoomPose(new Vector3(0f, 0f, 0f), 90f);
            Vector3 p; float yaw;
            Assert.IsTrue(item.TryResolve(new RoomPose(new Vector3(9f, 9f, 9f), 45f), room2, out p, out yaw));
            AreClose(room2.RoomToWorld(new Vector3(1f, 1f, 0f)), p);
            Assert.AreEqual(0f, Mathf.DeltaAngle(120f, yaw), 0.001f);
        }

        [Test]
        public void MovingWithoutARoomFrame_DropsTheOldRoomPose()
        {
            var item = new LayoutItem();
            var anchor = new RoomPose(Vector3.zero, 0f);
            item.Capture(Vector3.forward, 0f, anchor, anchor);
            item.Capture(Vector3.right, 0f, anchor, null);
            Assert.IsFalse(item.hasRoom);
        }

        [Test]
        public void SavedAndLoadedAgain()
        {
            string path = Path.Combine(Application.temporaryCachePath, "home-space-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var layout = new HomeLayout();
                var item = layout.GetOrAdd("com.example.one");
                item.width = 1.8f;
                item.Capture(new Vector3(0.5f, 0f, 2f), 14f, new RoomPose(Vector3.zero, 0f), null);
                layout.info.Capture(new Vector3(-1f, 1f, 1f), -20f, new RoomPose(Vector3.zero, 0f), null);
                Assert.IsTrue(layout.Save(path));
                Assert.IsTrue(layout.Save(path), "saving over an existing file");

                HomeLayout loaded = HomeLayout.Load(path);
                Assert.AreEqual(1, loaded.windows.Count);
                Assert.AreEqual("com.example.one", loaded.windows[0].package);
                Assert.AreEqual(1.8f, loaded.windows[0].width, 0.001f);
                AreClose(new Vector3(0.5f, 0f, 2f), loaded.windows[0].headPos);
                Assert.IsTrue(loaded.info.IsSet);
                Assert.IsFalse(loaded.notifications.IsSet);
            }
            finally { File.Delete(path); }
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("not json {")]
        [TestCase("{}")]
        [TestCase("{\"version\":0,\"windows\":[{\"package\":\"a.b\"}]}")]
        [TestCase("{\"version\":99,\"windows\":[{\"package\":\"a.b\"}]}")]
        public void CorruptOrOtherVersionFiles_GiveAnEmptyLayout(string json)
        {
            HomeLayout layout = HomeLayout.FromJson(json);
            Assert.AreEqual(0, layout.windows.Count);
            Assert.IsFalse(layout.info.IsSet);
            Assert.AreEqual(HomeLayout.CurrentVersion, layout.version);
        }

        [Test]
        public void BrokenEntries_AreDropped()
        {
            HomeLayout layout = HomeLayout.FromJson("{\"version\":1,\"windows\":[{\"package\":\"\"},{\"package\":\"a.b\"},{\"package\":\"a.b\"},"
                + "{\"package\":\"c.d\",\"headPos\":{\"x\":1e30,\"y\":0,\"z\":0}},{\"package\":\"e.f\"},{\"package\":\"g.h\"},{\"package\":\"i.j\"}]}");
            Assert.AreEqual(3, layout.windows.Count);
            Assert.AreEqual("a.b", layout.windows[0].package);
            Assert.AreEqual("e.f", layout.windows[1].package);
        }

        [Test]
        public void DefaultPanels_SitAboveTheWindowRow_AndDoNotOverlap()
        {
            var anchor = new RoomPose(Vector3.zero, 0f);
            float infoHeight = 1f, noteHeight = 1f; // upper bound, checked against the real panels in the scene test
            Rect a = Angles(anchor, HomeSpacePlacement.InfoYaw, InfoPanel.Width * HomeSpacePlacement.Scale, infoHeight);
            Rect b = Angles(anchor, HomeSpacePlacement.NotificationYaw, NotificationPanel.Width * HomeSpacePlacement.Scale, noteHeight);
            // Highest a default window slot reaches: the largest size, 2 m away, centre 5 cm below the eyes.
            float windowTop = Mathf.Atan((1.8f * 800f / 1280f * 0.5f - 0.05f) / 2f) * Mathf.Rad2Deg;
            Assert.Greater(a.yMin, windowTop);
            Assert.Greater(b.yMin, windowTop);
            Assert.Less(a.xMax, b.xMin, "info is left of notifications");
            Assert.Less(a.xMax, 0f);
            Assert.Greater(b.xMin, 0f);
        }

        // x = azimuth range, y = elevation range of the panel's corners, degrees.
        private static Rect Angles(RoomPose anchor, float yawOffset, float width, float height)
        {
            Vector3 top; float yaw, pitch;
            HomeSpacePlacement.Default(anchor, yawOffset, height, out top, out yaw, out pitch);
            Quaternion r = Quaternion.Euler(pitch, yaw, 0f);
            float xMin = 999f, xMax = -999f, yMin = 999f, yMax = -999f;
            for (int i = 0; i < 4; i++)
            {
                Vector3 c = top + r * new Vector3((i % 2 == 0 ? -0.5f : 0.5f) * width, i < 2 ? 0f : -height, 0f);
                float az = Mathf.Atan2(c.x, c.z) * Mathf.Rad2Deg;
                float el = Mathf.Atan2(c.y, new Vector2(c.x, c.z).magnitude) * Mathf.Rad2Deg;
                xMin = Mathf.Min(xMin, az); xMax = Mathf.Max(xMax, az);
                yMin = Mathf.Min(yMin, el); yMax = Mathf.Max(yMax, el);
            }
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        [Test]
        public void FollowingPanel_KeepsItsMoveButtonWhereTheHeadLooks()
        {
            var grip = new Vector3(0.2f, -0.6f, 0f);
            Vector3 p; float yaw, pitch;
            Vector3 forward = new Vector3(1f, 0.3f, 0f).normalized;
            HomeSpacePlacement.Follow(Vector3.zero, forward, 1.9f, grip, out p, out yaw, out pitch);
            AreClose(forward * 1.9f, p + Quaternion.Euler(pitch, yaw, 0f) * grip);
        }
    }

    public class RestoreQueueTests
    {
        private static RestoreQueue Queue()
        {
            var q = new RestoreQueue();
            q.Start(new[] { "a.a", "b.b" }, 0f);
            return q;
        }

        [Test]
        public void OneAtATime_TheNextAfterLiveOrFailed()
        {
            RestoreQueue q = Queue();
            Assert.AreEqual("a.a", q.Tick(0f, true, false, RestorePhase.Missing));
            Assert.IsNull(q.Tick(1f, true, false, RestorePhase.Pending));
            Assert.AreEqual("b.b", q.Tick(2f, true, false, RestorePhase.Settled));
            Assert.IsNull(q.Tick(3f, true, false, RestorePhase.Settled));
            Assert.IsFalse(q.IsActive);
        }

        [Test]
        public void NotReady_BlocksAfterTheGrace_AndNeverRetriesByItself()
        {
            RestoreQueue q = Queue();
            Assert.IsNull(q.Tick(1f, false, false, RestorePhase.Missing));
            Assert.IsFalse(q.IsBlocked);
            Assert.IsNull(q.Tick(RestoreQueue.GraceSeconds + 1f, false, false, RestorePhase.Missing));
            Assert.IsTrue(q.IsBlocked);
            Assert.IsNull(q.Tick(100f, true, false, RestorePhase.Missing), "ready again, but not asked");
            Assert.IsFalse(q.BringBack(false, 101f));
            Assert.IsTrue(q.IsBlocked);
            Assert.IsTrue(q.BringBack(true, 102f));
            Assert.AreEqual("a.a", q.Tick(102f, true, false, RestorePhase.Missing));
        }

        [Test]
        public void Hold_OpensNothing_AndRemoveForgets()
        {
            RestoreQueue q = Queue();
            Assert.IsNull(q.Tick(0f, true, true, RestorePhase.Missing));
            q.Remove("a.a");
            Assert.AreEqual("b.b", q.Tick(0f, true, false, RestorePhase.Missing));
        }
    }

    public class HomeSpaceTextTests
    {
        private static List<NotificationItem> Items()
        {
            return new List<NotificationItem>
            {
                new NotificationItem { Key = "1", AppName = "Chat", Title = "Sam", Text = "Lunch?", TimeMs = 13L * 3600000L },
                new NotificationItem { Key = "2", AppName = "Bank", Hidden = true, Title = "secret", TimeMs = 0 },
            };
        }

        [Test]
        public void Rows_ShowText_UnlessHidden()
        {
            var rows = HomeSpaceText.Rows(Items(), false, 3, TimeZoneInfo.Utc);
            Assert.AreEqual("13:00  Chat", rows[0].Header);
            Assert.AreEqual("Sam: Lunch?", rows[0].Body);
            Assert.AreEqual("New notification", rows[1].Body);
        }

        [Test]
        public void HideMessageText_ShowsOnlyTheApp()
        {
            foreach (var row in HomeSpaceText.Rows(Items(), true, 3, TimeZoneInfo.Utc))
            {
                Assert.AreEqual("New notification", row.Body);
                StringAssert.DoesNotContain("Sam", row.Header);
            }
        }

        [Test]
        public void BatteryAndProblemLines()
        {
            Assert.AreEqual("Battery 82%, charging", HomeSpaceText.Battery(0.82f, BatteryStatus.Charging));
            Assert.AreEqual("Battery 5%", HomeSpaceText.Battery(0.05f, BatteryStatus.Discharging));
            Assert.AreEqual("Battery: not known", HomeSpaceText.Battery(-1f, BatteryStatus.Unknown));
            Assert.IsNotNull(HomeSpaceText.Problem(true, true, false));
            Assert.IsNotNull(HomeSpaceText.Problem(true, false, false));
            Assert.IsNull(HomeSpaceText.Problem(true, true, true));
        }

        [Test]
        public void Backdrop_IsOpaque_AndAFewHundredTriangles()
        {
            Mesh sky = HomeSpaceBackdrop.SkyMesh(), floor = HomeSpaceBackdrop.FloorMesh();
            try
            {
                Assert.LessOrEqual((sky.triangles.Length + floor.triangles.Length) / 3, 500);
                foreach (var c in sky.colors) Assert.AreEqual(1f, c.a);
                foreach (var c in floor.colors) Assert.AreEqual(1f, c.a);
            }
            finally { UnityEngine.Object.DestroyImmediate(sky); UnityEngine.Object.DestroyImmediate(floor); }
        }
    }
}
