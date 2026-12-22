using System;
using System.Globalization;
using UnityEngine;

namespace DiyVr.Room
{
    public enum SurfaceKind { Wall, Floor }

    /// <summary>One look at one surface: the real plane (towards the viewer) and where the scan surface is compared with it.</summary>
    public struct SurfaceSample
    {
        public Vector3 RealNormal;
        public Vector3 RealPoint;
        /// <summary>Distance along RealNormal from the real plane to the scan surface (positive = scan is nearer to you).</summary>
        public float ScanOffset;
        public Vector3 ScanNormal;
    }

    /// <summary>The averaged result for one surface.</summary>
    public sealed class SurfaceResult
    {
        public SurfaceKind Kind;
        public Vector3 Normal;
        public Vector3 Point;
        public float Offset;
        public Vector3 ScanNormal;
        public int Used;
        public int Total;
    }

    /// <summary>Collects samples for about two seconds, drops outliers and averages. Pure.</summary>
    public sealed class SurfaceAccumulator
    {
        public const int Capacity = 64;
        public const int MinUsed = 6;
        public const float MinTolerance = 0.02f;

        private readonly SurfaceSample[] _s = new SurfaceSample[Capacity];
        private readonly float[] _tmp = new float[Capacity];
        private int _n;

        public int Count { get { return _n; } }
        public void Reset() { _n = 0; }

        public bool Add(SurfaceSample sample)
        {
            if (_n >= Capacity) return false;
            _s[_n++] = sample;
            return true;
        }

        /// <summary>Averages the samples whose offset is near the median. False if too few samples are left.</summary>
        public bool TryFinish(SurfaceKind kind, out SurfaceResult result)
        {
            result = null;
            if (_n < MinUsed) return false;
            for (int i = 0; i < _n; i++) _tmp[i] = _s[i].ScanOffset;
            float med = Median(_tmp, _n);
            for (int i = 0; i < _n; i++) _tmp[i] = Mathf.Abs(_s[i].ScanOffset - med);
            float mad = Median(_tmp, _n);
            float tol = Mathf.Max(MinTolerance, 3f * 1.4826f * mad);
            double off = 0;
            Vector3 np = Vector3.zero, nn = Vector3.zero, pp = Vector3.zero;
            int used = 0;
            for (int i = 0; i < _n; i++)
            {
                if (Mathf.Abs(_s[i].ScanOffset - med) > tol) continue;
                off += _s[i].ScanOffset;
                np += _s[i].RealNormal;
                pp += _s[i].RealPoint;
                Vector3 sn = _s[i].ScanNormal;
                if (Vector3.Dot(sn, _s[i].RealNormal) < 0f) sn = -sn;
                nn += sn;
                used++;
            }
            if (used < MinUsed) return false;
            result = new SurfaceResult
            {
                Kind = kind,
                Normal = np.normalized,
                Point = pp / used,
                Offset = (float)(off / used),
                ScanNormal = nn.sqrMagnitude > 1e-8f ? nn.normalized : np.normalized,
                Used = used,
                Total = _n,
            };
            return true;
        }

        private static float Median(float[] a, int n)
        {
            Array.Sort(a, 0, n);
            return (n & 1) == 1 ? a[n / 2] : 0.5f * (a[n / 2 - 1] + a[n / 2]);
        }
    }

    /// <summary>What the walls and floor say about where the scan sits. Only what could be measured is filled in.</summary>
    public sealed class OffsetSolution
    {
        /// <summary>Turn (degrees, positive = clockwise seen from above) that must be added to the scan.</summary>
        public bool HasTurn;
        public float TurnCorrection;
        /// <summary>Biggest difference between the walls' own turn readings, degrees.</summary>
        public float TurnSpread;
        public bool HasHeight;
        public float HeightShift;
        /// <summary>0 = no wall seen, 1 = only one direction known (walls face the same way), 2 = sideways position known.</summary>
        public int HorizontalRank;
        /// <summary>World x, z shift to add to the scan. In rank 1 only along <see cref="HorizontalDirection"/>.</summary>
        public Vector2 HorizontalShift;
        public Vector2 HorizontalDirection;
        /// <summary>The turn happens around this world point; the shifts are measured there.</summary>
        public Vector3 Pivot;
        /// <summary>Direction of "forward" for the report: towards the first wall.</summary>
        public Vector3 Forward = Vector3.forward;

