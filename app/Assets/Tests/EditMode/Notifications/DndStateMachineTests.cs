using DiyVr.Notifications;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class DndStateMachineTests
    {
        private sealed class FakePhone : IDndBackend, IDndStore
        {
            public bool Access = true;
            public bool PerApp;
            public int Filter = DndFilter.All;
            public bool RefuseSet;
            public int SetCalls;
            public DndRecord Record;

            public bool HasAccess { get { return Access; } }
            public bool PerAppRule { get { return PerApp; } }
            public int GetFilter() { return Filter; }
            public bool SetFilter(int f) { SetCalls++; if (RefuseSet || !Access) return false; Filter = f; return true; }
            public DndRecord Load() { return Record; }
            public void Save(DndRecord r) { Record = r; }
            public void Clear() { Record = default(DndRecord); }
        }

        private static DndStateMachine Make(FakePhone p) { return new DndStateMachine(p, p); }

        [Test]
        public void Engage_SetsPriority_AndRestoreGivesItBack()
        {
            var p = new FakePhone();
            var m = Make(p);
            m.Engage();
            Assert.AreEqual(DndState.Engaged, m.State);
            Assert.AreEqual(DndFilter.Priority, p.Filter, "calls and alarms the owner allows still come through");
            m.Restore();
            Assert.AreEqual(DndFilter.All, p.Filter);
            Assert.AreEqual(DndState.Idle, m.State);
            Assert.IsFalse(p.Record.Engaged);
        }

        [Test]
        public void NeverChangesWhenOwnerAlreadyHadItOn()
        {
            foreach (int f in new[] { DndFilter.Priority, DndFilter.Alarms, DndFilter.None })
            {
                var p = new FakePhone { Filter = f };
                var m = Make(p);
                m.Engage();
                Assert.AreEqual(DndState.UserHadDnd, m.State);
                Assert.AreEqual(0, p.SetCalls);
                m.Restore();
                Assert.AreEqual(f, p.Filter, "restore must not touch the owner's own setting");
                Assert.AreEqual(0, p.SetCalls);
            }
        }

        [Test]
        public void NoAccess_DoesNothing()
        {
            var p = new FakePhone { Access = false };
            var m = Make(p);
            m.Engage();
            Assert.AreEqual(DndState.NoAccess, m.State);
            Assert.AreEqual(0, p.SetCalls);
            StringAssert.Contains("access", m.Describe());
        }

        [Test]
        public void RecordIsWrittenBeforeThePhoneChanges()
        {
            var p = new FakePhone();
            bool recordedFirst = false;
            var probe = new ProbeBackend(p, () => recordedFirst = p.Record.Engaged);
            var m = new DndStateMachine(probe, p);
            m.Engage();
            Assert.IsTrue(recordedFirst);
        }

        private sealed class ProbeBackend : IDndBackend
        {
            private readonly FakePhone _p; private readonly System.Action _onSet;
            public ProbeBackend(FakePhone p, System.Action onSet) { _p = p; _onSet = onSet; }
            public bool HasAccess { get { return _p.HasAccess; } }
            public bool PerAppRule { get { return _p.PerAppRule; } }
            public int GetFilter() { return _p.GetFilter(); }
            public bool SetFilter(int f) { _onSet(); return _p.SetFilter(f); }
        }

        [Test]
        public void CrashRecovery_NextStartRestores()
        {
            var p = new FakePhone();
            Make(p).Engage();                 // first run: engaged, then the app crashes (no Restore)
            Assert.AreEqual(DndFilter.Priority, p.Filter);
            var second = Make(p);             // new process, same phone and saved record
            second.RecoverOnStart();
            Assert.AreEqual(DndFilter.All, p.Filter);
            Assert.IsFalse(p.Record.Engaged);
        }

        [Test]
        public void CrashRecovery_LeavesAChangeTheOwnerMadeMeanwhile()
        {
            var p = new FakePhone();
            Make(p).Engage();
            p.Filter = DndFilter.Alarms;      // owner switched to alarms only after the crash
            Make(p).RecoverOnStart();
            Assert.AreEqual(DndFilter.Alarms, p.Filter);
            Assert.IsFalse(p.Record.Engaged, "record is cleared so we do not keep checking");
        }

        [Test]
        public void RecoverOnStart_WithoutRecord_DoesNothing()
        {
            var p = new FakePhone();
            Make(p).RecoverOnStart();
            Assert.AreEqual(0, p.SetCalls);
        }

        [Test]
        public void Android15_AlwaysSwitchesOurRuleOff()
        {
            var p = new FakePhone { PerApp = true };
            var m = Make(p);
            m.Engage();
            p.Filter = DndFilter.Alarms;      // the effective filter looks different (owner's own DND on top)
            m.Restore();
            Assert.AreEqual(DndFilter.All, p.Filter, "our rule is deactivated with ALL");
            Assert.IsFalse(p.Record.Engaged);
        }

        [Test]
        public void RestoreTwice_IsSafe()
        {
            var p = new FakePhone();
            var m = Make(p);
            m.Engage();
            m.Restore();
            int calls = p.SetCalls;
            m.Restore();
            Assert.AreEqual(calls, p.SetCalls);
        }

        [Test]
        public void PauseResumeCycle_EngagesAgain()
        {
            var p = new FakePhone();
            var m = Make(p);
            m.Engage(); m.Restore(); m.Engage();
            Assert.AreEqual(DndFilter.Priority, p.Filter);
            m.Restore();
            Assert.AreEqual(DndFilter.All, p.Filter);
        }

        [Test]
        public void AndroidRefuses_StateFailed_NoRecordLeft()
        {
            var p = new FakePhone { RefuseSet = true };
            var m = Make(p);
            m.Engage();
            Assert.AreEqual(DndState.Failed, m.State);
            Assert.IsFalse(p.Record.Engaged);
        }

        [Test]
        public void AccessRevokedWhileEngaged_KeepsTheRecordForNextTime()
        {
            var p = new FakePhone();
            var m = Make(p);
            m.Engage();
            p.Access = false;
            m.Restore();
            Assert.IsTrue(p.Record.Engaged);
            p.Access = true;
            Make(p).RecoverOnStart();
            Assert.AreEqual(DndFilter.All, p.Filter);
        }

        [Test]
        public void LeftoverRecord_IsUndoneBeforeEngagingAgain()
        {
            var p = new FakePhone();
            Make(p).Engage();                 // crash
            var m = Make(p);
            m.Engage();                       // next run engages without calling RecoverOnStart
            Assert.AreEqual(DndState.Engaged, m.State);
            m.Restore();
            Assert.AreEqual(DndFilter.All, p.Filter);
        }
    }
}
