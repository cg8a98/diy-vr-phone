using System.Collections.Generic;
using DiyVr.Hands;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>Maths: tracked hand landmarks to world points (the same way DepthController does it).</summary>
    public static class ReskinHandPoints
    {
        /// <summary>Wrist, thumb tip, index tip, middle knuckle (palm centre), middle tip.</summary>
        public static readonly int[] Landmarks = { 0, 4, 8, 9, 12 };
        /// <summary>Which of <see cref="Landmarks"/> stands for "the hand" when one point is needed (the palm).</summary>
        public const int PalmIndex = 3;

        /// <summary>Adds the world points of one hand to <paramref name="into"/> (5 points). Returns how many were added.</summary>
        public static int AddHand(HandPose pose, HandFrameInfo frame, List<Vector3> into)
        {
            if (pose == null || pose.Landmarks == null || pose.Landmarks.Length < HandPose.LandmarkCount) return 0;
            if (!frame.Intrinsics.IsValid) return 0;
            HandIntrinsics k = frame.Intrinsics;
            float depth = HandProjection.EstimateDepth(pose.Landmarks, k);
            for (int i = 0; i < Landmarks.Length; i++)
            {
                Vector3 lm = pose.Landmarks[Landmarks[i]];
                into.Add(frame.ToWorld(HandProjection.Direction(lm.x * k.Width, lm.y * k.Height, k) * depth));
            }
            return Landmarks.Length;
        }
    }

    /// <summary>The newest tracked hand points in the world, shared by the re-skin game. Written by <see cref="ReskinHandProbe"/>.</summary>
    public static class ReskinHands
    {
        public const int MaxPoints = 10;
        public const float FreshSeconds = 0.5f;

        private static readonly Vector3[] Pts = new Vector3[MaxPoints];
        private static int _count;
        private static float _at = -100f;

        internal static void Set(List<Vector3> points, float now)
        {
            _count = Mathf.Min(points.Count, MaxPoints);
            for (int i = 0; i < _count; i++) Pts[i] = points[i];
            _at = now;
        }

        internal static void Clear() { _count = 0; }

        /// <summary>Copies the fresh hand points into <paramref name="into"/> from <paramref name="offset"/>. Returns how many.</summary>
        public static int CopyFresh(Vector3[] into, int offset, float now)
        {
            if (_count == 0 || now - _at > FreshSeconds) return 0;
            int n = Mathf.Min(_count, into.Length - offset);
            for (int i = 0; i < n; i++) into[offset + i] = Pts[i];
            return n;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _count = 0; _at = -100f; }
    }

    /// <summary>
    /// Always on (not only in the game): feeds the tracked hand positions to <see cref="RoomBoundary.SetProbe"/> so the
    /// boundary wall lights up near a hand, and keeps <see cref="ReskinHands"/> up to date for the game.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ReskinHandProbe : MonoBehaviour
    {
        private HandTrackingService _hands;
        private float _nextLookup;
        private int _version = -1;
        private float _seenAt = -100f;
        private readonly List<Vector3> _points = new List<Vector3>(ReskinHands.MaxPoints);
        private readonly Vector3[] _palms = new Vector3[RoomBoundary.ProbeSlots];
        private int _palmCount;

        private void Update()
        {
            float now = Time.unscaledTime;
            if (_hands == null)
            {
                if (now < _nextLookup) return;
                _nextLookup = now + 1f;
                _hands = FindFirstObjectByType<HandTrackingService>();
                if (_hands == null) return;
            }
            int v = _hands.ResultVersion;
            if (v != _version)
            {
                _version = v;
                _seenAt = now;
                Refresh();
            }
            if (now - _seenAt > ReskinHands.FreshSeconds)
            {
                ReskinHands.Clear();
                return;
            }
            // The probe lifetime is short, so repeat the last known palms every frame while the result is fresh.
            for (int i = 0; i < _palmCount; i++) RoomBoundary.SetProbe(i, _palms[i]);
        }

        private void Refresh()
        {
            _points.Clear();
            _palmCount = 0;
            var list = _hands.LatestHands;
            if (list == null) { ReskinHands.Clear(); return; }
            HandFrameInfo frame = _hands.LatestFrame;
            for (int h = 0; h < list.Count && _palmCount < _palms.Length; h++)
            {
                int before = _points.Count;
                if (ReskinHandPoints.AddHand(list[h], frame, _points) == 0) continue;
                _palms[_palmCount++] = _points[before + ReskinHandPoints.PalmIndex];
            }
            ReskinHands.Set(_points, Time.unscaledTime);
        }
    }
}