        public Vector3 Shift { get { return new Vector3(HorizontalShift.x, HeightShift, HorizontalShift.y); } }
        public bool IsComplete { get { return HasTurn && HasHeight && HorizontalRank == 2; } }
        public bool HasAnything { get { return HasTurn || HasHeight || HorizontalRank > 0; } }
    }

    public static class OffsetSolver
    {
        /// <summary>A wall pair counts as "not parallel" when the smaller eigenvalue of the normals is at least this share (about 26 degrees apart).</summary>
        public const float RankRatio = 0.1f;

        public static OffsetSolution Solve(System.Collections.Generic.IList<SurfaceResult> surfaces)
        {
            var sol = new OffsetSolution();
            if (surfaces == null || surfaces.Count == 0) return sol;

            Vector3 pivot = Vector3.zero;
            int n = 0;
            for (int i = 0; i < surfaces.Count; i++) { pivot += surfaces[i].Point; n++; }
            sol.Pivot = pivot / n;

            // Turn: average of what each wall says.
            float sum = 0f, lo = float.MaxValue, hi = float.MinValue;
            int walls = 0;
            for (int i = 0; i < surfaces.Count; i++)
            {
                SurfaceResult s = surfaces[i];
                if (s.Kind != SurfaceKind.Wall) continue;
                Vector3 real = Flat(s.Normal), scan = Flat(s.ScanNormal);
                if (real.sqrMagnitude < 0.25f || scan.sqrMagnitude < 0.25f) continue;
                float phi = Vector3.SignedAngle(scan.normalized, real.normalized, Vector3.up);
                sum += phi; lo = Mathf.Min(lo, phi); hi = Mathf.Max(hi, phi);
                walls++;
                if (walls == 1) sol.Forward = -real.normalized;
            }
            if (walls > 0)
            {
                sol.HasTurn = true;
                sol.TurnCorrection = sum / walls;
                sol.TurnSpread = hi - lo;
            }
            Quaternion rot = Quaternion.AngleAxis(sol.TurnCorrection, Vector3.up);

            // Height from the floor.
            float ty = 0f;
            int floors = 0;
            float cy = 0f;
            for (int i = 0; i < surfaces.Count; i++)
            {
                SurfaceResult s = surfaces[i];
                if (s.Kind != SurfaceKind.Floor || Mathf.Abs(s.Normal.y) < 0.5f) continue;
                Vector3 q = Rotated(s, sol.Pivot, rot);
                cy += Vector3.Dot(s.Normal, s.Point - q) / s.Normal.y;
                floors++;
            }
            if (floors > 0) { ty = cy / floors; sol.HasHeight = true; sol.HeightShift = ty; }

            // Sideways position from the walls: rows w . t = c.
            double a00 = 0, a01 = 0, a11 = 0, b0 = 0, b1 = 0;
            int rows = 0;
            for (int i = 0; i < surfaces.Count; i++)
            {
                SurfaceResult s = surfaces[i];
                if (s.Kind != SurfaceKind.Wall) continue;
                Vector3 q = Rotated(s, sol.Pivot, rot);
                float c = Vector3.Dot(s.Normal, s.Point - q) - s.Normal.y * ty;
                float wx = s.Normal.x, wz = s.Normal.z;
                a00 += wx * wx; a01 += wx * wz; a11 += wz * wz;
                b0 += c * wx; b1 += c * wz;
                rows++;
            }
            if (rows == 0) return sol;
            double tr = a00 + a11;
            double disc = Math.Sqrt((a00 - a11) * (a00 - a11) * 0.25 + a01 * a01);
            double l1 = tr * 0.5 + disc, l2 = tr * 0.5 - disc;
            if (l2 >= RankRatio * rows)
            {
                double det = a00 * a11 - a01 * a01;
                sol.HorizontalRank = 2;
                sol.HorizontalShift = new Vector2((float)((a11 * b0 - a01 * b1) / det), (float)((a00 * b1 - a01 * b0) / det));
            }
            else
            {
                double vx, vz;
                if (Math.Abs(a01) < 1e-12) { if (a00 >= a11) { vx = 1; vz = 0; } else { vx = 0; vz = 1; } }
                else { vx = l1 - a11; vz = a01; }
                double len = Math.Sqrt(vx * vx + vz * vz);
                vx /= len; vz /= len;
                double amount = (vx * b0 + vz * b1) / l1;
                sol.HorizontalRank = 1;
                sol.HorizontalDirection = new Vector2((float)vx, (float)vz);
                sol.HorizontalShift = new Vector2((float)(vx * amount), (float)(vz * amount));
            }
            return sol;
        }

