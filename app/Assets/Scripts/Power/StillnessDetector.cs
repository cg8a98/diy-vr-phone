using UnityEngine;

namespace DiyVr.Power
{
    /// <summary>
    /// True once the head has stayed inside a tiny box (distance and angle from where it settled) for a while.
    /// Because it compares with the settling pose, slow drifting also counts as movement. Lost tracking, input or
    /// a blocker count as movement too, so it errs towards "awake". Pure.
    /// </summary>
    public sealed class StillnessDetector
    {
        /// <summary>A gap this long between updates (app was in the background) starts over.</summary>
        public const double MaxGapSeconds = 2.0;

        private readonly double _seconds;
        private readonly float _metres, _degrees;
        private Vector3 _anchorPos;
        private Quaternion _anchorRot = Quaternion.identity;
        private double _since = double.NaN, _last;

        public bool Still { get; private set; }

        public StillnessDetector(double seconds, float metres, float degrees)
        {
            _seconds = seconds; _metres = metres; _degrees = degrees;
        }

        public bool Update(double now, Vector3 position, Quaternion rotation, bool tracking, bool activity)
        {
            bool restart = double.IsNaN(_since) || !tracking || activity || now - _last > MaxGapSeconds
                || (position - _anchorPos).sqrMagnitude > _metres * _metres
                || Quaternion.Angle(rotation, _anchorRot) > _degrees;
            _last = now;
            if (restart)
            {
                _anchorPos = position;
                _anchorRot = rotation;
                _since = now;
                Still = false;
            }
            else if (now - _since >= _seconds) Still = true;
            return Still;
        }
    }
}
