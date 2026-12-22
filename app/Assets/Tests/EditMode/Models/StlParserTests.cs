using System;
using DiyVr.Models;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.ModelViewing
{
    public class StlParserTests
    {
        private static void Near(Vector3 expected, Vector3 actual, string what = null)
        {
            Assert.Less((expected - actual).magnitude, 1e-4f, what + " expected " + expected + " was " + actual);
        }

        // Hand calculated for a Y-up part: STL (x, y, z) becomes Unity (x, y, -z), then the middle of the box
        // (5, 10, -15) is taken off.
        private static void AssertCorner(StlResult r)
        {
            Assert.IsNull(r.Error);
            Assert.AreEqual(4, r.Triangles);
            Near(new Vector3(10, 20, 30), r.Size, "size: width, height, depth");
            var v = r.Vertices;
            Vector3 o = new Vector3(-5, -10, 15), x = new Vector3(5, -10, 15), y = new Vector3(-5, 10, 15), z = new Vector3(-5, -10, -15);
            // First face in the file is O, Y, X: two corners are swapped to keep the outside outside.
            Near(o, v[0], "corner"); Near(x, v[1], "the 10 leg points right"); Near(y, v[2], "the 20 leg points up");
            Near(z, v[4], "the 30 leg points to the front, towards the viewer (-z)");

            // Unity's own rule: cross(b - a, c - a) points out of the part, on every face.
            Vector3 inside = (o + x + y + z) / 4f;
            for (int i = 0; i < v.Length; i += 3)
            {
                Vector3 normal = Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]);
                Assert.Greater(Vector3.Dot(normal, (v[i] + v[i + 1] + v[i + 2]) / 3f - inside), 0f, "face " + i / 3);
            }
            // Not mirrored: right-handed in the file (+6000), so the same shape counts -6000 in left-handed Unity.
            Assert.AreEqual(-6000f, Vector3.Dot(Vector3.Cross(x - o, y - o), z - o), 0.1f, "test corners");
            Assert.AreEqual(-6000f, Vector3.Dot(Vector3.Cross(StlParser.ToUnity(10, 0, 0), StlParser.ToUnity(0, 20, 0)), StlParser.ToUnity(0, 0, 30)), 0.1f);
        }

        [Test]
        public void Binary_ReadsSizeAxesAndWinding() { AssertCorner(StlParser.Parse(TestShapes.Binary(TestShapes.Corner))); }

        [Test]
        public void Ascii_ReadsTheSame() { AssertCorner(StlParser.Parse(TestShapes.Bytes(TestShapes.Ascii(TestShapes.Corner)))); }

        [Test]
        public void BinaryWithSolidHeader_IsReadAsBinary() { AssertCorner(StlParser.Parse(TestShapes.Binary(TestShapes.Corner, "solid SolidWorks"))); }

        [Test]
        public void LyingCount_IsNotTrusted()
        {
            AssertCorner(StlParser.Parse(TestShapes.Binary(TestShapes.Corner, "liar", 999999999)));
            AssertCorner(StlParser.Parse(TestShapes.Binary(TestShapes.Corner, "liar", 1)));
        }

        [Test]
        public void CutShortOrNonsense_GivesAReadableError()
        {
            byte[] whole = TestShapes.Binary(TestShapes.Corner);
            var cut = new byte[whole.Length - 7];
            Array.Copy(whole, cut, cut.Length);
            StringAssert.Contains("cut short", StlParser.Parse(cut).Error);
            string text = TestShapes.Ascii(TestShapes.Corner);
            StringAssert.Contains("cut short", StlParser.Parse(TestShapes.Bytes(text.Substring(0, text.Length / 2))).Error);
            StringAssert.Contains("cut short", StlParser.Parse(TestShapes.Bytes("solid a\nfacet\nouter loop\nvertex 1 2")).Error);
            Assert.IsNotNull(StlParser.Parse(TestShapes.Bytes("hello")).Error);
            Assert.IsNotNull(StlParser.Parse(new byte[0]).Error);
            Assert.IsNotNull(StlParser.Parse(TestShapes.Binary(new Vector3[0])).Error, "no triangles");
        }

        [Test]
        public void BrokenAndFlatTriangles_AreDropped()
        {
            var v = new Vector3[TestShapes.Corner.Length + 9];
            TestShapes.Corner.CopyTo(v, 0);
            int n = TestShapes.Corner.Length;
            v[n] = new Vector3(float.NaN, 0, 0); v[n + 1] = Vector3.right; v[n + 2] = Vector3.up;
            v[n + 3] = Vector3.zero; v[n + 4] = Vector3.right; v[n + 5] = Vector3.right * 2; // a line
            v[n + 6] = new Vector3(float.PositiveInfinity, 0, 0); v[n + 7] = Vector3.right; v[n + 8] = Vector3.up;
            foreach (byte[] file in new[] { TestShapes.Binary(v), TestShapes.Bytes(TestShapes.Ascii(v)) })
            {
                StlResult r = StlParser.Parse(file);
                AssertCorner(r);
                Assert.AreEqual(3, r.Dropped);
            }
        }

        [Test]
        public void TooManyTriangles_IsRefused()
        {
            StringAssert.Contains("300,000", StlParser.Parse(TestShapes.Binary(TestShapes.Corner), 3).Error);
            StringAssert.Contains("300,000", StlParser.Parse(TestShapes.Bytes(TestShapes.Ascii(TestShapes.Corner)), 3).Error);
            Assert.IsNull(StlParser.Parse(TestShapes.Binary(TestShapes.Corner), 4).Error);
        }
    }
}
