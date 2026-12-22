using System;
using UnityEngine;

namespace DiyVr.Tracking
{
    /// <summary>Tuning for the head pose pipeline. Defaults are a starting point for handheld testing.</summary>
    [Serializable]
    public sealed class HeadPoseSettings
    {
        [Tooltip("Prediction horizon in seconds at 60 fps: one frame plus pipeline latency. Default 20 ms. Longer frames add to it.")]
        public float predictionSeconds = 0.020f;
        [Tooltip("Position cutoff at rest (Hz). Lower = steadier but laggier when slow.")]
        public float positionMinCutoff = 1.5f;
        [Tooltip("Position speed coefficient. Higher = less lag in motion.")]
        public float positionBeta = 8f;
        [Tooltip("Rotation cutoff at rest (Hz).")]
        public float rotationMinCutoff = 2.0f;
        [Tooltip("Rotation speed coefficient, per rad/s.")]
        public float rotationBeta = 4f;
        [Tooltip("Cutoff for the speed estimate inside the filters (Hz).")]
        public float derivativeCutoff = 1.0f;
        [Tooltip("Turn smoothing and prediction off (raw ARCore pose) for comparison.")]
        public bool bypass;
    }

    /// <summary>
    /// Raw ARCore pose in, smoothed and predicted head pose out. Holds the last pose when tracking is lost
    /// and restarts the filters when it comes back (no smoothing across a jump). Plain C#, unit-tested.
    /// </summary>
    public sealed class HeadPoseTracker
    {
        public readonly HeadPoseSettings Settings;
        private readonly OneEuroPositionFilter _posFilter = new OneEuroPositionFilter();
        private readonly OneEuroRotationFilter _rotFilter = new OneEuroRotationFilter();
        private readonly PoseExtrapolator _extrap = new PoseExtrapolator();

        private readonly DisplayTimeEstimator _frames = new DisplayTimeEstimator();
        /// <summary>How fast the horizon may change (seconds per second), so a frame-rate switch never makes the world jump.</summary>
        public const float HorizonSlewPerSecond = 0.04f;

        private float _horizon = float.NaN;
        private bool _hasPose;
        private bool _tracking = true;
        private double _lastTime;
        private Vector3 _outPos;
        private Quaternion _outRot = Quaternion.identity;

        /// <summary>Raised when tracking is lost (false) or regained (true).</summary>
        public event Action<bool> TrackingChanged;

        public HeadPoseTracker(HeadPoseSettings settings = null)
        {
            Settings = settings ?? new HeadPoseSettings();
        }

        /// <summary>True while ARCore reports good tracking.</summary>
        public bool IsTracking { get { return _tracking; } }
        public bool HasPose { get { return _hasPose; } }
        public Vector3 Position { get { return _outPos; } }
        public Quaternion Rotation { get { return _outRot; } }

        /// <summary>The app's frame cap in frames per second (0 or less = none).</summary>
        public int FrameCap { get; set; }
        /// <summary>Prediction horizon used for the newest pose, in seconds.</summary>
        public float Horizon { get { return float.IsNaN(_horizon) ? Settings.predictionSeconds : _horizon; } }

        /// <summary>
        /// Feeds one frame. When <paramref name="tracking"/> is false the raw pose is ignored and the last output is held.
        /// </summary>
        public void Update(double time, Vector3 rawPosition, Quaternion rawRotation, bool tracking)
        {
            if (tracking != _tracking)
            {
                _tracking = tracking;
                if (tracking)
                {
                    // The pose may have jumped while lost: start clean.
                    _posFilter.Reset(); _rotFilter.Reset(); _extrap.Clear();
                    _hasTimeBase = false;
                    _frames.Clear();
                }
                var handler = TrackingChanged;
                if (handler != null) handler(tracking);
            }
            if (!tracking) return; // hold last pose

            ApplySettings();
            float dt = _hasTimeBase ? (float)(time - _lastTime) : 0f;
            _lastTime = time;
            _hasTimeBase = true;
            _hasPose = true;
            UpdateHorizon(dt);

            if (Settings.bypass)
            {
                _outPos = rawPosition; _outRot = rawRotation;
                return;
            }

            Vector3 fp = _posFilter.Filter(rawPosition, dt);
            Quaternion fr = _rotFilter.Filter(rawRotation, dt);
            _extrap.AddSample(time, fp, fr);
            _extrap.Predict(_horizon, out _outPos, out _outRot);
        }

        private bool _hasTimeBase;

        // The set value is right for 60 fps; a longer or shorter frame shifts it by the difference.
        private void UpdateHorizon(float dt)
        {
            _frames.Add(dt);
            float target = Settings.predictionSeconds + (_frames.FrameSeconds(FrameCap) - DisplayTimeEstimator.DefaultFrame);
            target = Mathf.Max(0f, target);
            _horizon = float.IsNaN(_horizon) || dt <= 0f && !_frameSeen
                ? target
                : Mathf.MoveTowards(_horizon, target, HorizonSlewPerSecond * Mathf.Min(dt, 0.1f));
            _frameSeen = true;
        }

        private bool _frameSeen;

        private void ApplySettings()
        {
            _posFilter.MinCutoff = Settings.positionMinCutoff;
            _posFilter.Beta = Settings.positionBeta;
            _posFilter.DerivativeCutoff = Settings.derivativeCutoff;
            _rotFilter.MinCutoff = Settings.rotationMinCutoff;
            _rotFilter.Beta = Settings.rotationBeta;
            _rotFilter.DerivativeCutoff = Settings.derivativeCutoff;
        }
    }
}
