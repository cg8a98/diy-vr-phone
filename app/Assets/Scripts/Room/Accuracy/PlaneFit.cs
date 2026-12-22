using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>Least-squares plane through points, and a RANSAC finder for the wall or floor in a depth grid. Pure maths.</summary>
    public static class PlaneFit
    {
        /// <summary>Best plane through the points (those with use[i] true, or all when use is null). False if fewer than 3 points.</summary>
        public static bool Fit(Vector3[] pts, int count, bool[] use, out Vector3 normal, out Vector3 centroid)
        {
            normal = Vector3.up;
            centroid = Vector3.zero;
            double sx = 0, sy = 0, sz = 0;
            int n = 0;
            for (int i = 0; i < count; i++)
            {
                if (use != null && !use[i]) continue;
                sx += pts[i].x; sy += pts[i].y; sz += pts[i].z;
                n++;
            }
            if (n < 3) return false;
            double cx = sx / n, cy = sy / n, cz = sz / n;
            double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            for (int i = 0; i < count; i++)
            {
                if (use != null && !use[i]) continue;
                double dx = pts[i].x - cx, dy = pts[i].y - cy, dz = pts[i].z - cz;
                xx += dx * dx; xy += dx * dy; xz += dx * dz;
                yy += dy * dy; yz += dy * dz; zz += dz * dz;
            }
            var a = new double[3, 3] { { xx, xy, xz }, { xy, yy, yz }, { xz, yz, zz } };
            var v = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
            Jacobi(a, v);
            int smallest = 0;
            if (a[1, 1] < a[smallest, smallest]) smallest = 1;
            if (a[2, 2] < a[smallest, smallest]) smallest = 2;
            normal = new Vector3((float)v[0, smallest], (float)v[1, smallest], (float)v[2, smallest]).normalized;
            centroid = new Vector3((float)cx, (float)cy, (float)cz);
            return true;
        }

        private static void Jacobi(double[,] a, double[,] v)
        {
            for (int sweep = 0; sweep < 32; sweep++)
            {
                int p = 0, q = 1;
                double big = System.Math.Abs(a[0, 1]);
                if (System.Math.Abs(a[0, 2]) > big) { p = 0; q = 2; big = System.Math.Abs(a[0, 2]); }
                if (System.Math.Abs(a[1, 2]) > big) { p = 1; q = 2; big = System.Math.Abs(a[1, 2]); }
                if (big < 1e-18) return;
                double theta = (a[q, q] - a[p, p]) / (2.0 * a[p, q]);
                double t = (theta >= 0 ? 1.0 : -1.0) / (System.Math.Abs(theta) + System.Math.Sqrt(theta * theta + 1.0));
                double c = 1.0 / System.Math.Sqrt(t * t + 1.0);
                double s = t * c;
                var j = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
                j[p, p] = c; j[q, q] = c; j[p, q] = s; j[q, p] = -s;
                var tmp = Mul(Transpose(j), a);
                var na = Mul(tmp, j);
                var nv = Mul(v, j);
                for (int r = 0; r < 3; r++)
                    for (int k = 0; k < 3; k++) { a[r, k] = na[r, k]; v[r, k] = nv[r, k]; }
            }
        }

        private static double[,] Transpose(double[,] m)
        {
            var r = new double[3, 3];
            for (int i = 0; i < 3; i++) for (int k = 0; k < 3; k++) r[i, k] = m[k, i];
            return r;
        }

        private static double[,] Mul(double[,] x, double[,] y)
        {
            var r = new double[3, 3];
            for (int i = 0; i < 3; i++)
                for (int k = 0; k < 3; k++)
                {
                    double s = 0;
                    for (int m = 0; m < 3; m++) s += x[i, m] * y[m, k];
                    r[i, k] = s;
                }
            return r;
        }

        public const int RansacTries = 80;
        public const float InlierDistance = 0.03f;
        public const float MinInlierFraction = 0.3f;
        public const int MinInliers = 20;

        /// <summary>
        /// Finds the biggest wall (normal near horizontal) or floor (normal near vertical) among the points. Deterministic.
        /// The normal's sign is arbitrary: the caller turns it towards the viewer.
        /// </summary>
        public static bool FindSurface(Vector3[] pts, int count, SurfaceKind kind, out Vector3 normal, out Vector3 point)
        {
            normal = Vector3.up;
            point = Vector3.zero;
            if (count < MinInliers) return false;
            uint seed = 2463534242u;
            int best = 0;
            Vector3 bestN = Vector3.up, bestP = Vector3.zero;
            for (int it = 0; it < RansacTries; it++)
            {
                int i0 = (int)(Next(ref seed) % (uint)count);
                int i1 = (int)(Next(ref seed) % (uint)count);
                int i2 = (int)(Next(ref seed) % (uint)count);
                if (i0 == i1 || i1 == i2 || i0 == i2) continue;
                Vector3 n = Vector3.Cross(pts[i1] - pts[i0], pts[i2] - pts[i0]);
                float len = n.magnitude;
                if (len < 0.02f) continue; // nearly a line
                n /= len;
                if (!KindFits(n, kind)) continue;
                int inl = 0;
                for (int i = 0; i < count; i++)
                    if (Mathf.Abs(Vector3.Dot(n, pts[i] - pts[i0])) < InlierDistance) inl++;
                if (inl > best) { best = inl; bestN = n; bestP = pts[i0]; }
            }
            if (best < Mathf.Max(MinInliers, (int)(MinInlierFraction * count))) return false;
            var use = new bool[count];
            for (int i = 0; i < count; i++) use[i] = Mathf.Abs(Vector3.Dot(bestN, pts[i] - bestP)) < InlierDistance;
            Vector3 fn, fc;
            if (!Fit(pts, count, use, out fn, out fc) || !KindFits(fn, kind)) return false;
            normal = fn;
            point = fc;
            return true;
        }

        public static bool KindFits(Vector3 n, SurfaceKind kind)
        {
            return kind == SurfaceKind.Floor ? Mathf.Abs(n.y) > 0.9f : Mathf.Abs(n.y) < 0.26f;
        }

        private static uint Next(ref uint s)
        {
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            return s;
        }
    }
}