        private static Vector3 Flat(Vector3 v) { return new Vector3(v.x, 0f, v.z); }

        // The scan's reading point on this surface, after the turn about the pivot.
        private static Vector3 Rotated(SurfaceResult s, Vector3 pivot, Quaternion rot)
        {
            Vector3 q = s.Point + s.Normal * s.Offset;
            return pivot + rot * (q - pivot);
        }
    }

    /// <summary>Applying, limiting, judging and describing a solution.</summary>
    public static class Correction
    {
        public const float MaxShiftMeters = 0.30f;
        public const float MaxTurnDegrees = 10f;
        public const float PassMeters = 0.03f;
        public const float PassDegrees = 1f;

        /// <summary>Where the scan goes once the solution is applied (turn about the pivot, then shift).</summary>
        public static ScanPose Apply(ScanPose world, OffsetSolution s)
        {
            float turn = s.HasTurn ? s.TurnCorrection : 0f;
            Vector3 p = s.Pivot + Quaternion.AngleAxis(turn, Vector3.up) * (world.Position - s.Pivot) + s.Shift;
            return new ScanPose(p, ScanAlignMath.NormalizeYaw(world.YawDegrees + turn));
        }

        /// <summary>Null if the correction is allowed, else the message to show.</summary>
        public static string Refusal(OffsetSolution s)
        {
            if (s == null || !s.HasAnything) return "Nothing measured yet.";
            if (s.Shift.magnitude > MaxShiftMeters || (s.HasTurn && Mathf.Abs(s.TurnCorrection) > MaxTurnDegrees))
                return "Too far off (over 30 cm or 10 degrees). Align the scan by hand first, then check again.";
            return null;
        }

        /// <summary>Size of the position error in metres (what is known) and the turn error in degrees.</summary>
        public static bool Passes(float shiftMeters, float turnDegrees)
        {
            return shiftMeters <= PassMeters && Mathf.Abs(turnDegrees) <= PassDegrees;
        }

        /// <summary>The scan's error in a frame facing the first wall: x = right, y = up, z = forward. Zero where unknown.</summary>
        public static Vector3 ScanError(OffsetSolution s)
        {
            Vector3 d = -s.Shift;
            Vector3 f = s.Forward;
            Vector3 right = Vector3.Cross(Vector3.up, f);
            return new Vector3(Vector3.Dot(d, right), d.y, Vector3.Dot(d, f));
        }

        public static float ScanTurnError(OffsetSolution s) { return s.HasTurn ? -s.TurnCorrection : 0f; }

        private static string Cm(float m) { return (Mathf.Abs(m) * 100f).ToString("0.0", CultureInfo.InvariantCulture); }

        /// <summary>"Scan is 2.1 cm too far left, 0.4 cm too high, turned 0.3 degrees clockwise." Only what is known.</summary>
        public static string Describe(OffsetSolution s)
        {
            if (s == null || !s.HasAnything) return "Nothing measured yet.";
            Vector3 e = ScanError(s);
            var parts = new System.Collections.Generic.List<string>();
            if (s.HorizontalRank > 0)
            {
                if (Mathf.Abs(e.x) >= 0.0005f || s.HorizontalRank == 2) parts.Add(Cm(e.x) + " cm too far " + (e.x < 0f ? "left" : "right"));
                if (Mathf.Abs(e.z) >= 0.0005f || s.HorizontalRank == 2) parts.Add(Cm(e.z) + " cm too far " + (e.z < 0f ? "back" : "forward"));
            }
            if (s.HasHeight) parts.Add(Cm(e.y) + " cm too " + (e.y < 0f ? "low" : "high"));
            if (s.HasTurn)
            {
                float t = ScanTurnError(s);
                parts.Add("turned " + Mathf.Abs(t).ToString("0.0", CultureInfo.InvariantCulture) + " degrees " + (t < 0f ? "counter-clockwise" : "clockwise"));
            }
            return "Scan is " + string.Join(", ", parts.ToArray()) + ".";
        }

        /// <summary>What could not be measured, or "" when everything was.</summary>
        public static string MissingText(OffsetSolution s)
        {
            if (s == null) return "";
            if (!s.HasTurn && s.HorizontalRank == 0) { if (!s.HasHeight) return ""; return "No wall measured: sideways position and turn unknown."; }
            if (s.HorizontalRank == 1) return "Walls face the same way: sideways position along the wall not known.";
            if (!s.HasHeight) return "Floor not measured: height unknown.";
            return "";
        }
    }
}
