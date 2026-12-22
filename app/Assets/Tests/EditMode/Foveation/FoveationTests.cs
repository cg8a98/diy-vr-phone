using System;
using DiyVr.Diagnostics;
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
        public void DefaultIsOff_BecauseTheScreenCanShowWhatLowRemoves()
        {
            // With the current lens maths the edge has under one texture pixel per screen pixel already.
            Assert.Less(FoveationMath.TexelsPerScreenPixel(_left, _left.RelLeft * 0.98, 0, 1f), 1.0);
            Assert.Greater(FoveationMath.TexelsPerScreenPixel(_left, 0, 0, 1f), 1.0);
            Assert.AreEqual(FoveationLevel.Off, FoveationMath.DefaultLevel(_p, 1f));
        }

        [Test]
        public void TexturesMuchFinerThanTheScreen_WouldAllowLow()
        {
            Assert.AreEqual(FoveationLevel.Low, FoveationMath.DefaultLevel(_p, 6f));
        }

        [Test]
        public void HeatRaisesTheLevel_NeverLowersIt_AndMediaSwitchesItOff()
        {
            Assert.AreEqual(FoveationLevel.Off, FoveationMath.Effective(FoveationLevel.Off, 0, false));
            Assert.AreEqual(FoveationLevel.Low, FoveationMath.Effective(FoveationLevel.Off, 1, false));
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
                Assert.AreEqual(FoveationLevel.Off, Fov.Level);
                tile.Select();
                Assert.AreEqual(FoveationLevel.Low, Fov.Level);
                tile.Select();
                tile.Select();
                Assert.AreEqual(FoveationLevel.High, Fov.Level);
                tile.Select();
                Assert.AreEqual(FoveationLevel.Off, Fov.Level);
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
