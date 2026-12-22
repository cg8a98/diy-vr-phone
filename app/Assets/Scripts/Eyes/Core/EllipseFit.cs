using System;

namespace DiyVr.Eyes
{
    /// <summary>An ellipse in picture pixels. Major and Minor are half-axes, Angle is the major axis in radians.</summary>
    public struct Ellipse
    {
        public float X, Y, Major, Minor, Angle;
    }

    /// <summary>
    /// Least squares conic fit with the constraint a + c = 1, which does not depend on how the points are turned
    /// (the idea of an invariant constraint is from Bookstein, "Fitting conic sections to scattered data", 1979).
    /// Holds its own scratch memory, so one instance per thread.
    /// </summary>
    internal sealed class EllipseFit
    {
        readonly double[,] m = new double[5, 6];
        readonly double[] row = new double[5];

        // Conic of the last successful fit, in coordinates relative to (ox, oy) divided by scale.
        double a, b, c, d, e, f, ox, oy, scale;

        public bool Fit(float[] xs, float[] ys, int[] index, int count, out Ellipse ellipse)
        {
            ellipse = default;
            if (count < 5) return false;
            double mx = 0, my = 0;
            for (int i = 0; i < count; i++) { mx += xs[index[i]]; my += ys[index[i]]; }
            mx /= count; my /= count;
            double spread = 0;
            for (int i = 0; i < count; i++)
            {
                double dx = xs[index[i]] - mx, dy = ys[index[i]] - my;
                spread += dx * dx + dy * dy;
            }
            double s = Math.Sqrt(spread / count);
            if (s < 1e-3) return false;

            Array.Clear(m, 0, m.Length);
            for (int i = 0; i < count; i++)
            {
                double x = (xs[index[i]] - mx) / s, y = (ys[index[i]] - my) / s;
                row[0] = x * x - y * y; row[1] = x * y; row[2] = x; row[3] = y; row[4] = 1;
                double rhs = -y * y;
                for (int r = 0; r < 5; r++)
                {
                    for (int k = 0; k < 5; k++) m[r, k] += row[r] * row[k];
                    m[r, 5] += row[r] * rhs;
                }
            }
            if (!Solve()) return false;
            double qa = m[0, 5], qb = m[1, 5], qc = 1 - qa, qd = m[2, 5], qe = m[3, 5], qf = m[4, 5];

            double det = 4 * qa * qc - qb * qb;
            if (det <= 1e-9) return false;
            double x0 = (qb * qe - 2 * qc * qd) / det;
            double y0 = (qb * qd - 2 * qa * qe) / det;
            double f0 = qf + (qd * x0 + qe * y0) / 2;
            double mean = (qa + qc) / 2, half = Math.Sqrt((qa - qc) * (qa - qc) + qb * qb) / 2;
            double low = mean - half, high = mean + half;
            if (low <= 0 || f0 >= 0) return false;

            a = qa; b = qb; c = qc; d = qd; e = qe; f = qf; ox = mx; oy = my; scale = s;
            ellipse.X = (float)(mx + x0 * s);
            ellipse.Y = (float)(my + y0 * s);
            ellipse.Major = (float)(Math.Sqrt(-f0 / low) * s);
            ellipse.Minor = (float)(Math.Sqrt(-f0 / high) * s);
            ellipse.Angle = (float)(0.5 * Math.Atan2(qb, qa - qc) + Math.PI / 2);
            return true;
        }

        /// <summary>
        /// Approximate distance in pixels of a point from the last fitted ellipse (Sampson distance), and the
        /// outward direction of the ellipse there.
        /// </summary>
        public float Distance(float px, float py, out float nx, out float ny)
        {
            double x = (px - ox) / scale, y = (py - oy) / scale;
            double value = a * x * x + b * x * y + c * y * y + d * x + e * y + f;
            double gx = 2 * a * x + b * y + d, gy = b * x + 2 * c * y + e;
            double g = Math.Sqrt(gx * gx + gy * gy);
            if (g < 1e-12) { nx = 0; ny = 0; return float.MaxValue; }
            nx = (float)(gx / g); ny = (float)(gy / g);
            return (float)(Math.Abs(value) / g * scale);
        }

        // Gaussian elimination with partial pivoting; the answer is left in column 5.
        bool Solve()
        {
            for (int col = 0; col < 5; col++)
            {
                int best = col;
                for (int r = col + 1; r < 5; r++)
                    if (Math.Abs(m[r, col]) > Math.Abs(m[best, col])) best = r;
                if (Math.Abs(m[best, col]) < 1e-10) return false;
                if (best != col)
                    for (int k = 0; k < 6; k++) { double t = m[col, k]; m[col, k] = m[best, k]; m[best, k] = t; }
                for (int r = 0; r < 5; r++)
                {
                    if (r == col) continue;
                    double factor = m[r, col] / m[col, col];
                    for (int k = col; k < 6; k++) m[r, k] -= factor * m[col, k];
                }
            }
            for (int r = 0; r < 5; r++) m[r, 5] /= m[r, r];
            return true;
        }
    }
}
