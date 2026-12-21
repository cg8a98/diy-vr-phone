using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>
    /// The geometry of the boundary wall: a vertical strip along every loop of a <see cref="PlayArea"/>, cut into
    /// short pieces so the fade can differ along a wall. Pure data (arrays), built in the area's own frame.
    /// Each piece has 4 vertices: bottom start, top start, bottom end, top end.
    /// </summary>
    public sealed class BoundaryWallMesh
    {
        public const float WallHeight = 2.2f;
        /// <summary>Pieces are at most this long, metres.</summary>
        public const float MaxPiece = 0.5f;
        /// <summary>The wall sits this far inside the free floor, so it does not fight with the scan's own wall.</summary>
        public const float Inset = 0.08f;
        /// <summary>One texture tile covers this many metres.</summary>
        public const float TileMeters = 0.5f;

        public Vector3[] Vertices;
        public Vector2[] Uvs;
        public int[] Triangles;

        public static BoundaryWallMesh Build(PlayArea area)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float y0 = area.FloorY, y1 = area.FloorY + WallHeight;
            for (int l = 0; l < area.Loops.Count; l++)
            {
                Vector2[] loop = area.Loops[l];
                float along = 0f;
                for (int i = 0; i < loop.Length; i++)
                {
                    Vector2 a = loop[i], b = loop[(i + 1) % loop.Length];
                    Vector2 d = b - a;
                    float len = d.magnitude;
                    if (len < 1e-4f) continue;
                    Vector2 dir = d / len;
                    Vector2 inward = new Vector2(-dir.y, dir.x) * Inset; // free floor is on the left
                    int pieces = Mathf.Max(1, Mathf.CeilToInt(len / MaxPiece));
                    for (int p = 0; p < pieces; p++)
                    {
                        float s0 = len * p / pieces, s1 = len * (p + 1) / pieces;
                        Vector2 p0 = a + dir * s0 + inward, p1 = a + dir * s1 + inward;
                        int v = verts.Count;
                        verts.Add(new Vector3(p0.x, y0, p0.y));
                        verts.Add(new Vector3(p0.x, y1, p0.y));
                        verts.Add(new Vector3(p1.x, y0, p1.y));
                        verts.Add(new Vector3(p1.x, y1, p1.y));
                        float u0 = (along + s0) / TileMeters, u1 = (along + s1) / TileMeters;
                        float vTop = WallHeight / TileMeters;
                        uvs.Add(new Vector2(u0, 0f));
                        uvs.Add(new Vector2(u0, vTop));
                        uvs.Add(new Vector2(u1, 0f));
                        uvs.Add(new Vector2(u1, vTop));
                        // Both faces (the material does not cull), so no winding worries.
                        tris.Add(v); tris.Add(v + 1); tris.Add(v + 2);
                        tris.Add(v + 2); tris.Add(v + 1); tris.Add(v + 3);
                    }
                    along += len;
                }
            }
            return new BoundaryWallMesh { Vertices = verts.ToArray(), Uvs = uvs.ToArray(), Triangles = tris.ToArray() };
        }

        /// <summary>
        /// Fills <paramref name="colors"/> with white at the fade's alpha: for each vertex the nearest probe
        /// (given in the same frame as the vertices, x/z only) decides. Returns true if any vertex is visible.
        /// Allocation free.
        /// </summary>
        public bool FillColors(Color32[] colors, Vector2[] probes, int probeCount)
        {
            bool any = false;
            for (int i = 0; i < Vertices.Length; i++)
            {
                float best = float.MaxValue;
                for (int p = 0; p < probeCount; p++)
                {
                    float dx = Vertices[i].x - probes[p].x, dz = Vertices[i].z - probes[p].y;
                    float d2 = dx * dx + dz * dz;
                    if (d2 < best) best = d2;
                }
                float alpha = probeCount > 0 ? BoundaryFade.Alpha(Mathf.Sqrt(best)) : 0f;
                byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255);
                if (a > 0) any = true;
                colors[i] = new Color32(255, 255, 255, a);
            }
            return any;
        }
    }
}
