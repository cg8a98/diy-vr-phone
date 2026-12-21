using System.Collections.Generic;
using DiyVr.Gestures;
using DiyVr.Hands;
using UnityEngine;

namespace DiyVr.Ui
{
    /// <summary>
    /// Turns hand tracking results into one "UI pinch": one PinchDetector per stable hand slot (see <see cref="PinchSlots"/>),
    /// the first hand to pinch owns the press until it lets go. Pure (no scene access).
    /// Hand results arrive at about 25 fps and the app runs at 60: frames without a new result call <see cref="Tick"/>, never
    /// UpdateLost (which would cancel the debounce every frame so a pinch could never start).
    /// </summary>
    public sealed class PinchFeed
    {
        private readonly PinchDetector[] _detectors = { new PinchDetector(), new PinchDetector() };
        private readonly bool[] _seen = new bool[2];
        private readonly Vector2[] _tan = new Vector2[2];
        private int _lastVersion = -1;
        private int _owner = -1;

        /// <summary>True while the owning hand pinches.</summary>
        public bool Pinching { get { return _owner >= 0; } }
        /// <summary>True on the frame the pinch started.</summary>
        public bool Started { get; private set; }
        /// <summary>True on the frame the pinch ended.</summary>
        public bool Ended { get; private set; }

        /// <summary>
        /// Direction of the pinch point as seen from the eye: x right, y up, in tangent units (1 = 45 degrees). Meaningful while
        /// <see cref="Pinching"/>. Multiply by the panel distance to get metres on the panel.
        /// </summary>
        public Vector2 Tan { get; private set; }

        /// <summary>Call every frame. <paramref name="version"/> is HandTrackingService.ResultVersion.</summary>
        public void Update(int version, IReadOnlyList<HandPose> hands, IReadOnlyList<int> slots, HandIntrinsics k, float now)
        {
            Started = false;
            Ended = false;
            if (version == _lastVersion)
            {
                for (int i = 0; i < _detectors.Length; i++) _detectors[i].Tick(now);
                Resolve();
                return;
            }
            _lastVersion = version;

            float aspect = k.IsValid ? k.Width / k.Height : 1f;
            int[] assigned = PinchSlots.Assign(hands, slots);
            for (int i = 0; i < _seen.Length; i++) _seen[i] = false;
            for (int h = 0; h < assigned.Length; h++)
            {
                int slot = assigned[h];
                Vector3 thumb, index; float scale;
                if (!PinchLandmarks.TryGet(hands[h].Landmarks, aspect, out thumb, out index, out scale)) continue;
                _seen[slot] = true;
                _detectors[slot].Update(thumb, index, scale, now);
                Vector3[] lm = hands[h].Landmarks;
                float u = (lm[PinchLandmarks.ThumbTip].x + lm[PinchLandmarks.IndexTip].x) * 0.5f;
                float v = (lm[PinchLandmarks.ThumbTip].y + lm[PinchLandmarks.IndexTip].y) * 0.5f;
                _tan[slot] = Tangent(u, v, k);
            }
            for (int i = 0; i < _detectors.Length; i++)
                if (!_seen[i]) _detectors[i].UpdateLost(now);
            Resolve();
        }

        /// <summary>Forget everything (menu closed, hands service gone).</summary>
        public void Reset()
        {
            for (int i = 0; i < _detectors.Length; i++) _detectors[i].Reset();
            if (_owner >= 0) Ended = true;
            _owner = -1;
            _lastVersion = -1;
        }

        /// <summary>Direction from the camera to image point (u, v): v is down in the image, y is up in the result.</summary>
        public static Vector2 Tangent(float u, float v, HandIntrinsics k)
        {
            if (!k.IsValid) return new Vector2((u - 0.5f) * 1.6f, (0.5f - v) * 0.9f);
            return new Vector2((u * k.Width - k.Cx) / k.Fx, (k.Cy - v * k.Height) / k.Fy);
        }

        private void Resolve()
        {
            if (_owner >= 0 && !_detectors[_owner].IsPinching)
            {
                _owner = -1;
                Ended = true;
            }
            if (_owner < 0)
            {
                for (int i = 0; i < _detectors.Length; i++)
                {
                    if (!_detectors[i].IsPinching) continue;
                    _owner = i;
                    Started = true;
                    break;
                }
            }
            if (_owner >= 0) Tan = _tan[_owner];
        }
    }
}
