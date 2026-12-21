using System.Collections.Generic;
using DiyVr.Hands;
using DiyVr.Ui;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.Ui
{
    public class UiTextFitTests
    {
        [Test]
        public void Fit_KeepsShortText_AndCutsLongTextWithDots()
        {
            Assert.AreEqual("Camera view", UiTextFit.Fit("Camera view", 20));
            Assert.AreEqual("Camera v...", UiTextFit.Fit("Camera view is on", 11));
            Assert.AreEqual("Cam", UiTextFit.Fit("Camera", 3));
            Assert.AreEqual(string.Empty, UiTextFit.Fit("Camera", 0));
            Assert.AreEqual(string.Empty, UiTextFit.Fit(null, 10));
        }

        [Test]
        public void Fit_UsesOnlyTheFirstLine()
        {
            Assert.AreEqual("one", UiTextFit.Fit("one\ntwo", 20));
        }

        [Test]
        public void MaxChars_GrowsWithWidth_AndIsZeroForNonsense()
        {
            Assert.Greater(UiTextFit.MaxChars(1f, UiTheme.BodyEm), UiTextFit.MaxChars(0.5f, UiTheme.BodyEm));
            Assert.AreEqual(0, UiTextFit.MaxChars(-1f, UiTheme.BodyEm));
            Assert.AreEqual(0, UiTextFit.MaxChars(1f, 0f));
        }
    }

    public class UiPressTrackerTests
    {
        private class Item { }

        [Test]
        public void PinchOnATarget_ClicksItOnRelease_WhenGazeIsStillOnIt()
        {
            var t = new UiPressTracker<Item>();
            var a = new Item();
            t.Begin(a, 0f);
            Assert.AreSame(a, t.End(a));
        }

        [Test]
        public void LookingAwayBeforeRelease_Cancels()
        {
            var t = new UiPressTracker<Item>();
            var a = new Item(); var b = new Item();
            t.Begin(a, 0f);
            Assert.IsNull(t.End(b));
            t.Begin(a, 0f);
            Assert.IsNull(t.End(null));
        }

        [Test]
        public void PinchOnNothing_NeverClicks_EvenIfTheGazeLandsOnSomethingLater()
        {
            var t = new UiPressTracker<Item>();
            t.Begin(null, 0f);
            Assert.IsNull(t.End(new Item()));
        }

        [Test]
        public void SmallHandMovement_StaysAClick()
        {
            var t = new UiPressTracker<Item>();
            var a = new Item();
            t.Begin(a, 0f);
            Assert.AreEqual(0f, t.Move(UiPressTracker<Item>.DragThreshold * 0.5f));
            Assert.IsFalse(t.Dragging);
            Assert.AreSame(a, t.End(a));
        }

        [Test]
        public void BigHandMovement_BecomesADrag_ThatNeverClicks()
        {
            var t = new UiPressTracker<Item>();
            var a = new Item();
            t.Begin(a, 0f);
            float first = t.Move(0.10f);
            Assert.IsTrue(t.Dragging);
            Assert.AreEqual(0.10f, first, 1e-5f, "the first step includes what was already travelled");
            Assert.AreEqual(0.05f, t.Move(0.15f), 1e-5f);
            Assert.AreEqual(-0.2f, t.Move(-0.05f), 1e-5f);
            Assert.IsNull(t.End(a), "a drag is not a click");
        }

        [Test]
        public void Cancel_ForgetsThePress()
        {
            var t = new UiPressTracker<Item>();
            var a = new Item();
            t.Begin(a, 0f);
            t.Cancel();
            Assert.IsFalse(t.IsPressing);
            Assert.IsNull(t.End(a));
        }
    }

    public class UiSliderMathTests
    {
        [Test]
        public void Snap_ClampsAndRoundsToTheStep()
        {
            Assert.AreEqual(5f, UiSlider.Snap(5.4f, 0f, 10f, 1f));
            Assert.AreEqual(6f, UiSlider.Snap(5.6f, 0f, 10f, 1f));
            Assert.AreEqual(10f, UiSlider.Snap(99f, 0f, 10f, 1f));
            Assert.AreEqual(0f, UiSlider.Snap(-3f, 0f, 10f, 1f));
            Assert.AreEqual(0f, UiSlider.Snap(float.NaN, 0f, 10f, 1f));
            Assert.AreEqual(2.5f, UiSlider.Snap(2.4f, 0f, 10f, 0.5f));
        }

        [Test]
        public void FromFraction_MapsTheTrackToTheRange()
        {
            Assert.AreEqual(0f, UiSlider.FromFraction(-1f, 0f, 10f, 1f));
            Assert.AreEqual(5f, UiSlider.FromFraction(0.5f, 0f, 10f, 1f));
            Assert.AreEqual(10f, UiSlider.FromFraction(2f, 0f, 10f, 1f));
        }
    }

    public class UiPlacementTests
    {
        [Test]
        public void Panel_StandsUpright_InFrontOfTheHead_BelowEyeLevel()
        {
            Vector3 head = new Vector3(1f, 1.6f, 2f);
            Vector3 look = new Vector3(0f, -0.5f, 1f); // looking slightly down
            Vector3 p = UiPlacement.Position(head, look, 2f);
            Assert.AreEqual(1f, p.x, 1e-4f);
            Assert.AreEqual(4f, p.z, 1e-4f);
            Assert.AreEqual(1.6f - UiPlacement.DropBelowEye, p.y, 1e-4f);
            Vector3 fwd = UiPlacement.Rotation(look) * Vector3.forward;
            Assert.AreEqual(0f, fwd.y, 1e-4f);
            Assert.AreEqual(1f, fwd.z, 1e-4f);
        }

        [Test]
        public void LookingStraightDown_FallsBackToWorldForward()
        {
            Assert.AreEqual(Vector3.forward, UiPlacement.FlatForward(Vector3.down));
        }
    }

    public class PinchFeedTests
    {
        private static HandPose Hand(bool pinch)
        {
            var lm = new Vector3[21];
            lm[PinchLandmarksIdx.Wrist] = new Vector3(0.5f, 0.8f, 0f);
            lm[PinchLandmarksIdx.MiddleMcp] = new Vector3(0.5f, 0.6f, 0f);   // hand scale 0.2
            lm[PinchLandmarksIdx.ThumbTip] = new Vector3(0.5f, 0.4f, 0f);
            lm[PinchLandmarksIdx.IndexTip] = pinch ? new Vector3(0.51f, 0.4f, 0f) : new Vector3(0.7f, 0.3f, 0f);
            return new HandPose(lm, HandSide.Right, 1f);
        }

        private static class PinchLandmarksIdx
        {
            public const int ThumbTip = 4, IndexTip = 8, Wrist = 0, MiddleMcp = 9;
        }

        private static readonly HandIntrinsics K = new HandIntrinsics(1000f, 1000f, 640f, 360f, 1280f, 720f);
        private static readonly int[] Slot0 = { 0 };

        [Test]
        public void ARealPinch_StartsAfterTheDebounce_AndEndsWhenTheFingersOpen()
        {
            var f = new PinchFeed();
            var hands = new List<HandPose> { Hand(true) };
            f.Update(1, hands, Slot0, K, 0f);
            Assert.IsFalse(f.Pinching, "debounce: needs two results");
            f.Update(2, hands, Slot0, K, 0.06f);
            Assert.IsTrue(f.Pinching);
            Assert.IsTrue(f.Started);
            f.Update(2, hands, Slot0, K, 0.07f); // same result again: the flag is only for one frame
            Assert.IsFalse(f.Started);
            Assert.IsTrue(f.Pinching);

            var open = new List<HandPose> { Hand(false) };
            f.Update(3, open, Slot0, K, 0.10f);
            f.Update(4, open, Slot0, K, 0.16f);
            Assert.IsFalse(f.Pinching);
            Assert.IsTrue(f.Ended);
        }

        [Test]
        public void FramesWithoutANewResult_DoNotCancelThePinchStart()
        {
            var f = new PinchFeed();
            var hands = new List<HandPose> { Hand(true) };
            f.Update(1, hands, Slot0, K, 0f);
            // Four app frames pass before the next tracking result (60 fps app, 25 fps hands).
            for (int i = 1; i <= 4; i++) f.Update(1, hands, Slot0, K, 0.0166f * i);
            f.Update(2, hands, Slot0, K, 0.07f);
            Assert.IsTrue(f.Pinching, "Tick must keep the pending pinch alive; UpdateLost would reset it");
        }

        [Test]
        public void LostHand_EndsTheHeldPinchAfterTheTimeout()
        {
            var f = new PinchFeed();
            var hands = new List<HandPose> { Hand(true) };
            f.Update(1, hands, Slot0, K, 0f);
            f.Update(2, hands, Slot0, K, 0.06f);
            Assert.IsTrue(f.Pinching);
            f.Update(2, hands, Slot0, K, 0.15f);
            Assert.IsTrue(f.Pinching, "short gaps between results are fine");
            f.Update(2, hands, Slot0, K, 0.40f);
            Assert.IsFalse(f.Pinching);
            Assert.IsTrue(f.Ended);
        }

        [Test]
        public void Tangent_IsRightAndUp_ForPointsRightOfAndAboveTheCentre()
        {
            Vector2 t = PinchFeed.Tangent(0.75f, 0.25f, K);
            Assert.Greater(t.x, 0f);
            Assert.Greater(t.y, 0f);
            Vector2 c = PinchFeed.Tangent(0.5f, 0.5f, K);
            Assert.AreEqual(0f, c.x, 1e-5f);
            Assert.AreEqual(0f, c.y, 1e-5f);
        }
    }
}
