using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>
    /// Pure logic: a coarse depth grid plus the camera model and the camera pose of the SAME frame become world
    /// points; the ones that are floor, ceiling, the wearer's own hands and arms, or explained by the room scan are
    /// dropped; what is left and close, in several neighbouring cells, for several samples in a row, is a hazard.
    ///
    /// Frames: depth values are metres along the camera z axis, grid row 0 is the top of the camera image and the
    /// camera image is not rotated (the phone is in landscape, the same convention as HandProjection and
    /// PassthroughLayout). Use the AR camera pose of the frame, never the predicted head pose.
    /// Without a scan the only rule left is "closer than <see cref="DepthHazardSettings.NoScanDistance"/>".
    /// No allocations after construction.
    /// </summary>
    public sealed class DepthHazardLogic
    {
        public readonly DepthHazardSettings Settings;
        public readonly int Cols, Rows;

        private readonly Vector3[] _localDir;   // unit ray per cell, camera space
        private readonly float[] _rayScale;     // length of the z = 1 ray, depth z -> straight-line distance
        private readonly Vector3[] _worldDir;
        private readonly float[] _range;        // straight-line distance per candidate cell
        private readonly bool[] _candidate;
        private DepthCameraModel _builtFor;
        private int _hitStreak, _missStreak, _unseenSamples;
        private Vector3 _position;

        /// <summary>True while a hazard is shown (after confirming, until it has cleared).</summary>
        public bool Active { get; private set; }
        /// <summary>World direction (unit) from the camera to the hazard. Only meaningful while Active.</summary>
        public Vector3 Direction { get; private set; }
        /// <summary>Straight-line distance in metres. Only meaningful while Active.</summary>
        public float Distance { get; private set; }
        /// <summary>
        /// True while the hazard is only remembered: its place has left the camera's view (you turned away), so it
        /// cannot be seen now. Do not start an auto peek from a remembered hazard.
        /// </summary>
        public bool Remembered { get; private set; }
        /// <summary>World position of the hazard (nearest point) at the last sighting. Only meaningful while Active.</summary>
        public Vector3 Position { get { return _position; } }
        /// <summary>Candidate cells (after all filters) in the last sample, before the neighbour rule.</summary>
        public int LastCandidateCells { get; private set; }
        /// <summary>True if the last sample ran with a scan.</summary>
        public bool LastUsedScan { get; private set; }
        public int SampleCount { get; private set; }

        public DepthHazardLogic(int cols, int rows, DepthHazardSettings settings = null)
        {
            Cols = cols; Rows = rows;
            Settings = settings ?? new DepthHazardSettings();
            int n = cols * rows;
            _localDir = new Vector3[n];
            _rayScale = new float[n];
            _worldDir = new Vector3[n];
            _range = new float[n];
            _candidate = new bool[n];
        }

        public void Reset()
        {
            Active = false; Remembered = false; _hitStreak = 0; _missStreak = 0; _unseenSamples = 0; LastCandidateCells = 0;
        }

        /// <summary>True if the world point falls inside the camera image (in front of it, within the field of view).</summary>
        public static bool InCameraView(DepthCameraModel k, Vector3 camPos, Quaternion camRot, Vector3 world)
        {
            Vector3 local = Quaternion.Inverse(camRot) * (world - camPos);
            if (local.z <= 0.01f) return false;
            float u = k.Cx + k.Fx * local.x / local.z;
            float v = k.Cy - k.Fy * local.y / local.z;
            return u >= 0f && u <= k.Width && v >= 0f && v <= k.Height;
        }

        /// <summary>The unit camera-space direction of a grid cell centre (for tests and visuals).</summary>
        public Vector3 CellLocalDirection(int col, int row, DepthCameraModel k)
        {
            Vector3 r = k.Ray((col + 0.5f) / Cols * k.Width, (row + 0.5f) / Rows * k.Height);
            return r.normalized;
        }

        private void BuildTables(DepthCameraModel k)
        {
            if (_builtFor.Fx == k.Fx && _builtFor.Fy == k.Fy && _builtFor.Cx == k.Cx && _builtFor.Cy == k.Cy
                && _builtFor.Width == k.Width && _builtFor.Height == k.Height && _builtFor.IsValid) return;
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    Vector3 ray = k.Ray((c + 0.5f) / Cols * k.Width, (r + 0.5f) / Rows * k.Height);
                    int i = r * Cols + c;
                    _rayScale[i] = ray.magnitude;
                    _localDir[i] = ray / _rayScale[i];
                }
            }
            _builtFor = k;
        }

        /// <summary>Tolerance, metres, for "the scan explains this point" at a given distance.</summary>
        public float ScanTolerance(float distance)
        {
            return Settings.ScanToleranceBase + Settings.ScanTolerancePerMetre * distance;
        }

        /// <summary>
        /// Handles one depth sample. <paramref name="depth"/> (metres along z, 0 = no value) and the optional
        /// <paramref name="confidence"/> (0..1) are Cols * Rows long. <paramref name="scan"/> and <paramref name="hands"/> may be null.
        /// </summary>
        public void Process(float[] depth, float[] confidence, DepthCameraModel model, Vector3 camPos, Quaternion camRot,
            IScanProbe scan, DepthHandSet hands)
        {
            int n = Cols * Rows;
            if (depth == null || depth.Length < n || !model.IsValid) return;
            BuildTables(model);
            SampleCount++;

            DepthHazardSettings s = Settings;
            bool hasScan = scan != null && scan.HasScan;
            bool hasFloor = scan != null && scan.HasFloor;
            float floorY = hasFloor ? scan.FloorY : 0f;
            LastUsedScan = hasScan;
            float limit = hasScan ? s.HazardDistance : s.NoScanDistance;
            if (Active) limit += s.ExitMargin;
            float cosCone = Mathf.Cos(s.ArmConeDegrees * Mathf.Deg2Rad);

            int candidates = 0;
            for (int i = 0; i < n; i++)
            {
                _candidate[i] = false;
                float z = depth[i];
                if (!(z > 0f)) continue;
                if (confidence != null && confidence[i] < s.MinConfidence) continue;
                float range = z * _rayScale[i];
                if (range < s.MinRange || range > limit) continue;

                Vector3 dir = camRot * _localDir[i];
                Vector3 p = camPos + dir * range;
                if (hasFloor && p.y <= floorY + s.FloorTolerance) continue;
                if (p.y > camPos.y + s.OverheadAboveCamera) continue;
                if (hasFloor && p.y > floorY + s.CeilingHeight) continue;
                if (hands != null && IsHand(hands, p, dir, range, camPos, cosCone)) continue;
                float tol = ScanTolerance(range);
                float hit;
                // A scan surface at or before this depth (plus tolerance) explains the point. A scan surface far
                // behind means something stands in front of it.
                if (hasScan && scan.Raycast(camPos, dir, range + tol, out hit)) continue;

                _candidate[i] = true;
                _worldDir[i] = dir;
                _range[i] = range;
                candidates++;
            }
            LastCandidateCells = candidates;

            bool found = false;
            float nearest = float.MaxValue;
            Vector3 sum = Vector3.zero;
            if (candidates >= s.MinNeighbourCells)
            {
                for (int r = 0; r < Rows; r++)
                {
                    for (int c = 0; c < Cols; c++)
                    {
                        int i = r * Cols + c;
                        if (!_candidate[i] || CountNeighbours(r, c) < s.MinNeighbourCells) continue;
                        found = true;
                        if (_range[i] < nearest) nearest = _range[i];
                    }
                }
                if (found)
                {
                    for (int r = 0; r < Rows; r++)
                    {
                        for (int c = 0; c < Cols; c++)
                        {
                            int i = r * Cols + c;
                            if (!_candidate[i] || _range[i] > nearest + 0.3f || CountNeighbours(r, c) < s.MinNeighbourCells) continue;
                            sum += _worldDir[i];
                        }
                    }
                }
            }

            if (found)
            {
                _hitStreak++; _missStreak = 0; _unseenSamples = 0; Remembered = false;
                Vector3 dirNew = sum.sqrMagnitude > 1e-6f ? sum.normalized : Vector3.forward;
                if (Active)
                {
                    float a = Mathf.Clamp01(s.Smoothing);
                    Vector3 d = Vector3.Slerp(Direction, dirNew, a);
                    Direction = d.sqrMagnitude > 1e-6f ? d.normalized : dirNew;
                    Distance = Mathf.Lerp(Distance, nearest, a);
                    _position = camPos + Direction * Distance;
                }
                else if (_hitStreak >= s.ConfirmSamples)
                {
                    Active = true;
                    Direction = dirNew;
                    Distance = nearest;
                    _position = camPos + Direction * Distance;
                }
            }
            else
            {
                _hitStreak = 0;
                if (!Active) { _missStreak++; return; }
                if (InCameraView(model, camPos, camRot, _position))
                {
                    // Its place is in view and nothing is there: it left.
                    Remembered = false;
                    _unseenSamples = 0;
                    _missStreak++;
                    if (_missStreak >= s.ClearSamples) { Active = false; _missStreak = 0; }
                }
                else
                {
                    // Out of view (turned away): keep it for a while, and let walking update direction and distance.
                    _missStreak = 0;
                    _unseenSamples++;
                    Vector3 to = _position - camPos;
                    float dist = to.magnitude;
                    if (_unseenSamples > s.RememberSamples || dist > limit || dist < 1e-3f)
                    {
                        Active = false; Remembered = false; _unseenSamples = 0;
                    }
                    else
                    {
                        Remembered = true;
                        Direction = to / dist;
                        Distance = dist;
                    }
                }
            }
        }

        private int CountNeighbours(int row, int col)
        {
            int count = 0;
            for (int dr = -1; dr <= 1; dr++)
            {
                int r = row + dr;
                if (r < 0 || r >= Rows) continue;
                for (int dc = -1; dc <= 1; dc++)
                {
                    int c = col + dc;
                    if (c < 0 || c >= Cols) continue;
                    if (_candidate[r * Cols + c]) count++;
                }
            }
            return count;
        }

        private bool IsHand(DepthHandSet hands, Vector3 p, Vector3 dir, float range, Vector3 camPos, float cosCone)
        {
            float r2 = Settings.HandRadius * Settings.HandRadius;
            for (int h = 0; h < hands.PointCount; h++)
                if ((p - hands.Points[h]).sqrMagnitude < r2) return true;
            for (int w = 0; w < hands.WristCount; w++)
            {
                Vector3 toWrist = hands.Wrists[w] - camPos;
                float dist = toWrist.magnitude;
                if (dist < 0.01f) return true;
                if (Vector3.Dot(dir, toWrist / dist) >= cosCone && range <= dist + Settings.ArmReach) return true;
            }
            return false;
        }
    }
}
