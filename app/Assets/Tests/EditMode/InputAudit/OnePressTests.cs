using DiyVr.App;
using DiyVr.Core;
using DiyVr.Experiments;
using DiyVr.Home;
using DiyVr.Movies;
using DiyVr.Room;
using DiyVr.Updater;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.InputAudit
{
    public class OnePressTests
    {
        private const float Dt = 0.1f;

        [TearDown]
        public void TearDown() { HomeMenu.Clear(); }

        [Test]
        public void ButtonHeldWhileHidden_DoesNothingUntilPressedAgain()
        {
            var latched = default(GamepadButtons);
            var x = new GamepadButtons { X = true };
            var none = default(GamepadButtons);
            Assert.IsFalse(GamepadControls.Latch(x, none, ref latched).X, "hidden");
            Assert.IsFalse(GamepadControls.Latch(x, x, ref latched).X, "still held after the owner let go");
            Assert.IsFalse(GamepadControls.Latch(none, none, ref latched).X);
            Assert.IsTrue(GamepadControls.Latch(x, x, ref latched).X, "a new press works");
            Assert.IsTrue(GamepadControls.Latch(x, x, ref latched).X, "and stays held");
        }

        private static bool Pinch(ShortPinch p, int frames, bool blocked)
        {
            for (int i = 0; i < frames; i++) Assert.IsFalse(p.Update(true, blocked, Dt), "nothing while held");
            return p.Update(false, false, Dt);
        }

        [Test]
        public void ShortPinch_ActsOnRelease_NotWhenHeldOrBlocked()
        {
            var p = new ShortPinch();
            Assert.AreEqual(PinchHoldOpen.HoldSeconds, ShortPinch.HoldSeconds);
            Assert.IsTrue(Pinch(p, 3, false));
            Assert.IsFalse(p.Update(false, false, Dt), "once");
            Assert.IsFalse(Pinch(p, 12, false), "a long pinch is the home menu's");
            Assert.IsFalse(Pinch(p, 3, true));
            Assert.IsFalse(p.Update(true, true, Dt));
            Assert.IsFalse(p.Update(true, false, Dt));
            Assert.IsFalse(p.Update(false, false, Dt), "the owner let go while still pinching");
            p.Spend();
            Assert.IsFalse(Pinch(p, 3, false));
            Assert.IsTrue(Pinch(p, 3, false), "the next one works");
        }

        [Test]
        public void MenuHold_IgnoresAPinchSomebodyElseUsed()
        {
            var h = new PinchHoldOpen();
            h.Update(true, false, Dt, true);
            for (int i = 0; i < 30; i++) Assert.IsFalse(h.Update(true, false, Dt), "still the same pinch");
            h.Update(false, false, Dt);
            bool opened = false;
            for (int i = 0; i < 15; i++) opened |= h.Update(true, false, Dt);
            Assert.IsTrue(opened);
        }

        [Test]
        public void FiveButtonScoring()
        {
            var s = new PinchScorer();
            Assert.AreEqual(2, s.Update(true, true, 2, false, false, Dt), "a button counts at once");
            Assert.AreEqual(PinchScorer.Nothing, s.Update(false, false, -1, false, false, Dt), "and is no miss afterwards");

            Assert.AreEqual(PinchScorer.Nothing, s.Update(true, true, -1, false, false, Dt));
            Assert.AreEqual(PinchScorer.Miss, s.Update(false, false, -1, false, false, Dt), "short pinch at nothing");

            s.Update(true, true, -1, false, false, Dt);
            for (int i = 0; i < 12; i++) s.Update(false, true, -1, false, false, Dt);
            Assert.AreEqual(PinchScorer.Nothing, s.Update(false, false, -1, false, false, Dt), "held: the menu's");

            Assert.AreEqual(PinchScorer.Nothing, s.Update(true, true, 1, false, true, Dt), "menu or keyboard up");
            Assert.AreEqual(PinchScorer.Nothing, s.Update(false, false, -1, false, false, Dt));
            Assert.AreEqual(PinchScorer.Nothing, s.Update(true, true, -1, true, false, Dt), "on a UI button or cube");
            Assert.AreEqual(PinchScorer.Nothing, s.Update(false, false, -1, false, false, Dt));
        }

        [Test]
        public void BlockedHolds_NeedARelease()
        {
            var start = new ScanButtonLogic();
            start.Update(true, Dt);
            start.Block();
            Assert.AreEqual(ScanButtonEvent.None, start.Update(true, 2f));
            Assert.AreEqual(ScanButtonEvent.None, start.Update(false, Dt), "no file picker on release");

            var up = new AlignHoldLogic();
            up.Block();
            Assert.IsFalse(up.Update(true, 2f));
            up.Update(false, Dt);
            Assert.IsTrue(up.Update(true, 2f));
        }

        [Test]
        public void CinemaChord_KeepsTheControllerWhileACommandButtonIsDown()
        {
            var chord = new CinemaChord();
            chord.Update(new PadSnapshot { LeftShoulder = true, RightShoulder = true, X = true });
            chord.Update(new PadSnapshot { X = true });
            Assert.IsTrue(chord.CommandHeld);

            var go = new GameObject("cinema");
            var cinema = go.AddComponent<CinemaController>();
            try
            {
                cinema.UpdateModal(true, true);
                cinema.UpdateModal(false, true);
                Assert.IsTrue(ControllerModal.IsOwnedBy(cinema), "X is still down");
                cinema.UpdateModal(false, false);
                Assert.IsFalse(ControllerModal.IsOwnedBy(cinema));
            }
            finally
            {
                ControllerModal.Release(cinema);
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void WakingPress_OnlyWakes()
        {
            var w = new WakeGate();
            Assert.IsFalse(w.Update(false, true), "awake: buttons work as usual");
            Assert.IsTrue(w.Update(true, false), "taken as soon as it dims");
            Assert.IsTrue(w.Update(false, true), "the waking press");
            Assert.IsTrue(w.Update(false, true), "still held");
            Assert.IsFalse(w.Update(false, false), "let go: the next press is normal");
        }

        [Test]
        public void ActionClaim_HoldsUntilEveryOwnerLetsGo()
        {
            object a = new object(), b = new object();
            ActionClaim.Claim(a);
            ActionClaim.Claim(b);
            ActionClaim.Release(b);
            Assert.IsTrue(ActionClaim.Claimed, "the accuracy check keeps its claim when the PC panel closes");
            ActionClaim.Release(a);
            Assert.IsFalse(ActionClaim.Claimed);
        }

        [Test]
        public void UpdatePrompt_IsLastInLine()
        {
            Assert.IsTrue(UpdatePrompt.Answerable(true, false));
            Assert.IsFalse(UpdatePrompt.Answerable(false, false), "downloading");
            Assert.IsFalse(UpdatePrompt.Answerable(true, true), "cinema chord");

            var owner = new object();
            ControllerModal.Take(owner);
            Assert.IsFalse(UpdatePrompt.Answerable(true, false), "keyboard, align, app window");
            ControllerModal.Release(owner);

            HomeMenu.IsOpen = true;
            Assert.IsFalse(UpdatePrompt.Answerable(true, false));
            HomeMenu.IsOpen = false;

            ActionClaim.Claim(owner);
            Assert.IsFalse(UpdatePrompt.Answerable(true, false), "accuracy check");
            ActionClaim.Release(owner);
            Assert.IsTrue(UpdatePrompt.Answerable(true, false), "can always be answered once the others are done");
        }

        [Test]
        public void UpdatePrompt_NeedsAFreshPress()
        {
            var p = new PromptButtons();
            for (int i = 0; i < 10; i++) Assert.AreEqual(PromptAnswer.None, p.Update(true, true, false, Dt), "A was already down");
            p.Update(true, false, false, Dt);
            Assert.AreEqual(PromptAnswer.Install, p.Update(true, true, false, Dt));
            Assert.AreEqual(PromptAnswer.None, p.Update(true, true, false, Dt), "once");

            p.Update(false, false, false, Dt); // keyboard opens
            p.Update(false, true, false, Dt);
            Assert.AreEqual(PromptAnswer.None, p.Update(true, true, false, Dt), "the press that closed it");
            for (int i = 0; i < 10; i++) p.Update(true, false, false, Dt);
            Assert.AreEqual(PromptAnswer.Later, p.Update(true, false, true, Dt));
        }

        [Test]
        public void UpdatePrompt_OnlyASingleTapInstalls()
        {
            var t = new PromptTap();
            t.Update(true, 1, Dt);
            bool fired = false;
            for (int i = 0; i < 10; i++) fired |= t.Update(false, 0, Dt);
            Assert.IsTrue(fired);

            fired = t.Update(true, 1, Dt);
            fired |= t.Update(false, 0, Dt);
            fired |= t.Update(true, 1, Dt); // double tap: camera view
            for (int i = 0; i < 10; i++) fired |= t.Update(false, 0, Dt);
            Assert.IsFalse(fired);

            fired = t.Update(true, 1, Dt);
            fired |= t.Update(true, 2, Dt); // two finger tap: lens tool
            for (int i = 0; i < 10; i++) fired |= t.Update(false, 0, Dt);
            Assert.IsFalse(fired);
        }
    }
}
