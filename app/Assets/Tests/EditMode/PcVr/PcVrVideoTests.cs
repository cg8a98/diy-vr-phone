using DiyVr.PcVr;
using DiyVr.Stereo;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.PcVr
{
    public class PcVrVideoTests
    {
        // Asymmetric like a lens-corrected left eye: 50 degrees outwards, 40 inwards, 45 up, 35 down.
        private static readonly AlvrFovData Fov = new AlvrFovData
        {
            Left = -50f * Mathf.Deg2Rad, Right = 40f * Mathf.Deg2Rad, Up = 45f * Mathf.Deg2Rad, Down = -35f * Mathf.Deg2Rad
        };

        private static float Tan(float deg) { return Mathf.Tan(deg * Mathf.Deg2Rad); }

        [Test]
        public void CornersFillTheAsymmetricFieldOfView()
        {
            Vector3[] c = PcVrVideoMath.Corners(Fov, 2f);
            Assert.AreEqual(-2f * Tan(50f), c[0].x, 1e-4f);
            Assert.AreEqual(-2f * Tan(35f), c[0].y, 1e-4f);
            Assert.AreEqual(2f * Tan(40f), c[2].x, 1e-4f);
            Assert.AreEqual(2f * Tan(45f), c[2].y, 1e-4f);
            foreach (Vector3 v in c) Assert.AreEqual(2f, v.z);
        }

        [Test]
        public void EachEyeShowsItsHalf()
        {
            Vector2[] l = PcVrVideoMath.Uvs(true), r = PcVrVideoMath.Uvs(false);
            Assert.AreEqual(new Vector2(0f, 0f), l[0]);
            Assert.AreEqual(new Vector2(0.5f, 1f), l[2]);
            Assert.AreEqual(new Vector2(0.5f, 0f), r[0]);
            Assert.AreEqual(new Vector2(1f, 1f), r[2]);
        }

        [Test]
        public void HeadStillPictureSitsExactlyInTheEyeFrustum()
        {
            Quaternion head = Quaternion.Euler(10f, 70f, 5f);
            Vector3 eye = new Vector3(1f, 1.5f, -2f);
            Vector3[] local = PcVrVideoMath.Corners(Fov, 1f);
            Vector3 seen = Quaternion.Inverse(head) * (PcVrVideoMath.CornerWorld(local[2], eye, head) - eye);
            Assert.AreEqual(Tan(40f), seen.x / seen.z, 1e-4f);
            Assert.AreEqual(Tan(45f), seen.y / seen.z, 1e-4f);
        }

        [Test]
        public void TurnedHeadSeesThePictureStayInTheRoom()
        {
            // The frame was rendered looking straight ahead; the head has since turned 10 degrees to the right.
            Quaternion live = Quaternion.Euler(0f, 10f, 0f);
            Vector3 eye = new Vector3(-0.033f, 1.6f, 0f);
            Vector3[] local = PcVrVideoMath.Corners(Fov, 1f);
            Vector3 centre = Quaternion.Inverse(live) * (PcVrVideoMath.CornerWorld(Vector3.forward, eye, Quaternion.identity) - eye);
            Assert.AreEqual(-Tan(10f), centre.x / centre.z, 1e-4f, "moved left in view");
            Vector3 rightEdge = Quaternion.Inverse(live) * (PcVrVideoMath.CornerWorld(local[1], eye, Quaternion.identity) - eye);
            Assert.Less(rightEdge.x / rightEdge.z, Tan(40f), "black edge on the right");
        }

        [Test]
        public void TextureSizeComesFromTheNegotiatedViewSize()
        {
            Assert.AreEqual(new Vector2Int(3072, 1600), PcVrVideoMath.TextureSize(1536, 1600));
            Assert.AreEqual(new Vector2Int(4096, 2208), PcVrVideoMath.TextureSize(2144, 2208));
            Assert.AreEqual(new Vector2Int(64, 64), PcVrVideoMath.TextureSize(0, 0));
        }

        [Test]
        public void CodecNamesAndFailureTexts()
        {
            Assert.AreEqual("video/avc", PcVrVideoMath.Mime(PcVrCodec.H264));
            Assert.AreEqual("video/hevc", PcVrVideoMath.Mime(PcVrCodec.Hevc));
            StringAssert.Contains("set H.264 in ALVR", PcVrVideoMath.DecoderFailedText(PcVrCodec.Hevc));
            StringAssert.DoesNotContain("set H.264", PcVrVideoMath.DecoderFailedText(PcVrCodec.H264));
            Assert.AreEqual("HEVC 3072x1600, 60 fps, decode 9 ms, delay 65 ms",
                PcVrVideoMath.StatsLine(PcVrCodec.Hevc, 3072, 1600, 60, 9.2f, 65.4f));
        }

        [Test]
        public void QueueIsBoundedAndKeepsOrder()
        {
            var q = new PcVrFrameQueue(2, 100);
            int slot, size;
            ulong ts;
            Assert.IsFalse(q.TryAcquire(101, out slot), "too big");
            Assert.IsFalse(q.TryPeek(out slot, out size, out ts));
            for (ulong i = 1; i <= 2; i++)
            {
                Assert.IsTrue(q.TryAcquire(10, out slot));
                q.Commit(slot, 10, i);
            }
            Assert.IsFalse(q.TryAcquire(10, out slot), "full: the new frame is refused");
            Assert.IsTrue(q.TryPeek(out slot, out size, out ts));
            Assert.AreEqual(1UL, ts);
            q.Release();
            q.TryPeek(out slot, out size, out ts);
            Assert.AreEqual(2UL, ts);
            q.Clear();
            Assert.AreEqual(0, q.Count);
            Assert.IsTrue(q.TryAcquire(10, out slot));
            q.Commit(slot, 10, 3);
            q.TryPeek(out slot, out size, out ts);
            Assert.AreEqual(3UL, ts);
        }

        [Test]
        public void FrameLogMatchesByMicrosecondAndKeepsExactNanoseconds()
        {
            var log = new PcVrFrameLog(4);
            Quaternion q = Quaternion.Euler(0f, 30f, 0f);
            log.Sent(123456789UL, q);
            log.Arrived(123456789UL, 2.0);
            PcVrFrameLog.Entry e;
            Assert.IsTrue(log.TryGet(123456UL, out e));
            Assert.AreEqual(123456789UL, e.TimestampNs);
            Assert.AreEqual(2.0, e.ArrivedSeconds);
            Assert.IsTrue(e.HasPose);
            Assert.AreEqual(q, e.Rotation);
            for (ulong i = 1; i <= 4; i++) log.Sent(i * 1000000UL, q);
            Assert.IsFalse(log.TryGet(123456UL, out e), "old entries are overwritten");
        }

        [Test]
        public void RetryGivesUpAfterThreeFailuresClose()
        {
            var r = new PcVrRetryPolicy();
            Assert.IsTrue(r.Fail(0f));
            Assert.IsTrue(r.Fail(1f));
            Assert.IsFalse(r.Fail(2f));
            r.Reset();
            Assert.IsTrue(r.Fail(100f));
            Assert.IsTrue(r.Fail(101f));
            Assert.IsTrue(r.Fail(200f), "old failures are forgotten");
        }

        [Test]
        public void StatsAverageOverASecond()
        {
            var s = new PcVrStats();
            s.Tick(10f);
            for (int i = 0; i < 60; i++) s.Frame(8f, 70f);
            Assert.IsTrue(s.Tick(11f));
            Assert.AreEqual(60, s.Fps);
            Assert.AreEqual(8f, s.DecodeMs, 1e-4f);
            Assert.AreEqual(70f, s.LatencyMs, 1e-4f);
        }

        [Test]
        public void PanelsPauseOnlyWhileThePictureIsShown()
        {
            var machine = new PcVrStateMachine();
            machine.Changed += PcVrHost.ReportPicture;
            machine.Start(true, 0f);
            Assert.IsFalse(DiyVr.Core.PcPicture.Shown, "still looking for the PC");
            machine.OnStreamingStarted(1f);
            Assert.IsTrue(DiyVr.Core.PcPicture.Shown);
            machine.OnStreamingStopped(2f);
            Assert.IsFalse(DiyVr.Core.PcPicture.Shown, "connection lost: the normal view");
            machine.OnStreamingStarted(3f);
            machine.Stop();
            Assert.IsFalse(DiyVr.Core.PcPicture.Shown);
        }

        [Test]
        public void PcModeCountsAsBusyOnlyWhileOn()
        {
            DiyVr.Power.BusyRegistry.Clear();
            var machine = new PcVrStateMachine();
            machine.Changed += PcVrHost.ReportBusy;
            machine.Start(false, 0f);
            Assert.IsFalse(DiyVr.Power.BusyRegistry.Any, "unavailable is not busy");
            machine.Start(true, 1f);
            Assert.IsTrue(DiyVr.Power.BusyRegistry.Any);
            machine.OnStreamingStarted(2f);
            machine.OnStreamingStopped(3f);
            Assert.IsTrue(DiyVr.Power.BusyRegistry.Any, "a lost connection is still PC mode");
            machine.Stop();
            Assert.IsFalse(DiyVr.Power.BusyRegistry.Any);
        }

        [Test]
        public void EveryTileStatusIsShortEnoughForItsRow()
        {
            foreach (PcVrState s in System.Enum.GetValues(typeof(PcVrState)))
            {
                Assert.LessOrEqual(PcVrMode.ShortFor(s).Length, 19, s.ToString());
                Assert.LessOrEqual(PcVrMode.ShortFor(s, true).Length, 19, s.ToString());
            }
        }

        [Test]
        public void ShortStatusFollowsThePicture()
        {
            Assert.AreEqual("Waiting for video", PcVrMode.ShortFor(PcVrState.Streaming));
            Assert.AreEqual("Playing", PcVrMode.ShortFor(PcVrState.Streaming, true));
        }

        [Test]
        public void PictureShaderIsInTheBuildAndDoesNotCoverOverlays()
        {
            Shader s = Resources.Load<Shader>("PcVrVideo");
            Assert.IsNotNull(s);
            var m = new Material(s);
            Assert.Less(m.renderQueue, 2000, "drawn before menus, warnings and the boundary");
            Object.DestroyImmediate(m);
        }

        [Test]
        public void OnlyVideoAndOverlaysAreDrawnAndEverythingIsPutBack()
        {
            var rigObject = new GameObject("rig");
            var rig = rigObject.AddComponent<StereoRig>();
            rig.Rebuild();
            var wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
            wall.name = "Boundary Wall";
            var scan = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var view = new PcVrOverlayView();
            view.Apply(rig, 0f);
            Assert.AreEqual(PcVrOverlayView.Mask(true), rig.LeftEye.cullingMask);
            Assert.AreEqual(PcVrOverlayView.Mask(false), rig.RightEye.cullingMask);
            Assert.AreEqual(PcVrOverlayView.OverlayLayer, wall.layer);
            Assert.AreEqual(0, scan.layer);
            Assert.AreEqual(0, rig.LeftEye.cullingMask & 1, "the normal scene is not drawn");
            Assert.AreEqual(0, rig.LeftEye.cullingMask & (1 << PcVrOverlayView.RightVideoLayer));
            view.Restore();
            Assert.AreEqual(0, wall.layer);
            Assert.AreNotEqual(0, rig.LeftEye.cullingMask & 1);
            Object.DestroyImmediate(wall);
            Object.DestroyImmediate(scan);
            Object.DestroyImmediate(rigObject);
        }

        private static PcVrExitChoice Hold(PcVrExitGesture g, float pitch, PcVrExitChoice gazed, float seconds)
        {
            PcVrExitChoice result = PcVrExitChoice.None;
            for (float t = 0f; t < seconds - 0.001f && result == PcVrExitChoice.None; t += 0.05f)
                result = g.Update(pitch, gazed, false, 0.05f);
            return result;
        }

        [Test]
        public void PitchIsMeasuredBelowTheHorizon()
        {
            Assert.AreEqual(60f, PcVrExitGesture.PitchDown(Quaternion.Euler(60f, 30f, 0f) * Vector3.forward), 1e-3f);
            Assert.Less(PcVrExitGesture.PitchDown(Quaternion.Euler(-20f, 0f, 0f) * Vector3.forward), 0f);
        }

        [Test]
        public void AQuickGlanceDownDoesNothing()
        {
            var g = new PcVrExitGesture();
            for (int i = 0; i < 5; i++)
            {
                Hold(g, 70f, PcVrExitChoice.None, 0.8f);
                Hold(g, 10f, PcVrExitChoice.None, 0.1f);
            }
            Assert.IsFalse(g.IsOpen);
            g.Update(70f, PcVrExitChoice.None, false, 5f);
            Assert.IsFalse(g.IsOpen, "one long hitch is not holding");
        }

        [Test]
        public void LookingDownOpensAndLookingUpCloses()
        {
            var g = new PcVrExitGesture();
            Hold(g, 45f, PcVrExitChoice.None, 3f);
            Assert.IsFalse(g.IsOpen, "not steep enough");
            Hold(g, 60f, PcVrExitChoice.None, 1.1f);
            Assert.IsTrue(g.IsOpen);
            Hold(g, 40f, PcVrExitChoice.None, 0.5f);
            Assert.IsTrue(g.IsOpen, "small head movements keep it open");
            Hold(g, 20f, PcVrExitChoice.None, 0.1f);
            Assert.IsFalse(g.IsOpen);
        }

        [Test]
        public void DwellSelectsAndMovingAwayStartsAgain()
        {
            var g = new PcVrExitGesture();
            Hold(g, 60f, PcVrExitChoice.None, 1.1f);
            Assert.AreEqual(PcVrExitChoice.None, Hold(g, 60f, PcVrExitChoice.Leave, 1.2f));
            Assert.AreEqual(PcVrExitChoice.None, Hold(g, 60f, PcVrExitChoice.Stay, 1.2f));
            Assert.AreEqual(PcVrExitChoice.Stay, Hold(g, 60f, PcVrExitChoice.Stay, 0.5f));
            Assert.IsFalse(g.IsOpen);
            Hold(g, 60f, PcVrExitChoice.None, 3f);
            Assert.IsFalse(g.IsOpen, "look up first before it can open again");
            Hold(g, 0f, PcVrExitChoice.None, 0.1f);
            Hold(g, 60f, PcVrExitChoice.None, 1.1f);
            Assert.AreEqual(PcVrExitChoice.Leave, g.Update(60f, PcVrExitChoice.Leave, true, 0.02f), "A selects at once");
        }

        [Test]
        public void ExitPanelIsBuiltOnTheOverlayLayerTowardsTheFeet()
        {
            var head = new GameObject("head").transform;
            head.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.Euler(70f, 0f, 0f));
            var exit = new PcVrExitPanel();
            for (int i = 0; i < 25; i++) Assert.AreEqual(PcVrExitChoice.None, exit.Tick(head, 0.05f));
            Assert.IsNotNull(exit.Panel);
            Assert.Less(exit.Panel.transform.position.y, 0.9f);
            foreach (Transform t in exit.Panel.GetComponentsInChildren<Transform>()) Assert.AreEqual(PcVrOverlayView.OverlayLayer, t.gameObject.layer);
            exit.Close();
            Assert.IsNull(exit.Panel);
            Object.DestroyImmediate(head.gameObject);
        }

        [Test]
        public void ReportedFieldOfViewComesFromTheRig()
        {
            var rigObject = new GameObject("rig");
            var rig = rigObject.AddComponent<StereoRig>();
            AlvrFovData l = PcVrHost.EyeFov(rig, EyeSide.Left), r = PcVrHost.EyeFov(rig, EyeSide.Right);
            Assert.Less(l.Left, 0f);
            Assert.Greater(l.Right, 0f);
            Assert.AreEqual(-l.Left, r.Right, 1e-4f, "eyes mirror each other");
            Object.DestroyImmediate(rigObject);
        }
    }
}
