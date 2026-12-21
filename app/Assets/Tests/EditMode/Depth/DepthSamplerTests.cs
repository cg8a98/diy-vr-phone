using DiyVr.Room;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class DepthSamplerTests
    {
        private static void Fill(FlatDepthSource src, out float[] depth, out float[] conf)
        {
            depth = new float[16 * 9];
            conf = new float[16 * 9];
            new DepthGridSampler().Fill(src, 16, 9, depth, conf);
        }

        [Test]
        public void FlatImage_GivesFlatGrid()
        {
            var src = new FlatDepthSource(160, 90) { Value = 1.25f };
            float[] d, c;
            Fill(src, out d, out c);
            foreach (float v in d) Assert.AreEqual(1.25f, v, 1e-5f);
            foreach (float v in c) Assert.AreEqual(1f, v, 1e-5f);
        }

        [Test]
        public void SingleBadPixel_IsIgnoredByTheMedian()
        {
            // 160 x 90 into 16 x 9: cell centres at x = 5 + 10 * i, y = 5 + 10 * j. Spoil the centre pixel of one cell.
            var src = new FlatDepthSource(160, 90) { Value = 2f, Override = (x, y) => x == 5 && y == 5 ? 0.2f : 2f };
            float[] d, c;
            Fill(src, out d, out c);
            Assert.AreEqual(2f, d[0], 1e-5f);
        }

        [Test]
        public void InvalidPixels_GiveAnInvalidCell()
        {
            var src = new FlatDepthSource(160, 90) { Value = 0f };
            float[] d, c;
            Fill(src, out d, out c);
            foreach (float v in d) Assert.AreEqual(0f, v);
        }

        [Test]
        public void GridCellsFollowImagePosition_TopRowIsTopOfImage()
        {
            // Left half 1 m, right half 3 m; top half 1.5 m closer.
            var src = new FlatDepthSource(160, 90) { Override = (x, y) => (x < 80 ? 1f : 3f) + (y < 45 ? 0f : 0.5f) };
            float[] d, c;
            Fill(src, out d, out c);
            Assert.AreEqual(1f, d[0], 1e-4f);
            Assert.AreEqual(3f, d[15], 1e-4f);
            Assert.AreEqual(1.5f, d[8 * 16], 1e-4f);
            Assert.AreEqual(3.5f, d[8 * 16 + 15], 1e-4f);
        }

        [Test]
        public void Confidence_IsAveragedWhenTheSourceHasIt()
        {
            var src = new FlatDepthSource(160, 90) { Value = 1f, HasConfidence = true, ConfidenceOf = (x, y) => x < 80 ? 0.2f : 0.8f };
            float[] d, c;
            Fill(src, out d, out c);
            Assert.AreEqual(0.2f, c[0], 1e-4f);
            Assert.AreEqual(0.8f, c[15], 1e-4f);
        }
    }
}
