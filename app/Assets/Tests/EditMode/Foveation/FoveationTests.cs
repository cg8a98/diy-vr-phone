using System;
using DiyVr.Diagnostics;
using DiyVr.Eyes.App;
using DiyVr.Foveation.Eyes;
using DiyVr.Foveation;
using DiyVr.Home;
using DiyVr.Stereo;
using DiyVr.Thermal;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.Foveation
{
    using Fov = DiyVr.Foveation.Foveation;

    public class FoveationTests
    {
        private LensProfile _profile;
        private StereoParams _p;
        private EyeGeometry _left, _right;

        [SetUp]
        public void SetUp()
        {
            _profile = LensProfile.CreateDefault();
            _p = _profile.ToParams();
            _left = StereoGeometry.ComputeEye(_p, EyeSide.Left);
            _right = StereoGeometry.ComputeEye(_p, EyeSide.Right);
        }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(_profile); }

        [Test]
        public void SharpSpot_IsTheLensCentre_NotThePictureCentre()
        {
            Vector2 l = FoveationMath.LensCentreNdc(_left), r = FoveationMath.LensCentreNdc(_right);
            Vector2 uv = StereoGeometry.ScreenToTextureUV(_left, 0, 0);
            Assert.AreEqual(uv.x * 2 - 1, l.x, 1e-5);
            Assert.AreEqual(uv.y * 2 - 1, l.y, 1e-5);
            Assert.Greater(Mathf.Abs(l.x), 0.05f); // lenses are closer together than the half screens
            Assert.AreEqual(-l.x, r.x, 1e-5);
            var p = FoveationMath.Params(_left, FoveationLevel.High, Vector2.zero);
            Assert.AreEqual(l.x, p.FocalX, 1e-6);
        }

        [TestCase(FoveationLevel.Low)]
        [TestCase(FoveationLevel.Medium)]
        [TestCase(FoveationLevel.High)]
        public void Density_IsFullInsideTheSharpAngle_AndHalfAtTheHalfAngle(FoveationLevel level)
        {
            var shape = FoveationMath.Shape(level);
            var p = FoveationMath.Params(_left, level, Vector2.zero);
            Assert.GreaterOrEqual(p.Area, 0f);
            foreach (var dir in new[] { new Vector2(1, 0), new Vector2(0, 1), new Vector2(-0.6f, -0.8f) })
            {
                Assert.AreEqual(1.0, At(p, dir, shape.FullDegrees - 0.2), 1e-6);
                Assert.AreEqual(0.5, At(p, dir, shape.HalfDegrees), 1e-4);
            }
        }

        private double At(FoveationParams p, Vector2 dir, double degrees)
        {
            float t = (float)Math.Tan(degrees * Math.PI / 180.0);
            Vector2 n = FoveationMath.Ndc(_left, dir.x * t, dir.y * t);
            return p.Density(n.x, n.y);
        }

        [Test]
        public void Levels_ShadeLessAndLess()
        {
            double last = 1.0;
            foreach (var level in new[] { FoveationLevel.Off, FoveationLevel.Low, FoveationLevel.Medium, FoveationLevel.High })
            {
                double share = FoveationMath.ShadedShare(FoveationMath.Params(_left, level, Vector2.zero));
                if (level == FoveationLevel.Off) Assert.AreEqual(1.0, share, 1e-9);
                else Assert.Less(share, last);
                last = share;
            }
            Assert.Less(last, 0.75); // High must be worth having
        }

        [Test]
        public void SharperMiddle_CostsAboutAsMuchAsBefore_WithTheDefaultLevel()
        {
            double share = FoveationMath.ShadedShare(FoveationMath.Params(_left, FoveationLevel.Low, Vector2.zero));
            double cost = share * FoveationMath.SharpScale * FoveationMath.SharpScale;
            Assert.AreEqual(1.0, cost, 0.05);
            double before = FoveationMath.TexelsPerScreenPixel(_left, 0, 0, 1f);
            Assert.AreEqual(0.68, before, 0.02);
            Assert.AreEqual(before * FoveationMath.SharpScale, FoveationMath.TexelsPerScreenPixel(_left, 0, 0, FoveationMath.SharpScale), 1e-3);
        }

        [TestCase(true, FoveationLevel.Low, false, false, 1.3f)]
        [TestCase(true, FoveationLevel.High, false, false, 1.3f)]
        [TestCase(false, FoveationLevel.Low, false, false, 1f)] // not supported or not confirmed yet
        [TestCase(true, FoveationLevel.Off, false, false, 1f)]
        [TestCase(true, FoveationLevel.Low, true, false, 1f)]   // film, PC VR, big screen
        [TestCase(true, FoveationLevel.Low, false, true, 1f)]   // old lens correction
        public void BiggerPicture_OnlyWhereItIsPaidFor(bool working, FoveationLevel chosen, bool media, bool oldLens, float scale)
        {
            Assert.AreEqual(scale, FoveationMath.RenderScale(working, chosen, media, oldLens));
        }

        [Test]
        public void SharpScale_AndHeatScale_Multiply_AndThePcSizeStays()
        {
            var go = new GameObject("rig");
            try
            {
                var rig = go.AddComponent<StereoRig>();
                rig.Rebuild();
                Vector2Int plain = rig.EyeTextureSize;
                var old = rig.LeftTexture;
                Assert.IsTrue(rig.SetScales(1f, 1.3f));
                Assert.AreEqual(plain.x * 1.3f, rig.EyeTextureSize.x, 1f);
                Assert.AreEqual(plain.x, rig.UnsharpenedEyeSize.x, 1);
                Assert.IsFalse(ReferenceEquals(old, rig.LeftTexture));
                rig.ResolutionScale = 0.7f; // the heat step keeps the extra
                Assert.AreEqual(plain.x * 0.91f, rig.EyeTextureSize.x, 1.5f);
                Assert.IsFalse(rig.SetScales(0.7f, 1.3f)); // nothing changed: no new textures
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void HeatRaisesTheLevel_NeverLowersIt_AndMediaSwitchesItOff()
        {
            Assert.AreEqual(FoveationLevel.Off, FoveationMath.Effective(FoveationLevel.Off, 0, false));
            Assert.AreEqual(FoveationLevel.Medium, FoveationMath.Effective(FoveationLevel.Off, 1, false));
            Assert.AreEqual(FoveationLevel.Medium, FoveationMath.Effective(FoveationLevel.Low, 2, false));
            Assert.AreEqual(FoveationLevel.High, FoveationMath.Effective(FoveationLevel.High, 3, false));
            Assert.AreEqual(FoveationLevel.Off, FoveationMath.Effective(FoveationLevel.High, 3, true));
        }

        [Test]
        public void Gaze_FollowsQuickly_AndReturnsWithoutAJump()
        {
            var blend = new GazeBlend();
            var target = new Vector2(0.4f, 0.1f);
            for (int i = 0; i < 120; i++) blend.Step(1f / 60f, true, target);
            Assert.AreEqual(target.x, blend.Tan.x, 1e-3);
            Assert.AreEqual(FoveationMath.FollowScale, blend.AngleScale, 1e-2);

            Vector2 tan = blend.Tan;
            float scale = blend.AngleScale;
            blend.Step(1f / 60f, false, Vector2.zero);
            Assert.Less(Vector2.Distance(tan, blend.Tan), 0.03f); // the centre only drifts
            Assert.Greater(blend.AngleScale, scale);             // while the sharp area grows
            for (int i = 0; i < 180; i++) blend.Step(1f / 60f, false, Vector2.zero);
            Assert.AreEqual(0f, blend.Tan.magnitude, 1e-3);
            Assert.AreEqual(1f, blend.AngleScale, 1e-3);
        }

        [Test]
        public void HeatStep_ReachesSharpCentre()
        {
            ThermalLevelApplier.Apply(2, null, null);
            Assert.AreEqual(2, Fov.HeatStep);
            ThermalLevelApplier.Apply(0, null, null);
            Assert.AreEqual(0, Fov.HeatStep);
        }

        [Test]
        public void RecreatedEyeTextures_AreNewOnesOfTheSameSize()
        {
            var go = new GameObject("rig");
            try
            {
                var rig = go.AddComponent<StereoRig>();
                rig.Rebuild();
                var old = rig.LeftTexture;
                var size = rig.EyeTextureSize;
                rig.RecreateEyeTextures();
                Assert.IsFalse(ReferenceEquals(old, rig.LeftTexture));
                Assert.AreEqual(size, rig.EyeTextureSize);
                Assert.AreSame(rig.LeftTexture, rig.LeftEye.targetTexture);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void EyeFollowing_IsOfferedForRealCamerasOnly_AndIsOffByDefault()
        {
            Assert.IsFalse(SharpCentreEyes.Offered(null, true));
            Assert.IsFalse(SharpCentreEyes.Offered(EyeSourceKind.TestEyes, true));
            Assert.IsFalse(SharpCentreEyes.Offered(EyeSourceKind.Cameras, false));
            Assert.IsTrue(SharpCentreEyes.Offered(EyeSourceKind.Cameras, true));
            var go = new GameObject("eyes");
            try
            {
                var bridge = go.AddComponent<SharpCentreEyes>();
                bridge.Offer(true);
                Assert.AreEqual("Off", HomeMenu.Find(SharpCentreEyes.TileId).StatusText());
                Assert.IsNotNull(Fov.Gaze);
                bridge.Offer(false);
                Assert.IsTrue(HomeMenu.Find(SharpCentreEyes.TileId) == null);
                Assert.IsTrue(Fov.Gaze == null);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void Tile_StepsThroughTheLevels_AndItsStatusFits()
        {
            int saved = PlayerPrefs.GetInt(Fov.PrefsKey, -1);
            var go = new GameObject("fov");
            try
            {
                PlayerPrefs.DeleteKey(Fov.PrefsKey);
                go.AddComponent<FoveationRunner>().Register();
                HomeEntry tile = null;
                foreach (var e in HomeMenu.Entries) if (e.Id == FoveationRunner.TileId) tile = e;
                Assert.IsNotNull(tile);
                Assert.AreEqual(FoveationLevel.Low, Fov.Level); // the default
                tile.Select();
                Assert.AreEqual(FoveationLevel.Medium, Fov.Level);
                tile.Select();
                Assert.AreEqual(FoveationLevel.High, Fov.Level);
                tile.Select();
                Assert.AreEqual(FoveationLevel.Off, Fov.Level);
                tile.Select();
                Assert.AreEqual(FoveationLevel.Low, Fov.Level);
                Assert.LessOrEqual(tile.StatusText().Length, 19);
                Assert.AreEqual(string.Empty, OverlayExtraLines.SecondProvider());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                HomeMenu.Unregister(FoveationRunner.TileId);
                OverlayExtraLines.SecondProvider = null;
                if (saved < 0) PlayerPrefs.DeleteKey(Fov.PrefsKey); else PlayerPrefs.SetInt(Fov.PrefsKey, saved);
            }
        }
    }
}
