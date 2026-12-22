using System;
using System.Collections.Generic;
using DiyVr.Home;
using NUnit.Framework;

namespace DiyVr.Tests.Home
{
    public class HomeRegistryTests
    {
        [SetUp]
        public void SetUp() { HomeMenu.Clear(); }

        [TearDown]
        public void TearDown() { HomeMenu.Clear(); HomeMenu.ErrorHandler = null; }

        private static List<string> Ids()
        {
            var l = new List<string>();
            foreach (var e in HomeMenu.Entries) l.Add(e.Id);
            return l;
        }

        [Test]
        public void Entries_AreSortedByGroupThenOrderThenTitle()
        {
            HomeMenu.Register("t2", "Tool B", HomeMenu.GroupTools, 5, null, null);
            HomeMenu.Register("v1", "View", HomeMenu.GroupView, 50, null, null);
            HomeMenu.Register("t1", "Tool A", HomeMenu.GroupTools, 5, null, null);
            HomeMenu.Register("t0", "Tool first", HomeMenu.GroupTools, 1, null, null);
            HomeMenu.Register("r1", "Room", HomeMenu.GroupRoom, 0, null, null);
            HomeMenu.Register("a1", "App", HomeMenu.GroupApps, 0, null, null);
            CollectionAssert.AreEqual(new[] { "v1", "a1", "r1", "t0", "t1", "t2" }, Ids());
        }

        [Test]
        public void UnknownGroups_ComeAfterTheKnownOnes_Alphabetically()
        {
            HomeMenu.Register("z", "Z", "Zebra", 0, null, null);
            HomeMenu.Register("a", "A", "Alpha", 0, null, null);
            HomeMenu.Register("t", "T", HomeMenu.GroupTools, 0, null, null);
            CollectionAssert.AreEqual(new[] { "t", "a", "z" }, Ids());
        }

        [Test]
        public void SameOrderAndTitle_FallsBackToId_SoTheOrderIsStable()
        {
            HomeMenu.Register("b", "Same", HomeMenu.GroupTools, 0, null, null);
            HomeMenu.Register("a", "Same", HomeMenu.GroupTools, 0, null, null);
            CollectionAssert.AreEqual(new[] { "a", "b" }, Ids());
        }

        [Test]
        public void DuplicateId_ReplacesTheOldTile_AndReturnsFalse()
        {
            int calls = 0;
            Assert.IsTrue(HomeMenu.Register("x", "Old", HomeMenu.GroupTools, 0, () => "old", () => calls += 1));
            Assert.IsFalse(HomeMenu.Register("x", "New", HomeMenu.GroupView, 0, () => "new", () => calls += 10));
            Assert.AreEqual(1, HomeMenu.Entries.Count);
            var e = HomeMenu.Find("x");
            Assert.AreEqual("New", e.Title);
            Assert.AreEqual(HomeMenu.GroupView, e.Group);
            Assert.AreEqual("new", e.StatusText());
            e.Select();
            Assert.AreEqual(10, calls);
        }

        [Test]
        public void EmptyIdOrTitle_IsRejected()
        {
            Assert.IsFalse(HomeMenu.Register("", "T", HomeMenu.GroupTools, 0, null, null));
            Assert.IsFalse(HomeMenu.Register("x", null, HomeMenu.GroupTools, 0, null, null));
            Assert.AreEqual(0, HomeMenu.Entries.Count);
        }

        [Test]
        public void EmptyGroup_GoesToTools()
        {
            HomeMenu.Register("x", "X", null, 0, null, null);
            Assert.AreEqual(HomeMenu.GroupTools, HomeMenu.Find("x").Group);
        }

        [Test]
        public void Version_ChangesOnEveryRegistryChange()
        {
            int v = HomeMenu.Version;
            HomeMenu.Register("x", "X", HomeMenu.GroupTools, 0, null, null);
            Assert.AreNotEqual(v, HomeMenu.Version);
            v = HomeMenu.Version;
            Assert.IsTrue(HomeMenu.Unregister("x"));
            Assert.AreNotEqual(v, HomeMenu.Version);
            v = HomeMenu.Version;
            Assert.IsFalse(HomeMenu.Unregister("x"));
            Assert.AreEqual(v, HomeMenu.Version, "nothing changed");
        }

        [Test]
        public void NullCallbacks_AreFine()
        {
            HomeMenu.Register("x", "X", HomeMenu.GroupTools, 0, null, null);
            var e = HomeMenu.Find("x");
            Assert.AreEqual(string.Empty, e.StatusText());
            Assert.DoesNotThrow(() => e.Select());
        }

        [Test]
        public void ThrowingCallbacks_AreCaught_AndReported()
        {
            string reported = null;
            HomeMenu.ErrorHandler = (id, ex) => reported = id;
            HomeMenu.Register("bad", "Bad", HomeMenu.GroupTools, 0, () => { throw new InvalidOperationException("x"); }, () => { throw new InvalidOperationException("y"); });
            var e = HomeMenu.Find("bad");
            Assert.AreEqual("error", e.StatusText());
            Assert.AreEqual("bad", reported);
            reported = null;
            Assert.DoesNotThrow(() => e.Select());
            Assert.AreEqual("bad", reported);
        }

        [Test]
        public void ToggleRequest_IsConsumedOnce()
        {
            Assert.IsFalse(HomeMenu.ConsumeToggleRequest());
            HomeMenu.RequestToggle();
            HomeMenu.RequestToggle();
            Assert.IsTrue(HomeMenu.ConsumeToggleRequest());
            Assert.IsFalse(HomeMenu.ConsumeToggleRequest());
        }

        [Test]
        public void CloseMenuOnSelect_IsRemembered()
        {
            HomeMenu.Register("a", "A", HomeMenu.GroupTools, 0, null, null, true);
            HomeMenu.Register("b", "B", HomeMenu.GroupTools, 1, null, null);
            Assert.IsTrue(HomeMenu.Find("a").CloseMenuOnSelect);
            Assert.IsFalse(HomeMenu.Find("b").CloseMenuOnSelect);
        }

        [Test]
        public void Rows_GetOneHeaderPerGroup()
        {
            HomeMenu.Register("v1", "V1", HomeMenu.GroupView, 0, null, null);
            HomeMenu.Register("v2", "V2", HomeMenu.GroupView, 1, null, null);
            HomeMenu.Register("t1", "T1", HomeMenu.GroupTools, 0, null, null);
            var rows = new List<HomeRow>();
            HomeRows.Build(HomeMenu.Entries, rows);
            Assert.AreEqual(5, rows.Count);
            Assert.AreEqual(HomeMenu.GroupView, rows[0].Header);
            Assert.AreEqual("v1", rows[1].Entry.Id);
            Assert.AreEqual("v2", rows[2].Entry.Id);
            Assert.AreEqual(HomeMenu.GroupTools, rows[3].Header);
            Assert.AreEqual("t1", rows[4].Entry.Id);
        }
    }
}
