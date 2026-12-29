using DiyVr.Stereo;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.Thermal
{
    public class StereoRigResolutionTests
    {
        private GameObject _go;
        private StereoRig _rig;

        [SetUp]
        public void Setup()
        {
            _go = new GameObject("RigResTest");
            _rig = _go.AddComponent<StereoRig>();
            _rig.Rebuild(); // EditMode: OnEnable does not run, so build by hand
        }

        [TearDown]
        public void Teardown()
        {
            Object.DestroyImmediate(_go);
        }

        [Test]
        public void ScaleChange_ResizesTextures_KeepsCamerasAndLensProfile()
        {
            Camera left = _rig.LeftEye, right = _rig.RightEye;
            LensProfile profile = _rig.ActiveProfile;
            Vector2Int full = _rig.EyeTextureSize;
            Assume.That(full.x, Is.GreaterThan(16));

            _rig.ResolutionScale = 0.7f;

            Vector2Int small = _rig.EyeTextureSize;
            Assert.AreEqual(Mathf.Max(16, Mathf.RoundToInt(full.x * 0.7f)), small.x, 1);
            Assert.AreEqual(Mathf.Max(16, Mathf.RoundToInt(full.y * 0.7f)), small.y, 1);
            Assert.AreSame(left, _rig.LeftEye);
            Assert.AreSame(right, _rig.RightEye);
            Assert.AreSame(profile, _rig.ActiveProfile);
            Assert.AreEqual(1f, profile.renderScale, 0.0001f, "the lens profile is not changed");
            Assert.AreSame(_rig.LeftTexture, left.targetTexture);
            Assert.AreSame(_rig.RightTexture, right.targetTexture);
        }

        [Test]
        public void ScaleChange_ReleasesTheOldTextures()
        {
            RenderTexture oldL = _rig.LeftTexture, oldR = _rig.RightTexture;
            _rig.ResolutionScale = 0.85f;
            Assert.IsTrue(oldL == null, "old left texture destroyed");
            Assert.IsTrue(oldR == null, "old right texture destroyed");
            Assert.IsTrue(_rig.LeftTexture != null);
        }

        [Test]
        public void SameScale_DoesNothing()
        {
            RenderTexture l = _rig.LeftTexture;
            _rig.ResolutionScale = 1f;
            Assert.AreSame(l, _rig.LeftTexture);
        }

        [Test]
        public void Scale_IsClamped_AndNaNIgnored()
        {
            _rig.ResolutionScale = 0.1f;
            Assert.AreEqual(StereoRig.MinResolutionScale, _rig.ResolutionScale, 0.0001f);
            _rig.ResolutionScale = 5f;
            Assert.AreEqual(1f, _rig.ResolutionScale, 0.0001f);
            _rig.ResolutionScale = float.NaN;
            Assert.AreEqual(1f, _rig.ResolutionScale, 0.0001f);
        }

        [Test]
        public void EveryEyeCameraTarget_HasADepthBuffer()
        {
            int targets = 0;
            foreach (Camera c in _go.GetComponentsInChildren<Camera>(true))
            {
                if (c.targetTexture == null) continue;
                Assert.Greater(c.targetTexture.depth, 0, c.name);
                targets++;
            }
            Assert.GreaterOrEqual(targets, 2);
        }

        [Test]
        public void Rebuild_KeepsTheScale()
        {
            _rig.ResolutionScale = 0.7f;
            Vector2Int before = _rig.EyeTextureSize;
            _rig.Rebuild();
            Assert.AreEqual(before, _rig.EyeTextureSize);
            Assert.AreEqual(0.7f, _rig.ResolutionScale, 0.0001f);
        }

        [Test]
        public void ScaleChange_BeforeFirstBuild_JustStoresIt()
        {
            var go = new GameObject("Unbuilt");
            try
            {
                var rig = go.AddComponent<StereoRig>();
                rig.ResolutionScale = 0.7f;
                Assert.AreEqual(0.7f, rig.ResolutionScale, 0.0001f);
                Assert.AreEqual(Vector2Int.zero, rig.EyeTextureSize);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
