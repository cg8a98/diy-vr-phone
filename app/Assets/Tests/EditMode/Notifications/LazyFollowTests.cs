using DiyVr.Notifications;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    public class LazyFollowTests
    {
        [Test]
        public void SmallHeadTurn_LeavesPanelWhereItIs()
        {
            Quaternion panel = Quaternion.identity;
            Quaternion head = Quaternion.Euler(0f, LazyFollow.DeadZoneDegrees - 1f, 0f);
            Quaternion next = LazyFollow.Step(panel, head, 0.1f);
            Assert.AreEqual(0f, Quaternion.Angle(panel, next), 1e-4f);
        }

        [Test]
        public void BigHeadTurn_PanelMovesTowardsButNotInstantly()
        {
            Quaternion head = Quaternion.Euler(0f, 90f, 0f);
            Quaternion next = LazyFollow.Step(Quaternion.identity, head, 0.016f);
            float moved = Quaternion.Angle(Quaternion.identity, next);
            Assert.Greater(moved, 0.1f);
            Assert.Less(moved, 20f);
        }

        [Test]
        public void KeepsFollowingUntilInsideTheDeadZone()
        {
            Quaternion head = Quaternion.Euler(0f, 60f, 0f);
            Quaternion p = Quaternion.identity;
            for (int i = 0; i < 600; i++) p = LazyFollow.Step(p, head, 0.016f);
            Assert.LessOrEqual(Quaternion.Angle(p, head), LazyFollow.DeadZoneDegrees + 0.5f);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, p), 40f);
        }

        [Test]
        public void SameResultForDifferentFrameRates()
        {
            Quaternion head = Quaternion.Euler(0f, 80f, 0f);
            Quaternion a = Quaternion.identity, b = Quaternion.identity;
            for (int i = 0; i < 30; i++) a = LazyFollow.Step(a, head, 1f / 30f);
            for (int i = 0; i < 60; i++) b = LazyFollow.Step(b, head, 1f / 60f);
            Assert.AreEqual(0f, Quaternion.Angle(a, b), 2f);
        }

        [Test]
        public void Level_RemovesRoll()
        {
            Quaternion rolled = Quaternion.Euler(10f, 30f, 45f);
            Quaternion level = LazyFollow.Level(rolled);
            Vector3 right = level * Vector3.right;
            Assert.AreEqual(0f, right.y, 1e-4f);
            Assert.AreEqual(0f, Vector3.Angle(rolled * Vector3.forward, level * Vector3.forward), 1e-3f);
        }
    }
}
