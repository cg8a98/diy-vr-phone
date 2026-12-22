using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace DiyVr.Eyes
{
    /// <summary>One calibration point: where the pupil was (see EyeCalibration.Normalise) while looking at a known angle.</summary>
    public struct CalibrationSample
    {
        public float U, V;
        public float Yaw, Pitch;
    }

    /// <summary>
    /// Turns the pupil position of one eye into angles: a second order polynomial fitted by least squares with a
    /// small penalty on the curved terms (ridge regression; the polynomial method as compared in Cerrolaza,
    /// Villanueva, Cabeza, "Study of polynomial mapping functions in video-oculography eye trackers", 2012).
    /// A slipped headset moves the pupil in the picture, so the one point fix corrects the pupil position, not the
    /// angle. Only these numbers are ever saved, never pictures.
    /// </summary>
    public sealed class EyeCalibration
    {
        public const int Version = 1;
        public const int MinPoints = 5;
        const int Terms = 6;
        static readonly double[] Penalty = { 0, 1e-6, 1e-6, 0.01, 0.01, 0.01 };

        readonly double[] yawTerms = new double[Terms], pitchTerms = new double[Terms];
        double meanU, meanV, scale = 1;

        public float OffsetU { get; private set; }
        public float OffsetV { get; private set; }

        /// <summary>Typical error in degrees (root mean square), each point measured with it left out of the fit.</summary>
        public float ErrorDegrees { get; private set; }
        public float WorstDegrees { get; private set; }
        public int Points { get; private set; }
        public int Rejected { get; private set; }

        /// <summary>Pupil position relative to the picture centre, in picture widths.</summary>
        public static void Normalise(float x, float y, int width, int height, out float u, out float v)
        {
            u = (x - (width - 1) / 2f) / width;
            v = (y - (height - 1) / 2f) / width;
        }

        public void Map(float u, float v, out float yaw, out float pitch)
        {
            double a = (u + OffsetU - meanU) / scale, b = (v + OffsetV - meanV) / scale;
            yaw = (float)Evaluate(yawTerms, a, b);
            pitch = (float)Evaluate(pitchTerms, a, b);
        }

        static double Evaluate(double[] c, double a, double b) =>
            c[0] + c[1] * a + c[2] * b + c[3] * a * b + c[4] * a * a + c[5] * b * b;

        /// <summary>
        /// Fits on 5 to 9 (or more) points. With 8 or more, up to two points that clearly do not belong are dropped
        /// (the wearer looked elsewhere); with fewer there is no way to tell which one is wrong.
        /// </summary>
        public static bool TryFit(CalibrationSample[] samples, int count, out EyeCalibration calibration)
        {
            calibration = null;
            if (samples == null || count < MinPoints || count > samples.Length) return false;
            var use = new bool[count];
            for (int i = 0; i < count; i++) use[i] = true;
            int used = count;
            var fitted = new EyeCalibration();

            while (used > 7 && count - used < 2)
            {
                if (!fitted.Solve(samples, use, -1)) return false;
                double all = fitted.Residual(samples, use);
                if (all < 0.8) break;
                int worst = -1;
                double best = double.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    if (!use[i] || !fitted.Solve(samples, use, i)) continue;
                    use[i] = false;
                    double without = fitted.Residual(samples, use);
                    use[i] = true;
                    if (without < best) { best = without; worst = i; }
                }
                if (worst < 0 || best > all * 0.45) break;
                use[worst] = false;
                used--;
            }

            double squares = 0, largest = 0;
            for (int i = 0; i < count; i++)
            {
                if (!use[i]) continue;
                if (!fitted.Solve(samples, use, i)) return false;
                double error = fitted.Miss(samples[i]);
                squares += error * error;
                largest = Math.Max(largest, error);
            }
            if (!fitted.Solve(samples, use, -1)) return false;
            fitted.ErrorDegrees = (float)Math.Sqrt(squares / used);
            fitted.WorstDegrees = (float)largest;
            fitted.Points = used;
            fitted.Rejected = count - used;
            calibration = fitted;
            return true;
        }

        double Miss(in CalibrationSample s)
        {
            Map(s.U, s.V, out var yaw, out var pitch);
            return Math.Sqrt((yaw - s.Yaw) * (yaw - s.Yaw) + (pitch - s.Pitch) * (pitch - s.Pitch));
        }

        double Residual(CalibrationSample[] samples, bool[] use)
        {
            double squares = 0;
            int n = 0;
            for (int i = 0; i < use.Length; i++)
                if (use[i]) { double e = Miss(samples[i]); squares += e * e; n++; }
            return Math.Sqrt(squares / n);
        }

        bool Solve(CalibrationSample[] samples, bool[] use, int leaveOut)
        {
            int n = 0;
            double su = 0, sv = 0;
            for (int i = 0; i < use.Length; i++)
                if (use[i] && i != leaveOut) { su += samples[i].U; sv += samples[i].V; n++; }
            if (n < 4) return false;
            meanU = su / n; meanV = sv / n;
            double spread = 0;
            for (int i = 0; i < use.Length; i++)
                if (use[i] && i != leaveOut)
                    spread += Math.Pow(samples[i].U - meanU, 2) + Math.Pow(samples[i].V - meanV, 2);
            scale = Math.Sqrt(spread / n / 2);
            if (scale < 1e-4) return false; // the pupil did not move

            var m = new double[Terms, Terms + 2];
            var row = new double[Terms];
            for (int i = 0; i < use.Length; i++)
            {
                if (!use[i] || i == leaveOut) continue;
                double a = (samples[i].U - meanU) / scale, b = (samples[i].V - meanV) / scale;
                row[0] = 1; row[1] = a; row[2] = b; row[3] = a * b; row[4] = a * a; row[5] = b * b;
                for (int r = 0; r < Terms; r++)
                {
                    for (int k = 0; k < Terms; k++) m[r, k] += row[r] * row[k];
                    m[r, Terms] += row[r] * samples[i].Yaw;
                    m[r, Terms + 1] += row[r] * samples[i].Pitch;
                }
            }
            for (int r = 0; r < Terms; r++) m[r, r] += Penalty[r] * n;

            for (int col = 0; col < Terms; col++)
            {
                int best = col;
                for (int r = col + 1; r < Terms; r++)
                    if (Math.Abs(m[r, col]) > Math.Abs(m[best, col])) best = r;
                if (Math.Abs(m[best, col]) < 1e-9) return false;
                for (int k = 0; k < Terms + 2; k++) { double t = m[col, k]; m[col, k] = m[best, k]; m[best, k] = t; }
                for (int r = 0; r < Terms; r++)
                {
                    if (r == col) continue;
                    double factor = m[r, col] / m[col, col];
                    for (int k = col; k < Terms + 2; k++) m[r, k] -= factor * m[col, k];
                }
            }
            for (int r = 0; r < Terms; r++)
            {
                yawTerms[r] = m[r, Terms] / m[r, r];
                pitchTerms[r] = m[r, Terms + 1] / m[r, r];
            }
            return true;
        }

        /// <summary>
        /// The quick fix after the headset slipped: look at one known point and give where the pupil is now.
        /// False (and nothing changes) when no believable shift explains it.
        /// </summary>
        public bool TryCorrect(float u, float v, float yaw, float pitch)
        {
            float oldU = OffsetU, oldV = OffsetV;
            const float step = 0.001f;
            for (int i = 0; i < 15; i++)
            {
                Map(u, v, out var y0, out var p0);
                float ey = yaw - y0, ep = pitch - p0;
                if (ey * ey + ep * ep < 1e-4f) break;
                OffsetU += step; Map(u, v, out var yu, out var pu); OffsetU -= step;
                OffsetV += step; Map(u, v, out var yv, out var pv); OffsetV -= step;
                float a = (yu - y0) / step, b = (yv - y0) / step, c = (pu - p0) / step, d = (pv - p0) / step;
                float det = a * d - b * c;
                if (Math.Abs(det) < 1e-3f) break;
                OffsetU += (ey * d - b * ep) / det;
                OffsetV += (a * ep - ey * c) / det;
            }
            Map(u, v, out var fy, out var fp);
            if (Math.Abs(fy - yaw) < 0.5f && Math.Abs(fp - pitch) < 0.5f && Math.Abs(OffsetU) < 0.3f &&
                Math.Abs(OffsetV) < 0.3f) return true;
            OffsetU = oldU; OffsetV = oldV;
            return false;
        }

        /// <summary>One line of numbers, with a version in front.</summary>
        public string Serialize()
        {
            var text = new StringBuilder("eyecal ").Append(Version);
            void Add(double value) => text.Append(' ').Append(value.ToString("R", CultureInfo.InvariantCulture));
            foreach (var t in yawTerms) Add(t);
            foreach (var t in pitchTerms) Add(t);
            Add(meanU); Add(meanV); Add(scale); Add(OffsetU); Add(OffsetV);
            Add(ErrorDegrees); Add(WorstDegrees); Add(Points); Add(Rejected);
            return text.ToString();
        }

        public static bool TryParse(string line, out EyeCalibration calibration)
        {
            calibration = null;
            var parts = line?.Trim().Split(' ');
            if (parts == null || parts.Length != 2 + 2 * Terms + 9 || parts[0] != "eyecal" ||
                parts[1] != Version.ToString(CultureInfo.InvariantCulture)) return false;
            var n = new double[parts.Length - 2];
            for (int i = 0; i < n.Length; i++)
                if (!double.TryParse(parts[i + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]) ||
                    double.IsNaN(n[i]) || double.IsInfinity(n[i])) return false;
            var c = new EyeCalibration();
            Array.Copy(n, 0, c.yawTerms, 0, Terms);
            Array.Copy(n, Terms, c.pitchTerms, 0, Terms);
            int at = 2 * Terms;
            c.meanU = n[at]; c.meanV = n[at + 1]; c.scale = n[at + 2];
            c.OffsetU = (float)n[at + 3]; c.OffsetV = (float)n[at + 4];
            c.ErrorDegrees = (float)n[at + 5]; c.WorstDegrees = (float)n[at + 6];
            c.Points = (int)n[at + 7]; c.Rejected = (int)n[at + 8];
            if (c.scale <= 0) return false;
            calibration = c;
            return true;
        }
    }

    /// <summary>
    /// Both eyes' calibration in one small text file. The caller gives the path, inside the app's private folder.
    /// </summary>
    public static class CalibrationStore
    {
        public static void Save(string path, EyeCalibration left, EyeCalibration right) =>
            File.WriteAllText(path, (left?.Serialize() ?? "none") + "\n" + (right?.Serialize() ?? "none") + "\n");

        /// <summary>False when there is no file or neither eye can be read; an unreadable eye comes back null.</summary>
        public static bool TryLoad(string path, out EyeCalibration left, out EyeCalibration right)
        {
            left = right = null;
            try
            {
                if (!File.Exists(path)) return false;
                var lines = File.ReadAllLines(path);
                if (lines.Length > 0) EyeCalibration.TryParse(lines[0], out left);
                if (lines.Length > 1) EyeCalibration.TryParse(lines[1], out right);
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            return left != null || right != null;
        }
    }

    /// <summary>Gathers the pictures of one calibration point and takes the middle value, so a wobble does not count.</summary>
    public sealed class CalibrationCollector
    {
        const int Capacity = 60;
        readonly float[] us = new float[Capacity], vs = new float[Capacity];

        public int Count { get; private set; }

        public void Clear() => Count = 0;

        public bool Add(in PupilResult p, int width, int height)
        {
            if (Count >= Capacity || !p.Found || p.Confidence < 0.6f || p.Openness < 0.8f) return false;
            EyeCalibration.Normalise(p.X, p.Y, width, height, out us[Count], out vs[Count]);
            Count++;
            return true;
        }

        public bool TryGet(float yaw, float pitch, out CalibrationSample sample, int atLeast = 8)
        {
            sample = default;
            if (Count < Math.Max(1, atLeast)) return false;
            sample = new CalibrationSample { U = Median(us), V = Median(vs), Yaw = yaw, Pitch = pitch };
            return true;
        }

        float Median(float[] values)
        {
            var copy = new float[Count];
            Array.Copy(values, copy, Count);
            Array.Sort(copy);
            return (copy[(Count - 1) / 2] + copy[Count / 2]) / 2;
        }
    }
}
