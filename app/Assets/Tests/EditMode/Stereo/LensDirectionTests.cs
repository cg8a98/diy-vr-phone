using System;
using DiyVr.Stereo;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DiyVr.Tests
{
    /// <summary>
    /// End to end check of the lens correction (ticket 1.25): a point in the world goes through the eye camera's
    /// projection into the eye texture, the distortion mesh puts that texel on the screen, and a simulated lens says at
    /// which angle it is seen. That angle must be the point's real angle, or straight lines bend. The lens model is
    /// written out here from Cardboard's definition and deliberately does not call the app's distortion code.
    /// </summary>
    public class LensDirectionTests
    {
        // Cardboard: a screen point at radius r from the lens centre is seen at r (1 + k1 r^2 + k2 r^4).
        private static Vector2 Lens(Vector2 screen, double k1, double k2)
        {
            double r2 = screen.sqrMagnitude;
            return screen * (float)(1 + k1 * r2 + k2 * r2 * r2);
        }

        /// <summary>Largest error (in view tangents) over straight world lines seen through the mesh and the lens.</summary>
        private static double WorstError(float k1, float k2, int direction)
        {
            var profile = LensProfile.CreateDefault();
            profile.k1 = k1;
            profile.k2 = k2;
            profile.lensDirection = direction;
            var p = profile.ToParams();
            var g = StereoGeometry.ComputeEye(p, EyeSide.Left);
            Matrix4x4 projection = StereoGeometry.Projection(g, profile.nearClip, profile.farClip);
            const float aspect = 3088f / 1440f;
            Mesh mesh = StereoGeometry.BuildDistortionMesh(g, aspect, 32);
            try
            {
                Vector3[] v = mesh.vertices;
                Vector2[] uv = mesh.uv;
                int[] tris = mesh.triangles;
                double worst = 0;
                int seen = 0;
                // Vertical and horizontal lines 2 m away, as tangents. Camera space looks down -z.
                foreach (float fixedTan in new[] { -0.8f, -0.4f, 0f, 0.4f, 0.7f })
                {
                    for (int step = -20; step <= 20; step++)
                    {
                        float along = step / 20f;
                        foreach (var tan in new[] { new Vector2(fixedTan, along), new Vector2(along, fixedTan) })
                        {
                            Vector3 ndc = projection.MultiplyPoint(new Vector3(tan.x * 2f, tan.y * 2f, -2f));
                            var texel = new Vector2(ndc.x * 0.5f + 0.5f, ndc.y * 0.5f + 0.5f);
                            if (texel.x < 0 || texel.x > 1 || texel.y < 0 || texel.y > 1) continue;
                            if (!FindOnScreen(v, uv, tris, texel, out Vector2 composite)) continue; // off this eye's screen
                            // Composite space back to metres from the lens centre, then to screen-to-lens units.
                            var metres = new Vector2(
                                (float)(composite.x / aspect * (p.ScreenWidth / 2)) - g.LensCenter.x,
                                (float)(composite.y * (p.ScreenHeight / 2)) - g.LensCenter.y);
                            Vector2 perceived = Lens(metres / (float)p.ScreenToLens, k1, k2);
                            worst = Math.Max(worst, (perceived - tan).magnitude);
                            seen++;
                        }
                    }
                }
                Assert.Greater(seen, 150, "the lines must actually reach the screen");
                return worst;
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(profile);
            }
        }

        private static bool FindOnScreen(Vector3[] v, Vector2[] uv, int[] tris, Vector2 texel, out Vector2 screen)
        {
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                Vector2 e1 = uv[b] - uv[a], e2 = uv[c] - uv[a], d = texel - uv[a];
                float det = e1.x * e2.y - e1.y * e2.x;
                if (Mathf.Abs(det) < 1e-12f) continue;
                float s = (d.x * e2.y - d.y * e2.x) / det, r = (e1.x * d.y - e1.y * d.x) / det;
                if (s < -1e-5f || r < -1e-5f || s + r > 1f + 1e-5f) continue;
                screen = (Vector2)v[a] + s * (Vector2)(v[b] - v[a]) + r * (Vector2)(v[c] - v[a]);
                return true;
            }
            screen = default;
            return false;
        }

        [TestCase(0.441f, 0.156f)]
        [TestCase(0.25f, 0.05f)]
        [TestCase(0.34f, 0.55f)]
        [TestCase(0f, 0f)]
        public void StraightLines_ComeOutStraight_AtTheRightAngle(float k1, float k2)
        {
            // 0.006 in tangent is about 0.3 degrees: what the 32 x 32 mesh can do.
            Assert.Less(WorstError(k1, k2, LensProfile.CardboardDirection), k2 > 0.3f ? 0.012 : 0.006);
        }

        [Test]
        public void TheOldDirection_FailsTheSameCheck()
        {
            Assert.Greater(WorstError(0.441f, 0.156f, LensProfile.OldDirection), 0.1);
        }

        private static LensProfile Loaded(string json)
        {
            var p = LensProfile.CreateDefault();
            p.FromJson(json);
            return p;
        }

        [Test]
        public void NewProfiles_UseCardboardsDirection()
        {
            var p = LensProfile.CreateDefault();
            try
            {
                Assert.AreEqual(1, p.lensDirection);
                Assert.IsFalse(p.ToParams().ReversedLens);
            }
            finally { Object.DestroyImmediate(p); }
        }

        [TestCase("{\"k1\":0.441,\"k2\":0.156,\"ipd\":0.064}", 1)]
        [TestCase("{\"k1\":0.3,\"k2\":0.156,\"ipd\":0.064}", 0)]
        [TestCase("{\"k1\":0.441,\"k2\":0.2,\"ipd\":0.064}", 0)]
        [TestCase("{\"k1\":0.441,\"k2\":0.156,\"ipd\":0.064,\"lensDirection\":0}", 0)]
        [TestCase("{\"k1\":0.3,\"k2\":0.2,\"ipd\":0.064,\"lensDirection\":1}", 1)]
        public void OldFiles_GetTheDirectionTheyWereTunedFor_AndKeepTheirValues(string json, int direction)
        {
            var p = Loaded(json);
            try
            {
                Assert.AreEqual(direction, p.lensDirection);
                Assert.AreEqual(0.064f, p.ipd, 1e-6f);
                if (json.Contains("\"k1\":0.3")) Assert.AreEqual(0.3f, p.k1, 1e-6f);
            }
            finally { Object.DestroyImmediate(p); }
        }

        [Test]
        public void Switching_UsesDefaultsForNew_AndBringsOldNumbersBack()
        {
            var p = Loaded("{\"k1\":0.3,\"k2\":0.2}");
            try
            {
                p.SetLensDirection(LensProfile.CardboardDirection);
                Assert.AreEqual(LensProfile.DefaultK1, p.k1, 1e-6f);
                Assert.AreEqual(LensProfile.DefaultK2, p.k2, 1e-6f);
                var again = Loaded(p.ToJson()); // the old numbers survive saving
                again.SetLensDirection(LensProfile.OldDirection);
                Assert.AreEqual(0.3f, again.k1, 1e-6f);
                Assert.AreEqual(0.2f, again.k2, 1e-6f);
                Object.DestroyImmediate(again);
            }
            finally { Object.DestroyImmediate(p); }
        }
    }
}
