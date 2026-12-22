using DiyVr.Core;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    public class ControllerModalTests
    {
        private sealed class Window : IKeepsHomeMenuReachable { }

        [Test]
        public void TwoOwnersOverlappingInEveryOrderEndWithNobody()
        {
            var a = new object();
            var b = new object();
            // Every order of take a, take b, release a, release b where each take comes before its release.
            foreach (string order in new[] { "ABab", "ABba", "AaBb", "BAab", "BAba", "BbAa" })
            {
                bool hasA = false, hasB = false;
                foreach (char step in order)
                {
                    if (step == 'A') { ControllerModal.Take(a); hasA = true; }
                    if (step == 'B') { ControllerModal.Take(b); hasB = true; }
                    if (step == 'a') { ControllerModal.Release(a); hasA = false; }
                    if (step == 'b') { ControllerModal.Release(b); hasB = false; }
                    Assert.AreEqual(hasA || hasB, ControllerModal.IsOpen, order);
                    Assert.AreEqual(hasA, ControllerModal.IsOwnedBy(a), order);
                    Assert.AreEqual(hasB, ControllerModal.IsOwnedBy(b), order);
                    Assert.AreEqual(hasB, ControllerModal.IsOwnedByOther(a), order);
                }
                Assert.IsFalse(ControllerModal.IsOpen, order);
            }
        }

        [Test]
        public void ReleasingTwiceOrWithoutOwningAndTakingTwiceAreHarmless()
        {
            var a = new object();
            var b = new object();
            ControllerModal.Release(a);
            ControllerModal.Take(null);
            ControllerModal.Take(a);
            ControllerModal.Take(a);
            ControllerModal.Release(b);
            Assert.IsTrue(ControllerModal.IsOwnedBy(a));
            ControllerModal.Release(a);
            ControllerModal.Release(a);
            Assert.IsFalse(ControllerModal.IsOpen);
        }

        [Test]
        public void ADestroyedUnityOwnerDoesNotCount()
        {
            var go = new GameObject("owner");
            ControllerModal.Take(go);
            Assert.IsTrue(ControllerModal.IsOpen);
            Object.DestroyImmediate(go);
            Assert.IsFalse(ControllerModal.IsOwnedBy(go));
            Assert.IsFalse(ControllerModal.IsOpen);
        }

        [Test]
        public void OnlyAWindowLeavesTheHomeMenuReachable()
        {
            var window = new Window();
            var other = new object();
            ControllerModal.Take(window);
            Assert.IsFalse(ControllerModal.BlocksHomeMenu);
            ControllerModal.Take(other);
            Assert.IsTrue(ControllerModal.BlocksHomeMenu);
            ControllerModal.Release(other);
            ControllerModal.Release(window);
        }
    }
}
