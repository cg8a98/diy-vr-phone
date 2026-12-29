using DiyVr.Core;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    public class SimpleMeshTests
    {
        [TestCase(PrimitiveType.Quad, 1f, 1f, 0f)]
        [TestCase(PrimitiveType.Cube, 1f, 1f, 1f)]
        [TestCase(PrimitiveType.Sphere, 1f, 1f, 1f)]
        [TestCase(PrimitiveType.Cylinder, 1f, 2f, 1f)]
        public void Shapes_HaveUnitysSizes_NoCollider_AndFaceOutwards(PrimitiveType type, float x, float y, float z)
        {
            GameObject go = SimpleMesh.Create(type, "shape");
            try
            {
                Assert.IsNull(go.GetComponent<Collider>());
                Assert.IsNotNull(go.GetComponent<MeshRenderer>());
                Mesh m = go.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(x, m.bounds.size.x, 0.01f);
                Assert.AreEqual(y, m.bounds.size.y, 0.01f);
                Assert.AreEqual(z, m.bounds.size.z, 0.01f);
                Vector3[] v = m.vertices, n = m.normals;
                int[] t = m.triangles;
                Assert.Greater(t.Length, 0);
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 face = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    Assert.Greater(Vector3.Dot(face, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]), 0f, "triangle " + i / 3 + " is inside out");
                }
            }
            finally { Object.DestroyImmediate(go); }
        }
    }

    public class DisplayModeApplyTests
    {
        [Test]
        public void AMissingWindowOrAttributes_IsNamed_NotThrown()
        {
            int applied = 0;
            Assert.AreEqual("no window", AndroidDisplayMode.ApplyToWindow<object, object>(
                () => null, w => new object(), a => { }, (w, a) => applied++));
            Assert.AreEqual("no window attributes", AndroidDisplayMode.ApplyToWindow<object, object>(
                () => new object(), w => null, a => { }, (w, a) => applied++));
            Assert.AreEqual(0, applied);
            Assert.IsNull(AndroidDisplayMode.ApplyToWindow(() => "w", w => "a", a => { }, (w, a) => applied++));
            Assert.AreEqual(1, applied);
        }
    }
}
