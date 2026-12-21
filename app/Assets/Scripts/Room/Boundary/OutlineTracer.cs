using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>
    /// Traces the edge of a grid region into simplified loops. The region (free floor) is always on the left of
    /// every loop (x right, z up): the outer outline runs counter-clockwise, obstacle holes run clockwise.
    /// </summary>
    public static class OutlineTracer
    {
        /// <summary>All loops of the region; the biggest counter-clockwise loop first, then the rest by size.</summary>
        public static List<Vector2[]> Trace(bool[] region, int w, int h, float cell, float originX, float originZ)
        {
            // Directed edges around free cells, keyed by start corner. Corner (i, j) is at the lower-left of cell (i, j).
            var starts = new Dictionary<long, List<Edge>>();
            for (int z = 0; z < h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (!region[z * w + x]) continue;
                    if (z == 0 || !region[(z - 1) * w + x]) Add(starts, x, z, x + 1, z);           // bottom, runs +x
                    if (x == w - 1 || !region[z * w + x + 1]) Add(starts, x + 1, z, x + 1, z + 1); // right, runs +z
                    if (z == h - 1 || !region[(z + 1) * w + x]) Add(starts, x + 1, z + 1, x, z + 1); // top, runs -x
                    if (x == 0 || !region[z * w + x - 1]) Add(starts, x, z + 1, x, z);             // left, runs -z
                }
            }

            var loops = new List<Vector2[]>();
            var areas = new List<float>();
            foreach (KeyValuePair<long, List<Edge>> pair in starts)
            {
                for (int k = 0; k < pair.Value.Count; k++)
                {
                    Edge first = pair.Value[k];
                    if (first.Used) continue;
                    List<Vector2> pts = Walk(starts, first, cell, originX, originZ);
                    if (pts == null || pts.Count < 4) continue;
                    pts = Simplify(pts, PlayAreaSettings.SimplifyTolerance);
                    if (pts.Count < 3) continue;
                    float a = SignedArea(pts);
                    if (Mathf.Abs(a) < PlayAreaSettings.MinLoopArea) continue;
                    loops.Add(pts.ToArray());
                    areas.Add(a);
                }
            }

            // Outer outline (largest positive area) first, then by size.
            var order = new List<int>();
            for (int i = 0; i < loops.Count; i++) order.Add(i);
            order.Sort((p, q) => Mathf.Abs(areas[q]).CompareTo(Mathf.Abs(areas[p])));
            var sorted = new List<Vector2[]>();
            int outer = -1;
            for (int i = 0; i < order.Count; i++)
                if (areas[order[i]] > 0f) { outer = order[i]; break; }
            if (outer < 0) return sorted;
            sorted.Add(loops[outer]);
            for (int i = 0; i < order.Count; i++)
                if (order[i] != outer && areas[order[i]] < 0f) sorted.Add(loops[order[i]]);
            return sorted;
        }

        /// <summary>Area of a polygon (positive if counter-clockwise).</summary>
        public static float SignedArea(IList<Vector2> p)
        {
            double a = 0;
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 u = p[i], v = p[(i + 1) % p.Count];
                a += (double)u.x * v.y - (double)v.x * u.y;
            }
            return (float)(a * 0.5);
        }

        private sealed class Edge
        {
            public int X0, Z0, X1, Z1;
            public bool Used;
        }

        private static long Key(int x, int z) { return ((long)x << 32) | (uint)z; }

        private static void Add(Dictionary<long, List<Edge>> starts, int x0, int z0, int x1, int z1)
        {
            List<Edge> list;
            long key = Key(x0, z0);
            if (!starts.TryGetValue(key, out list))
            {
                list = new List<Edge>(2);
                starts[key] = list;
            }
            list.Add(new Edge { X0 = x0, Z0 = z0, X1 = x1, Z1 = z1 });
        }

        private static List<Vector2> Walk(Dictionary<long, List<Edge>> starts, Edge first, float cell, float ox, float oz)
        {
            var pts = new List<Vector2>();
            Edge e = first;
            int guard = 0;
            while (e != null && !e.Used)
            {
                e.Used = true;
                pts.Add(new Vector2(ox + e.X0 * cell, oz + e.Z0 * cell));
                if (++guard > 5000000) return null;
                List<Edge> options;
                if (!starts.TryGetValue(Key(e.X1, e.Z1), out options)) return null;
                int dx = e.X1 - e.X0, dz = e.Z1 - e.Z0;
                Edge next = null;
                int bestTurn = -2;
                for (int i = 0; i < options.Count; i++)
                {
                    Edge o = options[i];
                    if (o.Used) continue;
                    int turn = Math.Sign(dx * (o.Z1 - o.Z0) - dz * (o.X1 - o.X0)); // +1 = left turn
                    if (turn > bestTurn)
                    {
                        bestTurn = turn;
                        next = o;
                    }
                }
                e = next;
            }
            return pts;
        }

        /// <summary>Removes points in a straight line, then points closer than <paramref name="tolerance"/> to the line between their neighbours (Douglas-Peucker on a closed loop).</summary>
        public static List<Vector2> Simplify(List<Vector2> loop, float tolerance)
        {
            List<Vector2> pts = RemoveCollinear(loop);
            if (pts.Count < 4) return pts;
            // Anchor on the point farthest from the first, so both halves are open chains.
            int far = 0;
            float best = -1f;
            for (int i = 1; i < pts.Count; i++)
            {
                float d = (pts[i] - pts[0]).sqrMagnitude;
                if (d > best) { best = d; far = i; }
            }
            var keep = new bool[pts.Count];
            keep[0] = true;
            keep[far] = true;
            Reduce(pts, 0, far, tolerance, keep);
            Reduce(pts, far, pts.Count, tolerance, keep); // chain wraps back to index 0
            var result = new List<Vector2>();
            for (int i = 0; i < pts.Count; i++) if (keep[i]) result.Add(pts[i]);
            return result;
        }

        private static void Reduce(List<Vector2> pts, int from, int to, float tol, bool[] keep)
        {
            // Chain from pts[from] to pts[to % Count], exclusive of interior ends.
            if (to - from < 2) return;
            Vector2 a = pts[from], b = pts[to % pts.Count];
            int worst = -1;
            float worstD = tol;
            for (int i = from + 1; i < to; i++)
            {
                Vector2 q = PlayArea.ClosestOnSegment(a, b, pts[i].x, pts[i].y);
                float d = (pts[i] - q).magnitude;
                if (d > worstD) { worstD = d; worst = i; }
            }
            if (worst < 0) return;
            keep[worst] = true;
            Reduce(pts, from, worst, tol, keep);
            Reduce(pts, worst, to, tol, keep);
        }

        private static List<Vector2> RemoveCollinear(List<Vector2> loop)
        {
            var result = new List<Vector2>(loop.Count);
            int n = loop.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 prev = loop[(i + n - 1) % n], cur = loop[i], next = loop[(i + 1) % n];
                Vector2 d1 = cur - prev, d2 = next - cur;
                float cross = d1.x * d2.y - d1.y * d2.x;
                if (Mathf.Abs(cross) > 1e-6f * Mathf.Max(1f, d1.magnitude * d2.magnitude)) result.Add(cur);
            }
            return result;
        }
    }
}
