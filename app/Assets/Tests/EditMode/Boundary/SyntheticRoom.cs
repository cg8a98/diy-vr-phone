using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Tests
{
    /// <summary>Builds made-up rooms as triangle lists for the boundary tests. No real scan data.</summary>
    internal sealed class SyntheticRoom
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<int> Indices = new List<int>();
        private readonly float _step;

        public SyntheticRoom(float step = 0.25f) { _step = step; }

        public int TriangleCount { get { return Indices.Count / 3; } }

        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int i = Vertices.Count;
            Vertices.Add(a); Vertices.Add(b); Vertices.Add(c); Vertices.Add(d);
            Indices.Add(i); Indices.Add(i + 1); Indices.Add(i + 2);
            Indices.Add(i); Indices.Add(i + 2); Indices.Add(i + 3);
        }

        /// <summary>A horizontal rectangle at height y made of small quads, skipping any cell whose centre is inside a hole rectangle (x0, z0, x1, z1).</summary>
        public void Horizontal(float x0, float z0, float x1, float z1, float y, params Vector4[] holes)
        {
            int nx = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / _step));
            int nz = Mathf.Max(1, Mathf.CeilToInt((z1 - z0) / _step));
            for (int i = 0; i < nx; i++)
            {
                for (int j = 0; j < nz; j++)
                {
                    float ax = x0 + (x1 - x0) * i / nx, bx = x0 + (x1 - x0) * (i + 1) / nx;
                    float az = z0 + (z1 - z0) * j / nz, bz = z0 + (z1 - z0) * (j + 1) / nz;
                    float cx = (ax + bx) * 0.5f, cz = (az + bz) * 0.5f;
                    bool inHole = false;
                    for (int h = 0; h < holes.Length; h++)
                        if (cx >= holes[h].x && cx <= holes[h].z && cz >= holes[h].y && cz <= holes[h].w) inHole = true;
                    if (inHole) continue;
                    Quad(new Vector3(ax, y, az), new Vector3(bx, y, az), new Vector3(bx, y, bz), new Vector3(ax, y, bz));
                }
            }
        }

        /// <summary>A vertical wall between two floor points from y0 to y1.</summary>
        public void Wall(float ax, float az, float bx, float bz, float y0, float y1)
        {
            float len = Mathf.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
            int n = Mathf.Max(1, Mathf.CeilToInt(len / _step));
            int m = Mathf.Max(1, Mathf.CeilToInt((y1 - y0) / _step));
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < m; j++)
                {
                    float t0 = (float)i / n, t1 = (float)(i + 1) / n;
                    float h0 = y0 + (y1 - y0) * j / m, h1 = y0 + (y1 - y0) * (j + 1) / m;
                    Quad(new Vector3(ax + (bx - ax) * t0, h0, az + (bz - az) * t0),
                         new Vector3(ax + (bx - ax) * t1, h0, az + (bz - az) * t1),
                         new Vector3(ax + (bx - ax) * t1, h1, az + (bz - az) * t1),
                         new Vector3(ax + (bx - ax) * t0, h1, az + (bz - az) * t0));
                }
            }
        }

        /// <summary>A closed box from (x0, y0, z0) to (x1, y1, z1).</summary>
        public void Box(float x0, float y0, float z0, float x1, float y1, float z1)
        {
            Horizontal(x0, z0, x1, z1, y1);
            Horizontal(x0, z0, x1, z1, y0);
            Wall(x0, z0, x1, z0, y0, y1);
            Wall(x1, z0, x1, z1, y0, y1);
            Wall(x1, z1, x0, z1, y0, y1);
            Wall(x0, z1, x0, z0, y0, y1);
        }

        /// <summary>Floor, four walls and a ceiling for a rectangular room.</summary>
        public static SyntheticRoom BoxRoom(float w, float d, float floorY, float height, float step = 0.25f)
        {
            var r = new SyntheticRoom(step);
            r.Horizontal(0, 0, w, d, floorY);
            r.Horizontal(0, 0, w, d, floorY + height);
            r.Wall(0, 0, w, 0, floorY, floorY + height);
            r.Wall(w, 0, w, d, floorY, floorY + height);
            r.Wall(w, d, 0, d, floorY, floorY + height);
            r.Wall(0, d, 0, 0, floorY, floorY + height);
            return r;
        }

        public Vector3[] V { get { return Vertices.ToArray(); } }
        public int[] I { get { return Indices.ToArray(); } }

        public DiyVr.Room.PlayAreaResult Build()
        {
            return DiyVr.Room.PlayAreaBuilder.Build(V, I);
        }
    }
}
