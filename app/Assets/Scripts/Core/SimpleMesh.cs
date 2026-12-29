using UnityEngine;

namespace DiyVr.Core
{
    /// <summary>
    /// Plain shapes as a mesh in code, with no collider. Use this, never GameObject.CreatePrimitive: CreatePrimitive
    /// adds a collider whose class can be stripped from the app ("Can't add component because class 'SphereCollider'
    /// doesn't exist"), and most callers threw the collider away again. Where a collider is needed, add it yourself.
    /// Shapes and sizes match Unity's own: quad 1 x 1 facing -Z, cube 1 m, sphere and cylinder 1 m wide, cylinder 2 m tall.
    /// </summary>
    public static class SimpleMesh
    {
        private const int Segments = 24;
        private const int Rings = 16;

        private static Mesh _quad, _cube, _sphere, _cylinder;

        /// <summary>A new object with a MeshFilter and a MeshRenderer (no material, no collider).</summary>
        public static GameObject Create(PrimitiveType type, string name)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = Get(type);
            go.AddComponent<MeshRenderer>();
            return go;
        }

        /// <summary>The shared mesh of a shape. Only quad, cube, sphere and cylinder are built.</summary>
        public static Mesh Get(PrimitiveType type)
        {
            switch (type)
            {
                case PrimitiveType.Quad: return _quad != null ? _quad : (_quad = BuildQuad());
                case PrimitiveType.Cube: return _cube != null ? _cube : (_cube = BuildCube());
                case PrimitiveType.Sphere: return _sphere != null ? _sphere : (_sphere = BuildSphere());
                case PrimitiveType.Cylinder: return _cylinder != null ? _cylinder : (_cylinder = BuildCylinder());
                default: throw new System.ArgumentException("no shape for " + type);
            }
        }

        private static Mesh Make(string name, Vector3[] v, Vector3[] n, Vector2[] uv, int[] t)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.vertices = v;
            m.normals = n;
            m.uv = uv;
            m.triangles = t;
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildQuad()
        {
            var v = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) };
            var n = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            var uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            return Make("SimpleQuad", v, n, uv, new[] { 0, 2, 3, 0, 3, 1 });
        }

        private static Mesh BuildCube()
        {
            var faces = new[] { Vector3.back, Vector3.forward, Vector3.left, Vector3.right, Vector3.up, Vector3.down };
            var v = new Vector3[24];
            var n = new Vector3[24];
            var uv = new Vector2[24];
            var t = new int[36];
            for (int f = 0; f < 6; f++)
            {
                Vector3 normal = faces[f];
                Vector3 up = Mathf.Abs(normal.y) > 0.5f ? Vector3.forward : Vector3.up;
                Vector3 right = Vector3.Cross(up, -normal); // as seen from outside
                int i = f * 4;
                for (int c = 0; c < 4; c++)
                {
                    float x = (c & 1) == 0 ? 0f : 1f, y = (c & 2) == 0 ? 0f : 1f;
                    v[i + c] = normal * 0.5f + right * (x - 0.5f) + up * (y - 0.5f);
                    n[i + c] = normal;
                    uv[i + c] = new Vector2(x, y);
                }
                int[] face = { i, i + 2, i + 3, i, i + 3, i + 1 };
                face.CopyTo(t, f * 6);
            }
            return Make("SimpleCube", v, n, uv, t);
        }

        private static Vector3 Around(int segment)
        {
            float a = segment * Mathf.PI * 2f / Segments;
            return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        }

        private static Mesh BuildSphere()
        {
            int row = Segments + 1;
            var v = new Vector3[row * (Rings + 1)];
            var n = new Vector3[v.Length];
            var uv = new Vector2[v.Length];
            var t = new System.Collections.Generic.List<int>();
            for (int y = 0; y <= Rings; y++)
            {
                float lat = Mathf.PI * y / Rings - Mathf.PI * 0.5f; // bottom to top
                for (int x = 0; x <= Segments; x++)
                {
                    int i = y * row + x;
                    n[i] = Around(x) * Mathf.Cos(lat) + Vector3.up * Mathf.Sin(lat);
                    v[i] = n[i] * 0.5f;
                    uv[i] = new Vector2(x / (float)Segments, y / (float)Rings);
                    if (y == Rings || x == Segments) continue;
                    // Seen from outside, the next segment is to the right.
                    if (y > 0) { t.Add(i); t.Add(i + row + 1); t.Add(i + 1); }
                    if (y < Rings - 1) { t.Add(i); t.Add(i + row); t.Add(i + row + 1); }
                }
            }
            return Make("SimpleSphere", v, n, uv, t.ToArray());
        }

        private static Mesh BuildCylinder()
        {
            var v = new System.Collections.Generic.List<Vector3>();
            var n = new System.Collections.Generic.List<Vector3>();
            var uv = new System.Collections.Generic.List<Vector2>();
            var t = new System.Collections.Generic.List<int>();
            for (int x = 0; x <= Segments; x++)
            {
                Vector3 d = Around(x);
                v.Add(d * 0.5f + Vector3.down); n.Add(d); uv.Add(new Vector2(x / (float)Segments, 0f));
                v.Add(d * 0.5f + Vector3.up); n.Add(d); uv.Add(new Vector2(x / (float)Segments, 1f));
            }
            for (int x = 0; x < Segments; x++)
            {
                int i = x * 2;
                t.Add(i); t.Add(i + 1); t.Add(i + 3);
                t.Add(i); t.Add(i + 3); t.Add(i + 2);
            }
            for (int end = -1; end <= 1; end += 2)
            {
                Vector3 normal = Vector3.up * end;
                int centre = v.Count;
                v.Add(normal); n.Add(normal); uv.Add(new Vector2(0.5f, 0.5f));
                for (int x = 0; x <= Segments; x++)
                {
                    Vector3 d = Around(x);
                    v.Add(d * 0.5f + normal); n.Add(normal); uv.Add(new Vector2(d.x * 0.5f + 0.5f, d.z * 0.5f + 0.5f));
                }
                for (int x = 0; x < Segments; x++)
                {
                    t.Add(centre);
                    t.Add(centre + 1 + (end > 0 ? x + 1 : x));
                    t.Add(centre + 1 + (end > 0 ? x : x + 1));
                }
            }
            return Make("SimpleCylinder", v.ToArray(), n.ToArray(), uv.ToArray(), t.ToArray());
        }
    }
}
