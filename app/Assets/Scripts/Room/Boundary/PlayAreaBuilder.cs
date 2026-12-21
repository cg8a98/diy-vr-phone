using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>Outcome of <see cref="PlayAreaBuilder.Build"/>: the area, or the reason there is none.</summary>
    public sealed class PlayAreaResult
    {
        public PlayArea Area;
        public string Error;
        public bool Ok { get { return Area != null; } }
    }

    /// <summary>
    /// Works out the walkable floor of a scan from its triangles. Pure maths (no scene access), safe to run on a
    /// worker thread. Steps: find the floor height, mark where there is floor, mark where something blocks
    /// walking (geometry between step height and head height above the floor), close small holes in the floor,
    /// keep the one connected free region, trace and simplify its outline.
    /// </summary>
    public static class PlayAreaBuilder
    {
        /// <summary>Height bins used to find the floor, metres.</summary>
        private const float BinSize = 0.05f;
        /// <summary>A flat level counts as floor only if it has at least this much up- or down-facing area, square metres.</summary>
        private const float MinFloorLevelArea = 0.5f;
        /// <summary>...and at least this fraction of the biggest flat level (so a small table top is not the floor).</summary>
        private const float MinFloorLevelFraction = 0.2f;
        private const float FlatNormalY = 0.9f;
        /// <summary>Floor evidence is geometry this far below / above the floor height.</summary>
        private const float FloorBelow = 0.15f;
        private const float FloorAbove = 0.12f;

        /// <summary>
        /// Finds the floor height: the lowest big flat level. Returns false if the mesh has no usable flat floor.
        /// </summary>
        public static bool FindFloorY(IList<Vector3> v, IList<int> t, out float floorY)
        {
            floorY = 0f;
            int triCount = t.Count / 3;
            if (triCount == 0) return false;
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < v.Count; i++)
            {
                float y = v[i].y;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
            if (maxY - minY > 200f || float.IsNaN(minY)) return false;
            int bins = Mathf.Max(1, Mathf.CeilToInt((maxY - minY) / BinSize) + 1);
            var area = new float[bins];
            for (int i = 0; i < triCount; i++)
            {
                float a, ny, cy;
                if (!FlatTriangle(v, t, i, out a, out ny, out cy)) continue;
                int b = Mathf.Clamp((int)((cy - minY) / BinSize), 0, bins - 1);
                area[b] += a;
            }
            float biggest = 0f;
            for (int b = 0; b < bins; b++) biggest = Mathf.Max(biggest, area[b]);
            float threshold = Mathf.Max(MinFloorLevelArea, MinFloorLevelFraction * biggest);
            // A level may straddle two bins: judge each bin together with its upper neighbour.
            int found = -1;
            for (int b = 0; b < bins; b++)
            {
                float a = area[b] + (b + 1 < bins ? area[b + 1] : 0f);
                if (a >= threshold && area[b] > 0f)
                {
                    found = b;
                    break;
                }
            }
            if (found < 0) return false;
            float lo = minY + (found - 1) * BinSize;
            float hi = minY + (found + 2) * BinSize;
            double sum = 0, weight = 0;
            for (int i = 0; i < triCount; i++)
            {
                float a, ny, cy;
                if (!FlatTriangle(v, t, i, out a, out ny, out cy)) continue;
                if (cy < lo || cy > hi) continue;
                sum += (double)cy * a;
                weight += a;
            }
            if (weight <= 0) return false;
            floorY = (float)(sum / weight);
            return true;
        }

        private static bool FlatTriangle(IList<Vector3> v, IList<int> t, int tri, out float area, out float ny, out float centroidY)
        {
            Vector3 a = v[t[tri * 3]], b = v[t[tri * 3 + 1]], c = v[t[tri * 3 + 2]];
            Vector3 n = Vector3.Cross(b - a, c - a);
            float len = n.magnitude;
            area = 0.5f * len;
            ny = len > 1e-12f ? Mathf.Abs(n.y) / len : 0f;
            centroidY = (a.y + b.y + c.y) / 3f;
            return len > 1e-12f && ny >= FlatNormalY;
        }

        /// <summary>
        /// Works out the play area. <paramref name="seedX"/>/<paramref name="seedZ"/> pick the free region the user
        /// stands in (if <paramref name="hasSeed"/>); otherwise the largest free region is used.
        /// </summary>
        public static PlayAreaResult Build(IList<Vector3> v, IList<int> t, bool hasSeed = false, float seedX = 0f, float seedZ = 0f)
        {
            var result = new PlayAreaResult();
            if (v == null || t == null || t.Count < 3)
            {
                result.Error = "the scan has no triangles";
                return result;
            }
            float floorY;
            if (!FindFloorY(v, t, out floorY))
            {
                result.Error = "could not find a floor in the scan";
                return result;
            }

            // Grid over everything the scan covers, with one blocked cell of padding.
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 p = v[i];
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.z < minZ) minZ = p.z;
                if (p.z > maxZ) maxZ = p.z;
            }
            float cell = PlayAreaSettings.CellSize;
            float spanX = maxX - minX, spanZ = maxZ - minZ;
            if (spanX > 1000f || spanZ > 1000f || float.IsNaN(spanX) || float.IsNaN(spanZ))
            {
                result.Error = "the scan is too big";
                return result;
            }
            double cells = ((double)spanX / cell + 3) * ((double)spanZ / cell + 3);
            if (cells > PlayAreaSettings.MaxCells) cell *= (float)Math.Sqrt(cells / PlayAreaSettings.MaxCells);
            float originX = minX - cell, originZ = minZ - cell;
            int w = Mathf.CeilToInt(spanX / cell) + 3, h = Mathf.CeilToInt(spanZ / cell) + 3;

            var floorHit = new bool[w * h];
            var obstacle = new bool[w * h];
            float obstacleLo = floorY + PlayAreaSettings.StepHeight;
            float obstacleHi = floorY + PlayAreaSettings.HeadHeight;
            float floorLo = floorY - FloorBelow, floorHi = floorY + FloorAbove;

            var raster = new Rasterizer(originX, originZ, cell, w, h);
            int triCount = t.Count / 3;
            for (int i = 0; i < triCount; i++)
            {
                Vector3 a = v[t[i * 3]], b = v[t[i * 3 + 1]], c = v[t[i * 3 + 2]];
                float lowY = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                float highY = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                if (highY >= obstacleLo && lowY <= obstacleHi) raster.Fill(a, b, c, obstacleLo, obstacleHi, obstacle);
                if (highY >= floorLo && lowY <= floorHi)
                {
                    Vector3 n = Vector3.Cross(b - a, c - a);
                    float len = n.magnitude;
                    if (len > 1e-12f && Mathf.Abs(n.y) / len >= 0.7f) raster.Fill(a, b, c, floorLo, floorHi, floorHit);
                }
            }

            DropSpecks(obstacle, w, h);
            bool[] floor = Close(floorHit, w, h, PlayAreaSettings.HoleCloseCells);
            var free = new bool[w * h];
            for (int i = 0; i < free.Length; i++) free[i] = floor[i] && !obstacle[i];

            // Keep one connected region.
            bool[] region = PickRegion(free, w, h, cell, hasSeed, seedX - originX, seedZ - originZ);
            int count = 0;
            for (int i = 0; i < region.Length; i++) if (region[i]) count++;
            if (count * cell * cell < PlayAreaSettings.MinAreaSquareMeters)
            {
                result.Error = "no walkable floor found in the scan";
                return result;
            }

            List<Vector2[]> loops = OutlineTracer.Trace(region, w, h, cell, originX, originZ);
            if (loops.Count == 0)
            {
                result.Error = "could not trace the play area outline";
                return result;
            }
            result.Area = new PlayArea(cell, originX, originZ, w, h, floorY, region, loops);
            return result;
        }

        // Removes obstacle cells that stand completely alone (noise floating in the room).
        private static void DropSpecks(bool[] m, int w, int h)
        {
            var drop = new List<int>();
            for (int z = 0; z < h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (!m[z * w + x]) continue;
                    bool alone = true;
                    for (int dz = -1; dz <= 1 && alone; dz++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dz == 0) continue;
                            int nx = x + dx, nz = z + dz;
                            if (nx < 0 || nz < 0 || nx >= w || nz >= h) continue;
                            if (m[nz * w + nx]) { alone = false; break; }
                        }
                    }
                    if (alone) drop.Add(z * w + x);
                }
            }
            for (int i = 0; i < drop.Count; i++) m[drop[i]] = false;
        }

        /// <summary>Morphological closing (grow then shrink by <paramref name="r"/> cells): fills holes up to about 2r cells wide.</summary>
        internal static bool[] Close(bool[] src, int w, int h, int r)
        {
            bool[] grown = Dilate(src, w, h, r, false);
            var inverted = new bool[grown.Length];
            for (int i = 0; i < inverted.Length; i++) inverted[i] = !grown[i];
            bool[] shrunkInv = Dilate(inverted, w, h, r, false);
            var result = new bool[grown.Length];
            for (int i = 0; i < result.Length; i++) result[i] = !shrunkInv[i];
            return result;
        }

        private static bool[] Dilate(bool[] src, int w, int h, int r, bool outside)
        {
            var tmp = new bool[src.Length];
            for (int z = 0; z < h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool any = false;
                    int from = Math.Max(0, x - r), to = Math.Min(w - 1, x + r);
                    for (int k = from; k <= to; k++) if (src[z * w + k]) { any = true; break; }
                    tmp[z * w + x] = any;
                }
            }
            var dst = new bool[src.Length];
            for (int x = 0; x < w; x++)
            {
                for (int z = 0; z < h; z++)
                {
                    bool any = false;
                    int from = Math.Max(0, z - r), to = Math.Min(h - 1, z + r);
                    for (int k = from; k <= to; k++) if (tmp[k * w + x]) { any = true; break; }
                    dst[z * w + x] = any;
                }
            }
            return dst;
        }

        private static bool[] PickRegion(bool[] free, int w, int h, float cell, bool hasSeed, float seedX, float seedZ)
        {
            var label = new int[free.Length];
            var sizes = new List<int> { 0 };
            var queue = new int[free.Length];
            for (int start = 0; start < free.Length; start++)
            {
                if (!free[start] || label[start] != 0) continue;
                int id = sizes.Count;
                int head = 0, tail = 0, size = 0;
                queue[tail++] = start;
                label[start] = id;
                while (head < tail)
                {
                    int c = queue[head++];
                    size++;
                    int x = c % w, z = c / w;
                    if (x > 0 && free[c - 1] && label[c - 1] == 0) { label[c - 1] = id; queue[tail++] = c - 1; }
                    if (x < w - 1 && free[c + 1] && label[c + 1] == 0) { label[c + 1] = id; queue[tail++] = c + 1; }
                    if (z > 0 && free[c - w] && label[c - w] == 0) { label[c - w] = id; queue[tail++] = c - w; }
                    if (z < h - 1 && free[c + w] && label[c + w] == 0) { label[c + w] = id; queue[tail++] = c + w; }
                }
                sizes.Add(size);
            }

            int chosen = 0;
            if (hasSeed)
            {
                // The user's own cell, or the nearest free cell within 1 m.
                int sx = Mathf.FloorToInt(seedX / cell), sz = Mathf.FloorToInt(seedZ / cell);
                int reach = Mathf.CeilToInt(1f / cell);
                float bestD = float.MaxValue;
                for (int dz = -reach; dz <= reach; dz++)
                {
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        int x = sx + dx, z = sz + dz;
                        if (x < 0 || z < 0 || x >= w || z >= h) continue;
                        int l = label[z * w + x];
                        if (l == 0) continue;
                        float d = dx * dx + dz * dz;
                        if (d < bestD) { bestD = d; chosen = l; }
                    }
                }
            }
            if (chosen == 0)
            {
                int best = 0;
                for (int i = 1; i < sizes.Count; i++)
                    if (sizes[i] > best) { best = sizes[i]; chosen = i; }
            }
            var region = new bool[free.Length];
            if (chosen == 0) return region;
            for (int i = 0; i < region.Length; i++) region[i] = label[i] == chosen;
            return region;
        }

        /// <summary>Marks the grid cells a triangle (clipped to a height band) covers, a little generously.</summary>
        private sealed class Rasterizer
        {
            private readonly float _ox, _oz, _cell;
            private readonly int _w, _h;
            private Vector3[] _a = new Vector3[8], _b = new Vector3[8];

            public Rasterizer(float ox, float oz, float cell, int w, int h)
            {
                _ox = ox; _oz = oz; _cell = cell; _w = w; _h = h;
            }

            public void Fill(Vector3 p0, Vector3 p1, Vector3 p2, float lo, float hi, bool[] mask)
            {
                _a[0] = p0; _a[1] = p1; _a[2] = p2;
                int n = Clip(_a, 3, _b, true, lo);
                if (n < 3) return;
                n = Clip(_b, n, _a, false, hi);
                if (n < 3) return;
                for (int i = 1; i + 1 < n; i++) Cover(_a[0], _a[i], _a[i + 1], mask);
            }

            // Sutherland-Hodgman against one horizontal plane. keepAbove: keep y >= level, else y <= level.
            private static int Clip(Vector3[] src, int n, Vector3[] dst, bool keepAbove, float level)
            {
                int m = 0;
                for (int i = 0; i < n; i++)
                {
                    Vector3 cur = src[i], nxt = src[(i + 1) % n];
                    bool curIn = keepAbove ? cur.y >= level : cur.y <= level;
                    bool nxtIn = keepAbove ? nxt.y >= level : nxt.y <= level;
                    if (curIn) dst[m++] = cur;
                    if (curIn != nxtIn)
                    {
                        float k = (level - cur.y) / (nxt.y - cur.y);
                        dst[m++] = cur + (nxt - cur) * k;
                    }
                }
                return m;
            }

            private void Cover(Vector3 a, Vector3 b, Vector3 c, bool[] mask)
            {
                float minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                float minZ = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxZ = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                float reach = 0.55f * _cell;
                int x0 = Mathf.Max(0, Mathf.FloorToInt((minX - reach - _ox) / _cell));
                int x1 = Mathf.Min(_w - 1, Mathf.FloorToInt((maxX + reach - _ox) / _cell));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((minZ - reach - _oz) / _cell));
                int z1 = Mathf.Min(_h - 1, Mathf.FloorToInt((maxZ + reach - _oz) / _cell));
                var pa = new Vector2(a.x, a.z);
                var pb = new Vector2(b.x, b.z);
                var pc = new Vector2(c.x, c.z);
                for (int z = z0; z <= z1; z++)
                {
                    float cz = _oz + (z + 0.5f) * _cell;
                    for (int x = x0; x <= x1; x++)
                    {
                        int i = z * _w + x;
                        if (mask[i]) continue;
                        float cx = _ox + (x + 0.5f) * _cell;
                        if (DistanceToTriangle(pa, pb, pc, cx, cz) <= reach) mask[i] = true;
                    }
                }
            }

            private static float DistanceToTriangle(Vector2 a, Vector2 b, Vector2 c, float px, float pz)
            {
                float d1 = Side(a, b, px, pz), d2 = Side(b, c, px, pz), d3 = Side(c, a, px, pz);
                bool neg = d1 < 0 || d2 < 0 || d3 < 0;
                bool pos = d1 > 0 || d2 > 0 || d3 > 0;
                if (!(neg && pos)) return 0f; // inside (or on the edge)
                float best = float.MaxValue;
                best = Mathf.Min(best, SegDist(a, b, px, pz));
                best = Mathf.Min(best, SegDist(b, c, px, pz));
                best = Mathf.Min(best, SegDist(c, a, px, pz));
                return best;
            }

            private static float Side(Vector2 a, Vector2 b, float px, float pz)
            {
                return (px - b.x) * (a.y - b.y) - (a.x - b.x) * (pz - b.y);
            }

            private static float SegDist(Vector2 a, Vector2 b, float px, float pz)
            {
                Vector2 q = PlayArea.ClosestOnSegment(a, b, px, pz);
                float dx = q.x - px, dz = q.y - pz;
                return Mathf.Sqrt(dx * dx + dz * dz);
            }
        }
    }
}
