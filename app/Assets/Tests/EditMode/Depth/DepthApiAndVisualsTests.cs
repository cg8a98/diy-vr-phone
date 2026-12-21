using DiyVr.Home;
using DiyVr.Room;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    public class DepthApiAndVisualsTests
    {
        [TearDown]
        public void Clean()
        {
            PlayerPrefs.DeleteKey("DiyVr.DepthWarnings.On");
            PlayerPrefs.DeleteKey("DiyVr.DepthWarnings.AutoPeek");
        }

        [Test]
        public void Api_ToggleAndAutoPeekAreRemembered_AndNoHazardAnswersFalse()
        {
            DepthWarnings.SetOn(true);
            DepthWarnings.SetAutoPeek(false);
            Assert.IsTrue(DepthWarnings.IsOn);
            Assert.IsFalse(DepthWarnings.AutoPeek, "auto peek is off unless asked for");
            Assert.IsFalse(DepthWarnings.Toggle());
            Assert.IsFalse(DepthWarnings.IsOn);
            Assert.AreEqual(0, PlayerPrefs.GetInt("DiyVr.DepthWarnings.On", 1));
            Assert.IsTrue(DepthWarnings.Toggle());
            Assert.IsTrue(DepthWarnings.ToggleAutoPeek());
            Assert.AreEqual(1, PlayerPrefs.GetInt("DiyVr.DepthWarnings.AutoPeek", 0));
            DepthWarnings.SetAutoPeek(false);
            Vector3 dir; float dist;
            Assert.IsFalse(DepthWarnings.HasHazard);
            Assert.IsFalse(DepthWarnings.Nearest(out dir, out dist));
            Assert.IsNotNull(DepthWarnings.Status);
        }

        [Test]
        public void HomeTiles_AreRegisteredInTheRightGroups()
        {
            DepthBootstrap.RegisterTiles();
            try
            {
                HomeEntry d = HomeMenu.Find("room.depthwarnings");
                HomeEntry a = HomeMenu.Find("room.autopeek");
                HomeEntry p = HomeMenu.Find("view.peek");
                Assert.IsNotNull(d); Assert.IsNotNull(a); Assert.IsNotNull(p);
                Assert.AreEqual(HomeMenu.GroupRoom, d.Group);
                Assert.AreEqual(HomeMenu.GroupRoom, a.Group);
                Assert.AreEqual(HomeMenu.GroupView, p.Group);
                Assert.IsTrue(p.CloseMenuOnSelect);
                Assert.AreEqual("Off", p.StatusText());
                DepthWarnings.SetOn(true);
                Assert.AreEqual("On", d.StatusText());
                d.Select();
                Assert.AreEqual("Off", d.StatusText());
                p.Select(); // no app running: must not throw
            }
            finally
            {
                HomeMenu.Unregister("room.depthwarnings");
                HomeMenu.Unregister("room.autopeek");
                HomeMenu.Unregister("view.peek");
            }
        }

        [Test]
        public void CameraPeek_WithoutTheApp_DoesNothing()
        {
            CameraPeek.Peek(1f);
            CameraPeek.Toggle();
            Assert.IsFalse(CameraPeek.IsPeeking);
        }

        [Test]
        public void Layout_InViewAndEdgeArrow()
        {
            Assert.IsTrue(DepthWarningLayout.InView(Vector3.forward));
            Assert.IsTrue(DepthWarningLayout.InView(new Vector3(0.3f, 0f, 1f)));
            Assert.IsFalse(DepthWarningLayout.InView(new Vector3(1f, 0f, 0.2f)));
            Assert.IsFalse(DepthWarningLayout.InView(Vector3.back));
            Assert.IsFalse(DepthWarningLayout.InView(Vector3.up));

            float rot;
            DepthWarningLayout.ArrowPosition(Vector3.right, out rot);
            Assert.AreEqual(-90f, rot, 1e-3f);
            Vector3 p = DepthWarningLayout.ArrowPosition(Vector3.left, out rot);
            Assert.AreEqual(90f, rot, 1e-3f);
            Assert.Less(p.x, 0f);
            DepthWarningLayout.ArrowPosition(Vector3.up, out rot);
            Assert.AreEqual(0f, rot, 1e-3f);
            DepthWarningLayout.ArrowPosition(Vector3.back, out rot); // straight behind: any sensible answer, no NaN
            Assert.IsFalse(float.IsNaN(rot));
        }

        [Test]
        public void Layout_GlowStaysSmall_AndLabelIndexIsClamped()
        {
            Assert.AreEqual(0.35f, DepthWarningLayout.GlowDistance(0.1f), 1e-4f);
            Assert.AreEqual(0.9f, DepthWarningLayout.GlowDistance(5f), 1e-4f);
            // Never wider than about 25 degrees at its own distance.
            float d = DepthWarningLayout.GlowDistance(0.8f);
            float widthDegrees = 2f * Mathf.Atan(0.5f * d * DepthWarningLayout.GlowWidthPerMetre / d) * Mathf.Rad2Deg;
            Assert.Less(widthDegrees, 30f);
            Assert.AreEqual(8, DepthWarningLayout.LabelIndex(0.8f));
            Assert.AreEqual(20, DepthWarningLayout.LabelIndex(7f));
            Assert.AreEqual(0, DepthWarningLayout.LabelIndex(-1f));
        }

        [Test]
        public void Visuals_BuildShowGlowArrowAndFade()
        {
            var v = new DepthWarningVisuals();
            var headGo = new GameObject("TestHead");
            try
            {
                Assume.That(Shader.Find("Sprites/Default") != null, "Sprites/Default shader missing in this test environment");
                Assert.IsTrue(v.Build());
                Assert.IsNotNull(v.Root.GetComponentInChildren<TextMesh>(true));
                Assert.IsFalse(v.GlowShown);
                Assert.IsFalse(v.ArrowShown);

                v.Update(true, Vector3.forward, 0.8f, headGo.transform, 0.1f, 0f);
                Assert.Greater(v.Alpha, 0f);
                Assert.Less(v.Alpha, 1f, "fades in, not pops in");
                Assert.IsTrue(v.GlowShown);
                Assert.IsFalse(v.ArrowShown);

                v.Update(true, Vector3.right, 0.8f, headGo.transform, 1f, 0f);
                Assert.AreEqual(1f, v.Alpha, 1e-4f);
                Assert.IsTrue(v.ArrowShown, "out of view: an arrow at the edge");
                Assert.IsFalse(v.GlowShown);

                v.Update(false, Vector3.right, 0.8f, headGo.transform, 1f, 0f);
                Assert.AreEqual(0f, v.Alpha, 1e-4f);
                Assert.IsFalse(v.ArrowShown);
                Assert.IsFalse(v.GlowShown);
            }
            finally
            {
                v.Destroy();
                Object.DestroyImmediate(headGo);
            }
        }
    }
}
