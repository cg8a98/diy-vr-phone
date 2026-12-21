using DiyVr.Movies;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    public class ScreenTests
    {
        [Test]
        public void Defaults_are_three_metres_away()
        {
            var s = new ScreenSettings();
            Assert.AreEqual(3f, s.Distance, 1e-5f);
            Assert.AreEqual(Mathf.Atan(2f / 3f) * 2f * Mathf.Rad2Deg, ScreenGeometry.HorizontalAngleDegrees(0f + 4f, 3f, 0f), 1e-3f);
            Assert.AreEqual(StereoMode.Mono2D, s.Stereo);
            Assert.IsTrue(s.DarkRoom);
        }

        [Test]
        public void Settings_are_clamped()
        {
            var s = new ScreenSettings { Distance = 100f, Width = 0f, Curvature = 7f };
            Assert.AreEqual(ScreenSettings.MaxDistance, s.Distance);
            Assert.AreEqual(ScreenSettings.MinWidth, s.Width);
            Assert.AreEqual(1f, s.Curvature);
            s.Distance = -3f; s.Width = 99f; s.Curvature = -1f;
            Assert.AreEqual(ScreenSettings.MinDistance, s.Distance);
            Assert.AreEqual(ScreenSettings.MaxWidth, s.Width);
            Assert.AreEqual(0f, s.Curvature);
        }

        [Test]
        public void Height_follows_the_aspect()
        {
            Assert.AreEqual(2.25f, ScreenGeometry.Height(4f, 16f / 9f), 1e-4f);
            Assert.AreEqual(4f / 2.39f, ScreenGeometry.Height(4f, 2.39f), 1e-4f);
            Assert.AreEqual(2.25f, ScreenGeometry.Height(4f, 0f), 1e-4f, "bad aspect falls back to 16:9");
        }

        [Test]
        public void Flat_screen_is_a_flat_plane_at_the_distance()
        {
            Vector3 mid = ScreenGeometry.Point(0.5f, 0.5f, 4f, 2f, 3f, 0f);
            Vector3 left = ScreenGeometry.Point(0f, 0.5f, 4f, 2f, 3f, 0f);
            Vector3 topRight = ScreenGeometry.Point(1f, 1f, 4f, 2f, 3f, 0f);
            Assert.AreEqual(new Vector3(0, 0, 3), mid);
            Assert.AreEqual(new Vector3(-2, 0, 3), left);
            Assert.AreEqual(new Vector3(2, 1, 3), topRight);
        }

        [Test]
        public void Curved_screen_middle_stays_at_the_distance_and_edges_come_closer()
        {
            Vector3 mid = ScreenGeometry.Point(0.5f, 0.5f, 6f, 3f, 3f, 0.5f);
            Vector3 edge = ScreenGeometry.Point(0f, 0.5f, 6f, 3f, 3f, 0.5f);
            Assert.AreEqual(3f, mid.z, 1e-5f);
            Assert.Less(edge.z, 3f);
            Assert.Greater(edge.z, 0f);
            // Every point of the arc is the same distance from the arc's centre (distance - radius behind the head's forward axis).
            float r = ScreenGeometry.Radius(3f, 0.5f);
            Vector3 centre = new Vector3(0, 0, 3f - r);
            Assert.AreEqual(r, Vector3.Distance(new Vector3(edge.x, 0, edge.z), centre), 1e-3f);
            // Arc length is kept: the picture is not stretched.
            Assert.AreEqual(6f / 2f, r * Mathf.Asin(edge.x / -r) , 1e-3f);
        }

        [Test]
        public void Full_curvature_wraps_around_the_viewer()
        {
            Assert.AreEqual(3f, ScreenGeometry.Radius(3f, 1f), 1e-5f);
            Vector3 edge = ScreenGeometry.Point(1f, 0.5f, 3f * Mathf.PI, 2f, 3f, 1f); // half a circle: the edge is level with the viewer
            Assert.AreEqual(3f, edge.x, 1e-3f);
            Assert.AreEqual(0f, edge.z, 1e-3f);
            Assert.AreEqual(180f, ScreenGeometry.HorizontalAngleDegrees(3f * Mathf.PI, 3f, 1f), 0.1f);
        }

        [Test]
        public void Curving_makes_the_screen_cover_a_wider_angle()
        {
            float flat = ScreenGeometry.HorizontalAngleDegrees(8f, 3f, 0f);
            float curved = ScreenGeometry.HorizontalAngleDegrees(8f, 3f, 0.5f);
            Assert.Greater(curved, flat);
        }

        [Test]
        public void Mesh_is_valid_and_faces_the_viewer()
        {
            Vector3[] v; Vector2[] uv; int[] t;
            ScreenGeometry.Build(4f, 2.25f, 3f, 0.3f, out v, out uv, out t);
            Assert.AreEqual((ScreenGeometry.Columns + 1) * 2, v.Length);
            Assert.AreEqual(v.Length, uv.Length);
            Assert.AreEqual(ScreenGeometry.Columns * 6, t.Length);
            foreach (int i in t) Assert.That(i, Is.InRange(0, v.Length - 1));
            Assert.AreEqual(new Vector2(0, 0), uv[0]);
            Assert.AreEqual(new Vector2(1, 1), uv[v.Length - 1]);
            // Bottom-left is left of and below top-right.
            Assert.Less(v[0].x, v[v.Length - 1].x);
            Assert.Less(v[0].y, v[v.Length - 1].y);
            // Unity front faces are clockwise as seen from the viewer: the normal of a face points back at the viewer (-z).
            for (int k = 0; k < t.Length; k += 3)
            {
                Vector3 n = Vector3.Cross(v[t[k + 1]] - v[t[k]], v[t[k + 2]] - v[t[k]]);
                Assert.Less(n.z, 0f, "triangle " + k / 3);
            }
        }

        [Test]
        public void Subtitle_keeps_the_same_visual_size_at_any_distance()
        {
            float near = ScreenGeometry.SubtitleLineHeight(2f, 1f);
            float far = ScreenGeometry.SubtitleLineHeight(8f, 1f);
            Assert.AreEqual(near / 2f, far / 8f, 1e-5f);
            Assert.Greater(Mathf.Atan(near / 2f) * Mathf.Rad2Deg, 1.5f, "big enough to read");
            Assert.AreEqual(near * 2f, ScreenGeometry.SubtitleLineHeight(2f, 2f), 1e-5f);
        }

        [Test]
        public void Subtitle_sits_in_front_of_the_screen_near_its_bottom_edge()
        {
            Vector3 p = ScreenGeometry.SubtitlePosition(2.25f, 3f);
            Assert.AreEqual(0f, p.x);
            Assert.Less(p.z, 3f);
            Assert.Greater(p.y, -2.25f * 0.5f);
            Assert.Less(p.y, 0f);
        }

        [Test]
        public void Eye_index_tells_the_right_camera_from_everything_else()
        {
            var l = new GameObject("l").AddComponent<Camera>();
            var r = new GameObject("r").AddComponent<Camera>();
            var other = new GameObject("o").AddComponent<Camera>();
            try
            {
                Assert.AreEqual(0f, CinemaScreen.EyeIndexFor(l, l, r));
                Assert.AreEqual(1f, CinemaScreen.EyeIndexFor(r, l, r));
                Assert.AreEqual(0f, CinemaScreen.EyeIndexFor(other, l, r));
                Assert.AreEqual(0f, CinemaScreen.EyeIndexFor(null, l, r));
                Assert.AreEqual(0f, CinemaScreen.EyeIndexFor(r, null, null));
            }
            finally
            {
                Object.DestroyImmediate(l.gameObject); Object.DestroyImmediate(r.gameObject); Object.DestroyImmediate(other.gameObject);
            }
        }
    }
}
