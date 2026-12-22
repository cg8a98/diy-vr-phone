using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>Remembers the last half second of gaze hits and gives a steady average (drops stray hits). Pure.</summary>
    public sealed class GazeAverager
    {
        public const int Capacity = 64;
        public const float Window = 0.5f;
        public const float KeepRadius = 0.04f;
        public const int MinHits = 5;

        private readonly Vector3[] _p = new Vector3[Capacity];
        private readonly float[] _t = new float[Capacity];
        private readonly float[] _tmp = new float[Capacity];
        private int _head, _count;

        public void Clear() { _head = 0; _count = 0; }

        public void Add(float time, Vector3 point)
        {
            _p[_head] = point;
            _t[_head] = time;
            _head = (_head + 1) % Capacity;
            if (_count < Capacity) _count++;
        }

        public bool TryAverage(float now, out Vector3 average)
        {
            average = Vector3.zero;
            int n = 0;
            Vector3 med = Vector3.zero;
            for (int axis = 0; axis < 3; axis++)
            {
                n = 0;
                for (int i = 0; i < _count; i++)
                    if (now - _t[i] <= Window && now - _t[i] >= 0f) _tmp[n++] = _p[i][axis];
                if (n < MinHits) return false;
                Array.Sort(_tmp, 0, n);
                med[axis] = _tmp[n / 2];
            }
            Vector3 sum = Vector3.zero;
            int kept = 0;
            for (int i = 0; i < _count; i++)
            {
                if (now - _t[i] > Window || now - _t[i] < 0f) continue;
                if ((_p[i] - med).sqrMagnitude > KeepRadius * KeepRadius) continue;
                sum += _p[i];
                kept++;
            }
            if (kept < MinHits || kept * 10 < n * 4) return false;
            average = sum / kept;
            return true;
        }
    }

    public enum SizePhase { NeedFirst, NeedSecond, Adjust }

    /// <summary>Check A: two picked points, the tape value, up to five pairs. Pure.</summary>
    public sealed class SizeCheckLogic
    {
        public const int MaxPairs = 5;
        public const float MinSeparation = 1.5f;
        public const float MaxTapeOffset = 0.5f;
        public const float PassMeters = 0.03f;

        public struct Pair
        {
            public float Scan, Tape;
            public float DiffCm { get { return (Scan - Tape) * 100f; } }
            public float Percent { get { return Tape > 0f ? (Scan - Tape) / Tape * 100f : 0f; } }
            public bool Passes { get { return Mathf.Abs(Scan - Tape) <= PassMeters; } }
        }

        private readonly List<Pair> _pairs = new List<Pair>();
        public SizePhase Phase { get; private set; }
        public Vector3 First { get; private set; }
        public Vector3 Second { get; private set; }
        /// <summary>Scan distance between the points, rounded to the millimetre.</summary>
        public float ScanMeters { get; private set; }
        /// <summary>Tape minus scan, metres.</summary>
        public float TapeOffset { get; private set; }
        public IList<Pair> Pairs { get { return _pairs; } }
        public float TapeMeters { get { return ScanMeters + TapeOffset; } }

        public void Begin() { Phase = SizePhase.NeedFirst; TapeOffset = 0f; ScanMeters = 0f; }

        /// <summary>Takes a picked point. Returns a message when the point was refused, else null.</summary>
        public string SetPoint(Vector3 p)
        {
            if (Phase == SizePhase.NeedFirst)
            {
                First = p;
                Phase = SizePhase.NeedSecond;
                return null;
            }
            if (Phase == SizePhase.NeedSecond)
            {
                float d = Vector3.Distance(First, p);
                if (d < MinSeparation) return "Too close to point 1: pick a point at least 1.5 m away.";
                Second = p;
                ScanMeters = Mathf.Round(d * 1000f) / 1000f;
                TapeOffset = 0f;
                Phase = SizePhase.Adjust;
                return null;
            }
            // Picking again while adjusting starts a new pair.
            Begin();
            return SetPoint(p);
        }

        public void SetTapeOffset(float meters)
        {
            TapeOffset = Mathf.Round(Mathf.Clamp(meters, -MaxTapeOffset, MaxTapeOffset) * 1000f) / 1000f;
        }

        public void AdjustTape(float deltaMeters) { SetTapeOffset(TapeOffset + deltaMeters); }

        /// <summary>Stores the pair. False if there is nothing to save or five pairs are saved already.</summary>
        public bool Save()
        {
            if (Phase != SizePhase.Adjust || _pairs.Count >= MaxPairs || TapeMeters <= 0f) return false;
            _pairs.Add(new Pair { Scan = ScanMeters, Tape = TapeMeters });
            Begin();
            return true;
        }

        public void ClearPairs() { _pairs.Clear(); Begin(); }

        public bool AverageError(out float percent, out float absCm)
        {
            percent = 0f; absCm = 0f;
            if (_pairs.Count == 0) return false;
            for (int i = 0; i < _pairs.Count; i++) { percent += _pairs[i].Percent; absCm += Mathf.Abs(_pairs[i].DiffCm); }
            percent /= _pairs.Count;
            absCm /= _pairs.Count;
            return true;
        }

        private static string F(float v, string f) { return v.ToString(f, CultureInfo.InvariantCulture); }

        /// <summary>"Scan 3.412 m, tape 3.400 m: 1.2 cm too long (+0.35 %)".</summary>
        public static string PairText(Pair p)
        {
            float d = p.DiffCm;
            string how = Mathf.Abs(d) < 0.05f ? "spot on" : F(Mathf.Abs(d), "0.0") + " cm too " + (d > 0f ? "long" : "short");
            return "Scan " + F(p.Scan, "0.000") + " m, tape " + F(p.Tape, "0.000") + " m: " + how + " (" + (p.Percent >= 0f ? "+" : "") + F(p.Percent, "0.00") + " %)";
        }

        public string SummaryText()
        {
            float pct, cm;
            if (!AverageError(out pct, out cm)) return "No pairs saved yet.";
            string big = Mathf.Abs(pct) < 0.05f ? "right size" : "scan is " + F(Mathf.Abs(pct), "0.00") + " % too " + (pct > 0f ? "big" : "small");
            return "Average (" + _pairs.Count + "): " + big + ", off by " + F(cm, "0.0") + " cm";
        }
    }

    /// <summary>Check B apply and undo, in room coordinates, against any scan holder (the real align controller or a fake in tests).</summary>
    public interface IScanPoseTarget
    {
        bool Available { get; }
        /// <summary>The scan's pose in the world now.</summary>
        ScanPose World { get; }
        /// <summary>Converts a world pose into room coordinates (what is saved) and back.</summary>
        ScanPose ToRoom(ScanPose world);
        bool HasSaved { get; }
        ScanPose Saved { get; }
        /// <summary>Moves the scan to this room pose and saves it. False if that failed.</summary>
        bool SetSaved(ScanPose inRoom);
    }

    public sealed class CorrectionHistory
    {
        private bool _has;
        private ScanPose _before;
        public bool CanUndo { get { return _has; } }

        /// <summary>Applies the solution. Returns null when done, else the reason it was not.</summary>
        public string Apply(IScanPoseTarget target, OffsetSolution solution)
        {
            string refusal = Correction.Refusal(solution);
            if (refusal != null) return refusal;
            if (target == null || !target.Available) return "No scan loaded, or the room frame is not locked.";
            ScanPose before = target.HasSaved ? target.Saved : target.ToRoom(target.World);
            ScanPose after = target.ToRoom(Correction.Apply(target.World, solution));
            if (!target.SetSaved(after)) return "Could not save the new position.";
            _before = before;
            _has = true;
            return null;
        }

        public string Undo(IScanPoseTarget target)
        {
            if (!_has) return "Nothing to undo.";
            if (target == null || !target.Available) return "No scan loaded, or the room frame is not locked.";
            if (!target.SetSaved(_before)) return "Could not save the old position.";
            _has = false;
            return null;
        }

        public void Forget() { _has = false; }
    }

    /// <summary>Turns the depth grid into world points for the plane finder.</summary>
    public static class DepthPoints
    {
        public static int Build(float[] grid, float[] conf, int cols, int rows, DepthCameraModel model, Vector3 camPos, Quaternion camRot, Vector3[] into)
        {
            int n = 0;
            if (!model.IsValid) return 0;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    int i = r * cols + c;
                    float d = grid[i];
                    if (!(d > 0.3f) || d > 6f) continue;
                    if (conf != null && conf[i] < 0.3f) continue;
                    float u = (c + 0.5f) * model.Width / cols;
                    float v = (r + 0.5f) * model.Height / rows;
                    into[n++] = camPos + camRot * (model.Ray(u, v) * d);
                }
            return n;
        }
    }
}
