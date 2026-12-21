using DiyVr.Movies;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    public class StereoTests
    {
        private static void AssertRect(Rect r, float x, float y, float w, float h)
        {
            Assert.AreEqual(x, r.x, 1e-5f, "x");
            Assert.AreEqual(y, r.y, 1e-5f, "y");
            Assert.AreEqual(w, r.width, 1e-5f, "width");
            Assert.AreEqual(h, r.height, 1e-5f, "height");
        }

        [Test]
        public void Flat_both_eyes_see_everything()
        {
            AssertRect(StereoLayout.EyeRect(StereoMode.Mono2D, false, false), 0, 0, 1, 1);
            AssertRect(StereoLayout.EyeRect(StereoMode.Mono2D, true, false), 0, 0, 1, 1);
            AssertRect(StereoLayout.EyeRect(StereoMode.Mono2D, true, true), 0, 0, 1, 1);
        }

        [TestCase(StereoMode.SideBySide)]
        [TestCase(StereoMode.SideBySideHalf)]
        public void Side_by_side_left_eye_gets_left_half(StereoMode mode)
        {
            AssertRect(StereoLayout.EyeRect(mode, false, false), 0f, 0f, 0.5f, 1f);
            AssertRect(StereoLayout.EyeRect(mode, true, false), 0.5f, 0f, 0.5f, 1f);
        }

        [TestCase(StereoMode.TopBottom)]
        [TestCase(StereoMode.TopBottomHalf)]
        public void Top_bottom_left_eye_gets_top_half(StereoMode mode)
        {
            // Unity UV: v = 1 is the top of the picture.
            AssertRect(StereoLayout.EyeRect(mode, false, false), 0f, 0.5f, 1f, 0.5f);
            AssertRect(StereoLayout.EyeRect(mode, true, false), 0f, 0f, 1f, 0.5f);
        }

        [TestCase(StereoMode.SideBySide)]
        [TestCase(StereoMode.SideBySideHalf)]
        [TestCase(StereoMode.TopBottom)]
        [TestCase(StereoMode.TopBottomHalf)]
        public void Swap_exchanges_the_eyes(StereoMode mode)
        {
            Assert.AreEqual(StereoLayout.EyeRect(mode, true, false), StereoLayout.EyeRect(mode, false, true));
            Assert.AreEqual(StereoLayout.EyeRect(mode, false, false), StereoLayout.EyeRect(mode, true, true));
        }

        [Test]
        public void Inset_keeps_the_eyes_apart_at_the_seam()
        {
            var inset = new Vector2(0.001f, 0.002f);
            Rect l = StereoLayout.EyeRect(StereoMode.SideBySide, false, false, inset);
            Rect r = StereoLayout.EyeRect(StereoMode.SideBySide, true, false, inset);
            Assert.Less(l.xMax, 0.5f);
            Assert.Greater(r.xMin, 0.5f);
            Assert.AreEqual(1f, r.xMax, 1e-5f);
            Rect top = StereoLayout.EyeRect(StereoMode.TopBottom, false, false, inset);
            Rect bottom = StereoLayout.EyeRect(StereoMode.TopBottom, true, false, inset);
            Assert.Greater(top.yMin, 0.5f);
            Assert.Less(bottom.yMax, 0.5f);
            Assert.AreEqual(1f, top.yMax, 1e-5f);
        }

        [Test]
        public void Display_aspect_per_mode()
        {
            Assert.AreEqual(16f / 9f, StereoLayout.DisplayAspect(StereoMode.Mono2D, 3840, 2160), 1e-4f);
            Assert.AreEqual(16f / 9f, StereoLayout.DisplayAspect(StereoMode.SideBySide, 3840, 1080), 1e-4f, "full SBS: each eye is 1920x1080");
            Assert.AreEqual(16f / 9f, StereoLayout.DisplayAspect(StereoMode.SideBySideHalf, 1920, 1080), 1e-4f, "half SBS is stretched back");
            Assert.AreEqual(16f / 9f, StereoLayout.DisplayAspect(StereoMode.TopBottom, 1920, 2160), 1e-4f, "full OU: each eye is 1920x1080");
            Assert.AreEqual(16f / 9f, StereoLayout.DisplayAspect(StereoMode.TopBottomHalf, 1920, 1080), 1e-4f);
            Assert.AreEqual(16f / 9f, StereoLayout.DisplayAspect(StereoMode.Mono2D, 0, 0), 1e-4f, "unknown size falls back to 16:9");
        }

        [Test]
        public void Next_cycles_through_every_mode_once()
        {
            var seen = new System.Collections.Generic.HashSet<StereoMode>();
            StereoMode m = StereoMode.Mono2D;
            for (int i = 0; i < StereoLayout.ModeCount; i++) { seen.Add(m); m = StereoLayout.Next(m); }
            Assert.AreEqual(StereoLayout.ModeCount, seen.Count);
            Assert.AreEqual(StereoMode.Mono2D, m);
            foreach (var mode in seen) Assert.IsNotEmpty(StereoLayout.Label(mode));
        }

        [TestCase("Movie.2012.1080p.HSBS.mkv", StereoMode.SideBySideHalf)]
        [TestCase("Movie (2012) [H-SBS].mp4", StereoMode.SideBySideHalf)]
        [TestCase("Movie Half-SBS.mkv", StereoMode.SideBySideHalf)]
        [TestCase("Movie.Half.SideBySide.mkv", StereoMode.SideBySideHalf)]
        [TestCase("Movie.SBS.3D.mkv", StereoMode.SideBySide)]
        [TestCase("Movie Full SBS.mkv", StereoMode.SideBySide)]
        [TestCase("Movie.FSBS.mkv", StereoMode.SideBySide)]
        [TestCase("Movie side-by-side.mkv", StereoMode.SideBySide)]
        [TestCase("Movie.OU.mkv", StereoMode.TopBottom)]
        [TestCase("Movie.TAB.mkv", StereoMode.TopBottom)]
        [TestCase("Movie Over-Under.mkv", StereoMode.TopBottom)]
        [TestCase("Movie.Top.Bottom.mkv", StereoMode.TopBottom)]
        [TestCase("Movie.HOU.mkv", StereoMode.TopBottomHalf)]
        [TestCase("Movie.H-OU.mkv", StereoMode.TopBottomHalf)]
        [TestCase("Movie.HTAB.mkv", StereoMode.TopBottomHalf)]
        [TestCase("Movie Half-TAB.mkv", StereoMode.TopBottomHalf)]
        [TestCase("Movie.Half.Over.Under.mkv", StereoMode.TopBottomHalf)]
        [TestCase("Movie.3D.1080p.mkv", StereoMode.SideBySideHalf)]
        [TestCase("Movie.2012.1080p.BluRay.x264.mkv", StereoMode.Mono2D)]
        [TestCase("Absolutely Bouncy.mkv", StereoMode.Mono2D)]
        [TestCase("", StereoMode.Mono2D)]
        [TestCase(null, StereoMode.Mono2D)]
        public void Guess_from_file_name(string name, StereoMode expected)
        {
            Assert.AreEqual(expected, StereoModeGuess.FromName(name));
        }

        [Test]
        public void Refine_picks_full_or_half_from_the_frame_shape()
        {
            Assert.AreEqual(StereoMode.SideBySide, StereoModeGuess.Refine(StereoMode.SideBySideHalf, 3840, 1080));
            Assert.AreEqual(StereoMode.SideBySideHalf, StereoModeGuess.Refine(StereoMode.SideBySide, 1920, 1080));
            Assert.AreEqual(StereoMode.TopBottom, StereoModeGuess.Refine(StereoMode.TopBottomHalf, 1920, 2160));
            Assert.AreEqual(StereoMode.TopBottomHalf, StereoModeGuess.Refine(StereoMode.TopBottom, 1920, 1080));
            Assert.AreEqual(StereoMode.Mono2D, StereoModeGuess.Refine(StereoMode.Mono2D, 3840, 1080));
            Assert.AreEqual(StereoMode.SideBySide, StereoModeGuess.Refine(StereoMode.SideBySide, 0, 0), "unknown size changes nothing");
        }
    }
}
