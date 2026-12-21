using DiyVr.Passthrough;
using DiyVr.Room;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class PeekLogicTests
    {
        private sealed class StateMachineTarget : IPeekTarget
        {
            public readonly PassthroughStateMachine Machine = new PassthroughStateMachine();
            public bool ManualOn { get { return Machine.Mode == PassthroughMode.ManualOn; } }
            public void SetManual(bool on) { Machine.SetManual(on); }
        }

        [Test]
        public void Peek_ShowsThenRestores()
        {
            var t = new FakePeekTarget();
            var p = new PeekLogic(t);
            p.Peek(2f, 10.0);
            Assert.IsTrue(t.Manual);
            Assert.IsTrue(p.IsPeeking);
            p.Tick(11.9);
            Assert.IsTrue(t.Manual);
            p.Tick(12.0);
            Assert.IsFalse(t.Manual);
            Assert.IsFalse(p.IsPeeking);
        }

        [Test]
        public void Peek_WhenTheUserHasTheViewOnAlready_LeavesItOn()
        {
            var t = new FakePeekTarget { Manual = true };
            var p = new PeekLogic(t);
            p.Peek(1f, 0.0);
            Assert.IsFalse(p.IsPeeking);
            p.Tick(5.0);
            Assert.IsTrue(t.Manual, "the user's own view stays on");
        }

        [Test]
        public void UserSwitchesViewOff_DuringPeek_EndsThePeekAndKeepsItOff()
        {
            var t = new FakePeekTarget();
            var p = new PeekLogic(t);
            p.Peek(5f, 0.0);
            t.Manual = false; // double tap
            p.Tick(1.0);
            Assert.IsFalse(p.IsPeeking);
            Assert.IsFalse(t.Manual);
            Assert.IsTrue(p.ConsumeUserCancelled());
            Assert.IsFalse(p.ConsumeUserCancelled(), "reported once");
            p.Tick(6.0);
            Assert.IsFalse(t.Manual, "the end of the old peek must not do anything");
        }

        [Test]
        public void UserSwitchesViewOnAgain_AfterCancelling_StaysOn()
        {
            var t = new FakePeekTarget();
            var p = new PeekLogic(t);
            p.Peek(2f, 0.0);
            t.Manual = false;
            p.Tick(0.5);
            t.Manual = true; // taps again to have it on
            p.Tick(3.0);
            Assert.IsTrue(t.Manual, "no peek is left to switch it off");
        }

        [Test]
        public void SecondPeek_ExtendsButNeverShortens()
        {
            var t = new FakePeekTarget();
            var p = new PeekLogic(t);
            p.Peek(5f, 0.0);
            p.Peek(1f, 1.0); // would end at 2: ignored
            p.Tick(3.0);
            Assert.IsTrue(t.Manual);
            p.Peek(4f, 3.0); // ends at 7
            p.Tick(6.0);
            Assert.IsTrue(t.Manual);
            p.Tick(7.0);
            Assert.IsFalse(t.Manual);
        }

        [Test]
        public void Toggle_StartsAnEndlessPeek_AndGoesBack()
        {
            var t = new FakePeekTarget();
            var p = new PeekLogic(t);
            p.Toggle(0.0);
            Assert.IsTrue(t.Manual);
            Assert.IsTrue(p.IsPeeking);
            p.Tick(1000.0);
            Assert.IsTrue(t.Manual, "toggle has no timeout");
            p.Toggle(1001.0);
            Assert.IsFalse(t.Manual);
            Assert.IsFalse(p.IsPeeking);
        }

        [Test]
        public void Toggle_WhenTheUserHasTheViewOn_SwitchesItOff()
        {
            var t = new FakePeekTarget { Manual = true };
            var p = new PeekLogic(t);
            p.Toggle(0.0);
            Assert.IsFalse(t.Manual);
            Assert.IsFalse(p.IsPeeking);
        }

        [Test]
        public void ZeroOrNegativeSeconds_DoNothing()
        {
            var t = new FakePeekTarget();
            var p = new PeekLogic(t);
            p.Peek(0f, 0.0);
            p.Peek(-1f, 0.0);
            Assert.IsFalse(t.Manual);
            Assert.IsFalse(p.IsPeeking);
        }

        [Test]
        public void NoTarget_IsHarmless()
        {
            var p = new PeekLogic(null);
            p.Peek(1f, 0.0);
            p.Toggle(0.0);
            p.Tick(5.0);
            Assert.IsFalse(p.IsPeeking);
        }

        [Test]
        public void AgainstTheRealPassthroughStateMachine_PeekRestoresOff()
        {
            var t = new StateMachineTarget();
            var p = new PeekLogic(t);
            p.Peek(1f, 0.0);
            Assert.AreEqual(PassthroughMode.ManualOn, t.Machine.Mode);
            p.Tick(1.0);
            Assert.AreEqual(PassthroughMode.Off, t.Machine.Mode);
        }

        [Test]
        public void TrackingLostBeforeThePeekEnds_RestoresTheTrackingLostView()
        {
            var t = new StateMachineTarget();
            var p = new PeekLogic(t);
            p.Peek(2f, 0.0);
            t.Machine.SetTracking(false); // manual stays on
            Assert.AreEqual(PassthroughMode.ManualOn, t.Machine.Mode);
            p.Tick(2.0);
            Assert.AreEqual(PassthroughMode.AutoOnTrackingLost, t.Machine.Mode, "the view must not go dark while tracking is lost");
            t.Machine.SetTracking(true);
            Assert.AreEqual(PassthroughMode.Off, t.Machine.Mode);
        }

        [Test]
        public void PeekDuringTrackingLoss_ReturnsToTrackingLossView()
        {
            var t = new StateMachineTarget();
            t.Machine.SetTracking(false);
            Assert.AreEqual(PassthroughMode.AutoOnTrackingLost, t.Machine.Mode);
            var p = new PeekLogic(t);
            p.Peek(1f, 0.0);
            Assert.AreEqual(PassthroughMode.ManualOn, t.Machine.Mode);
            p.Tick(1.0);
            Assert.AreEqual(PassthroughMode.AutoOnTrackingLost, t.Machine.Mode);
        }

        [Test]
        public void UserToggleThroughTheStateMachine_DuringPeek_Wins()
        {
            var t = new StateMachineTarget();
            var p = new PeekLogic(t);
            p.Peek(5f, 0.0);
            t.Machine.Toggle(); // double tap: manual -> off
            p.Tick(0.5);
            Assert.AreEqual(PassthroughMode.Off, t.Machine.Mode);
            Assert.IsFalse(p.IsPeeking);
            t.Machine.Toggle(); // taps again: on, and it stays on
            p.Tick(10.0);
            Assert.AreEqual(PassthroughMode.ManualOn, t.Machine.Mode);
        }
    }
}
