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

        private static readonly string[] Keys = { Fov.PrefsKey, Fov.ProvenKey, CrashGuard.FlagKey };
        private readonly int[] _kept = new int[3];

        private static void Forget()
        {
            foreach (var key in Keys) PlayerPrefs.DeleteKey(key);
            Fov.ForgetGuard();
            Fov.SetLevel(FoveationLevel.Off); // drops a choice not yet saved
            PlayerPrefs.DeleteKey(Fov.PrefsKey);
        }

        [SetUp]
        public void SetUp()
        {
            for (int i = 0; i < Keys.Length; i++) _kept[i] = PlayerPrefs.GetInt(Keys[i], -1);
            Forget();
            _profile = LensProfile.CreateDefault();
            _p = _profile.ToParams();
            _left = StereoGeometry.ComputeEye(_p, EyeSide.Left);
            _right = StereoGeometry.ComputeEye(_p, EyeSide.Right);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_profile);
            Forget();
            for (int i = 0; i < Keys.Length; i++)
                if (_kept[i] >= 0) PlayerPrefs.SetInt(Keys[i], _kept[i]);
        }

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
        public void CorrectedLens_GetsSharperTextures_HeatTakesThemAway_AndThePcSizeStays()
        {
            var go = new GameObject("rig");
            try
            {
                var rig = go.AddComponent<StereoRig>();
                rig.Rebuild();
                Assert.AreEqual(1.3f, rig.SharpScale);
                Vector2Int sharp = rig.EyeTextureSize, pc = rig.UnsharpenedEyeSize;
                Assert.AreEqual(sharp.x / 1.3f, pc.x, 1f);

                var old = rig.LeftTexture;
                ThermalLevelApplier.Apply(1, null, rig); // step 1: back to 1.0
                Assert.AreEqual(1f, rig.SharpScale);
                Assert.AreEqual(pc.x, rig.EyeTextureSize.x, 1);
                Assert.IsFalse(ReferenceEquals(old, rig.LeftTexture));
                ThermalLevelApplier.Apply(2, null, rig); // then the steps as before 1.25
                Assert.AreEqual(pc.x * 0.85f, rig.EyeTextureSize.x, 1.5f);
                ThermalLevelApplier.Apply(0, null, rig);
                Assert.AreEqual(sharp, rig.EyeTextureSize);
                Assert.IsFalse(rig.SetScales(1f, false)); // nothing changed: no new textures

                rig.ActiveProfile.SetLensDirection(LensProfile.OldDirection);
                rig.Rebuild();
                Assert.AreEqual(1f, rig.SharpScale);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void SharperTextures_RaiseTheCentreFrom0p68To0p88()
        {
            Assert.AreEqual(0.68, FoveationMath.TexelsPerScreenPixel(_left, 0, 0, 1f), 0.02);
            Assert.AreEqual(0.88, FoveationMath.TexelsPerScreenPixel(_left, 0, 0, StereoRig.CorrectedLensScale), 0.03);
        }

        [Test]
        public void CrashGuard_AFlagLeftBehindMeansCrashed_UntilAcknowledged()
        {
            var first = new CrashGuard();
            Assert.IsFalse(first.Crashed);
            first.BeforeApply();
            Assert.IsTrue(new CrashGuard().Crashed); // the app died here
            first.CleanPause();
            Assert.IsFalse(new CrashGuard().Crashed);
            first.BeforeApply(); // armed again after the pause
            for (int i = 0; i < 99; i++) first.Tick(0.1f);
            first.Tick(100f); // a hang counts as one frame only
            first.Tick(0.1f);
            Assert.IsFalse(new CrashGuard().Crashed);
            first.BeforeApply(); // once per app start
            Assert.IsFalse(new CrashGuard().Crashed);

            new CrashGuard().BeforeApply();
            var next = new CrashGuard();
            Assert.IsTrue(next.Crashed);
            next.Acknowledge();
            Assert.IsFalse(new CrashGuard().Crashed);
        }

        [Test]
        public void AfterACrash_ItStaysOff_UntilTheTileIsPressed_AndForgetsTheOldChoice()
        {
            PlayerPrefs.SetInt(Fov.PrefsKey, (int)FoveationLevel.High);
            PlayerPrefs.SetInt(Fov.ProvenKey, 1);
            PlayerPrefs.SetInt(CrashGuard.FlagKey, 1);
            Fov.ForgetGuard();
            Assert.IsTrue(Fov.Crashed);
            Assert.AreEqual(FoveationLevel.Off, Fov.Level);
            Fov.SetLevel(FoveationLevel.Low); // the press
            Assert.IsFalse(Fov.Crashed);
            Assert.AreEqual(FoveationLevel.Low, Fov.Level);
            Assert.AreEqual(0, PlayerPrefs.GetInt(Fov.PrefsKey, -1));
            Assert.IsFalse(Fov.Proven);
        }

        [Test]
        public void Level_IsOffByDefault_AndSavedOnlyAfterTenSeconds()
        {
            Assert.AreEqual(FoveationLevel.Off, Fov.Level);
            Fov.SetLevel(FoveationLevel.High);
            Assert.AreEqual(FoveationLevel.High, Fov.Level);
            Assert.AreEqual(0, PlayerPrefs.GetInt(Fov.PrefsKey, 0)); // a restart now gives Off
            for (int i = 0; i < 101; i++) Fov.Settle(0.1f, true);
            Assert.AreEqual((int)FoveationLevel.High, PlayerPrefs.GetInt(Fov.PrefsKey, 0));
            Assert.IsTrue(Fov.Proven);
        }

        [Test]
        public void Level_NeverConfirmedByTheDriver_IsNotProven()
        {
            Fov.SetLevel(FoveationLevel.Low);
            for (int i = 0; i < 101; i++) Fov.Settle(0.1f, false);
            Assert.IsFalse(Fov.Proven);
        }

        [Test]
        public void HeatRaisesTheLevel_NeverLowersIt_AndMediaSwitchesItOff()
        {
            Assert.AreEqual(FoveationLevel.Off, FoveationMath.Effective(FoveationLevel.Off, 0, false, true));
            Assert.AreEqual(FoveationLevel.Medium, FoveationMath.Effective(FoveationLevel.Off, 1, false, true));
            Assert.AreEqual(FoveationLevel.Off, FoveationMath.Effective(FoveationLevel.Off, 3, false, false)); // never worked here
            Assert.AreEqual(FoveationLevel.Medium, FoveationMath.Effective(FoveationLevel.Low, 2, false, true));
            Assert.AreEqual(FoveationLevel.High, FoveationMath.Effective(FoveationLevel.High, 3, false, true));
            Assert.AreEqual(FoveationLevel.Off, FoveationMath.Effective(FoveationLevel.High, 3, true, true));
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
            var go = new GameObject("fov");
            try
            {
                go.AddComponent<FoveationRunner>().Register();
                HomeEntry tile = null;
                foreach (var e in HomeMenu.Entries) if (e.Id == FoveationRunner.TileId) tile = e;
                Assert.IsNotNull(tile);
                Assert.AreEqual(FoveationLevel.Off, Fov.Level); // the default
                foreach (var next in new[] { FoveationLevel.Low, FoveationLevel.Medium, FoveationLevel.High, FoveationLevel.Off })
                {
                    tile.Select();
                    Assert.AreEqual(next, Fov.Level);
                }
                Assert.LessOrEqual(tile.StatusText().Length, 19);
                Assert.AreEqual(string.Empty, OverlayExtraLines.SecondProvider());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                HomeMenu.Unregister(FoveationRunner.TileId);
                OverlayExtraLines.SecondProvider = null;
            }
        }
    }
}
