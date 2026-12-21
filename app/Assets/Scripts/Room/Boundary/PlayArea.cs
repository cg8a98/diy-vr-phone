using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>Numbers that decide how the walkable floor is worked out. All lengths in metres.</summary>
    public static class PlayAreaSettings
    {
        /// <summary>Grid cell size (the finest the planner uses).</summary>
        public const float CellSize = 0.1f;
        /// <summary>The grid never gets more cells than this; bigger scans get bigger cells.</summary>
        public const int MaxCells = 250000;
        /// <summary>Geometry lower than this above the floor is stepped over (rugs, cables, door sills).</summary>
        public const float StepHeight = 0.15f;
        /// <summary>Geometry higher than this above the floor is overhead (lamps, ceiling) and ignored.</summary>
        public const float HeadHeight = 1.9f;
        /// <summary>How far around a cell a hole in the floor scan may be and still count as floor (cells).</summary>
        public const int HoleCloseCells = 3;
        /// <summary>Smallest free region that counts as a play area, square metres.</summary>
        public const float MinAreaSquareMeters = 1.0f;
        /// <summary>Outline simplification tolerance.</summary>
        public const float SimplifyTolerance = 0.06f;
        /// <summary>Loops smaller than this are dropped, square metres.</summary>
        public const float MinLoopArea = 0.05f;
        /// <summary>Bump when the way the area is worked out changes, so old cache files are ignored.</summary>
        public const int Version = 1;
    }

    /// <summary>
    /// The walkable floor of a scan: a grid of free cells plus the traced outline. Pure data and maths, no Unity
    /// scene needed. Coordinates are x/z in whatever frame the scan's vertices were given in (the scan's own
    /// frame in the app); y is up.
    /// </summary>
    public sealed class PlayArea
    {
        public float CellSize { get; private set; }
        public float OriginX { get; private set; }
        public float OriginZ { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        public float FloorY { get; private set; }
        /// <summary>The outer outline, counter-clockwise seen from above (x right, z up), free floor on its left.</summary>
        public Vector2[] Outline { get; private set; }
        /// <summary>Every boundary loop: the outline first, then obstacles (clockwise, free floor still on the left).</summary>
        public IReadOnlyList<Vector2[]> Loops { get { return _loops; } }
        public float AreaSquareMeters { get; private set; }

        private bool[] _free;
        private float[] _clearance;
        private int[] _freeCells;
        private List<Vector2[]> _loops;

        public PlayArea(float cellSize, float originX, float originZ, int width, int height, float floorY, bool[] free, List<Vector2[]> loops)
        {
            CellSize = cellSize;
            OriginX = originX;
            OriginZ = originZ;
            Width = width;
            Height = height;
            FloorY = floorY;
            _free = free;
            _loops = loops;
            Outline = loops.Count > 0 ? loops[0] : new Vector2[0];
            Finish();
        }

        private void Finish()
        {
            var cells = new List<int>();
            for (int i = 0; i < _free.Length; i++) if (_free[i]) cells.Add(i);
            _freeCells = cells.ToArray();
            AreaSquareMeters = _freeCells.Length * CellSize * CellSize;
            _clearance = ComputeClearance(_free, Width, Height, CellSize);
        }

        public int FreeCellCount { get { return _freeCells.Length; } }

        /// <summary>True if the cell at (x, z) is part of the walkable region.</summary>
        public bool IsFree(float x, float z)
        {
            int i = CellIndex(x, z);
            return i >= 0 && _free[i];
        }

        /// <summary>True if (x, z) is walkable and at least <paramref name="margin"/> metres from anything blocked.</summary>
        public bool IsFree(float x, float z, float margin)
        {
            int i = CellIndex(x, z);
            if (i < 0 || !_free[i]) return false;
            return margin <= 0f || _clearance[i] >= margin;
        }

        /// <summary>
        /// Distance from (x, z) to the nearest boundary (outer wall or obstacle) and the unit direction towards it.
        /// Returns true if the point is on free floor. With no boundary at all the distance is infinity.
        /// </summary>
        public bool Nearest(float x, float z, out float distance, out Vector2 direction)
        {
            float best = float.MaxValue;
            Vector2 bestPoint = new Vector2(x, z);
            for (int l = 0; l < _loops.Count; l++)
            {
                Vector2[] loop = _loops[l];
                for (int i = 0; i < loop.Length; i++)
                {
                    Vector2 a = loop[i];
                    Vector2 b = loop[(i + 1) % loop.Length];
                    Vector2 p = ClosestOnSegment(a, b, x, z);
                    float dx = p.x - x, dz = p.y - z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 < best)
                    {
                        best = d2;
                        bestPoint = p;
                    }
                }
            }
            if (best == float.MaxValue)
            {
                distance = float.PositiveInfinity;
                direction = Vector2.zero;
                return IsFree(x, z);
            }
            distance = Mathf.Sqrt(best);
            direction = distance > 1e-5f ? new Vector2((bestPoint.x - x) / distance, (bestPoint.y - z) / distance) : Vector2.zero;
            return IsFree(x, z);
        }

        /// <summary>A random point on free floor at least <paramref name="margin"/> from anything blocked. False if there is none.</summary>
        public bool RandomFreePoint(System.Random rng, float margin, out Vector2 point)
        {
            point = Vector2.zero;
            if (_freeCells.Length == 0) return false;
            for (int attempt = 0; attempt < 64; attempt++)
            {
                int cell = _freeCells[rng.Next(_freeCells.Length)];
                if (margin > 0f && _clearance[cell] < margin) continue;
                point = CellPoint(cell, rng);
                return true;
            }
            // Few cells qualify: collect them.
            var good = new List<int>();
            for (int i = 0; i < _freeCells.Length; i++)
                if (_clearance[_freeCells[i]] >= margin) good.Add(_freeCells[i]);
            if (good.Count == 0) return false;
            point = CellPoint(good[rng.Next(good.Count)], rng);
            return true;
        }

        private Vector2 CellPoint(int cell, System.Random rng)
        {
            int cx = cell % Width, cz = cell / Width;
            // Stay a little inside the cell so the point is never on an edge.
            float jx = 0.1f + 0.8f * (float)rng.NextDouble();
            float jz = 0.1f + 0.8f * (float)rng.NextDouble();
            return new Vector2(OriginX + (cx + jx) * CellSize, OriginZ + (cz + jz) * CellSize);
        }

        private int CellIndex(float x, float z)
        {
            int cx = Mathf.FloorToInt((x - OriginX) / CellSize);
            int cz = Mathf.FloorToInt((z - OriginZ) / CellSize);
            if (cx < 0 || cz < 0 || cx >= Width || cz >= Height) return -1;
            return cz * Width + cx;
        }

        internal static Vector2 ClosestOnSegment(Vector2 a, Vector2 b, float px, float pz)
        {
            float abx = b.x - a.x, abz = b.y - a.y;
            float len2 = abx * abx + abz * abz;
            if (len2 < 1e-12f) return a;
            float t = ((px - a.x) * abx + (pz - a.y) * abz) / len2;
            t = Mathf.Clamp01(t);
            return new Vector2(a.x + abx * t, a.y + abz * t);
        }

        /// <summary>Metres from each free cell's centre to the nearest blocked cell's edge (two-pass chamfer). Blocked cells are 0.</summary>
        internal static float[] ComputeClearance(bool[] free, int w, int h, float cell)
        {
            const float Straight = 1f, Diagonal = 1.4142f;
            var d = new float[free.Length];
            for (int i = 0; i < d.Length; i++) d[i] = free[i] ? 1e6f : 0f;
            for (int z = 0; z < h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = z * w + x;
                    if (!free[i]) continue;
                    float v = d[i];
                    if (x == 0 || z == 0) v = Mathf.Min(v, Straight);
                    if (x > 0) v = Mathf.Min(v, d[i - 1] + Straight);
                    if (z > 0)
                    {
                        v = Mathf.Min(v, d[i - w] + Straight);
                        if (x > 0) v = Mathf.Min(v, d[i - w - 1] + Diagonal);
                        if (x < w - 1) v = Mathf.Min(v, d[i - w + 1] + Diagonal);
                    }
                    d[i] = v;
                }
            }
            for (int z = h - 1; z >= 0; z--)
            {
                for (int x = w - 1; x >= 0; x--)
                {
                    int i = z * w + x;
                    if (!free[i]) continue;
                    float v = d[i];
                    if (x == w - 1 || z == h - 1) v = Mathf.Min(v, Straight);
                    if (x < w - 1) v = Mathf.Min(v, d[i + 1] + Straight);
                    if (z < h - 1)
                    {
                        v = Mathf.Min(v, d[i + w] + Straight);
                        if (x < w - 1) v = Mathf.Min(v, d[i + w + 1] + Diagonal);
                        if (x > 0) v = Mathf.Min(v, d[i + w - 1] + Diagonal);
                    }
                    d[i] = v;
                }
            }
            for (int i = 0; i < d.Length; i++) d[i] = free[i] ? Mathf.Max(0f, (d[i] - 0.5f) * cell) : 0f;
            return d;
        }

        // ---- saving ----

        private const int Magic = 0x50414131; // "PAA1"

        public void Write(BinaryWriter w, string key)
        {
            w.Write(Magic);
            w.Write(PlayAreaSettings.Version);
            w.Write(key ?? string.Empty);
            w.Write(CellSize);
            w.Write(OriginX);
            w.Write(OriginZ);
            w.Write(Width);
            w.Write(Height);
            w.Write(FloorY);
            for (int i = 0; i < _free.Length; i++) w.Write(_free[i]);
            w.Write(_loops.Count);
            for (int l = 0; l < _loops.Count; l++)
            {
                w.Write(_loops[l].Length);
                for (int i = 0; i < _loops[l].Length; i++)
                {
                    w.Write(_loops[l][i].x);
                    w.Write(_loops[l][i].y);
                }
            }
        }

        /// <summary>Reads an area written by <see cref="Write"/>. Null if the data is damaged, old, or for another key.</summary>
        public static PlayArea Read(BinaryReader r, string key)
        {
            try
            {
                if (r.ReadInt32() != Magic) return null;
                if (r.ReadInt32() != PlayAreaSettings.Version) return null;
                if (r.ReadString() != (key ?? string.Empty)) return null;
                float cell = r.ReadSingle(), ox = r.ReadSingle(), oz = r.ReadSingle();
                int w = r.ReadInt32(), h = r.ReadInt32();
                float floorY = r.ReadSingle();
                if (w <= 0 || h <= 0 || (long)w * h > 4000000 || cell <= 0f) return null;
                var free = new bool[w * h];
                for (int i = 0; i < free.Length; i++) free[i] = r.ReadBoolean();
                int loopCount = r.ReadInt32();
                if (loopCount < 0 || loopCount > 100000) return null;
                var loops = new List<Vector2[]>(loopCount);
                for (int l = 0; l < loopCount; l++)
                {
                    int n = r.ReadInt32();
                    if (n < 3 || n > 1000000) return null;
                    var pts = new Vector2[n];
                    for (int i = 0; i < n; i++) pts[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    loops.Add(pts);
                }
                return new PlayArea(cell, ox, oz, w, h, floorY, free, loops);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
