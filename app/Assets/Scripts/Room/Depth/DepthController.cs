using DiyVr.Hands;
using DiyVr.Passthrough;
using DiyVr.Stereo;
using DiyVr.Tracking;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace DiyVr.Room
{
    /// <summary>
    /// Runs the depth warnings (3.6) and camera peek (3.7). About 5 times a second it reads ARCore's environment
    /// depth image on the CPU, shrinks it to a 16 x 9 grid and hands it to <see cref="DepthHazardLogic"/> together with the AR
    /// camera pose, the tracked hands and the room scan. The AROcclusionManager is added to the AR camera in code, asks for the
    /// cheapest depth mode and "no occlusion", so AR Foundation draws nothing with it; our own eye cameras never
    /// see its output. If the phone has no depth support everything turns itself off and Status says so.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DepthController : MonoBehaviour
    {
        public const int GridCols = 16;
        public const int GridRows = 9;
        public const float SampleInterval = 0.2f;
        /// <summary>Wait this long after tracking first works before touching the AR session (adding depth reconfigures it).</summary>
        public const float StartDelay = 2f;
        public const float AutoPeekDistance = 0.5f;
        public const float AutoPeekKeepDistance = 0.6f;
        /// <summary>Peek keeps going this long after the hazard clears.</summary>
        public const float AutoPeekHold = 1f;
        /// <summary>No image with NoOcclusion for this long: ask for normal occlusion mode instead (some builds only make depth then).</summary>
        public const float FallbackAfter = 4f;
        public const float GiveUpAfter = 10f;

        private static readonly int[] HandLandmarks = { 0, 4, 8, 12, 16, 20, 5, 9, 13, 17 };

        private DepthHazardLogic _logic;
        private readonly DepthGridSampler _sampler = new DepthGridSampler();
        private readonly float[] _depthGrid = new float[GridCols * GridRows];
        private readonly float[] _confGrid = new float[GridCols * GridRows];
        private readonly CpuImageDepthSource _depthSource = new CpuImageDepthSource();
        private readonly CpuImageDepthSource _confSource = new CpuImageDepthSource();
        private readonly DepthHandSet _handSet = new DepthHandSet();
        private readonly RoomScanProbe _scan = new RoomScanProbe();
        private readonly PassthroughPeekTarget _peekTarget = new PassthroughPeekTarget();
        private PeekLogic _peek;
        private DepthWarningVisuals _visuals;

        private HeadPoseDriver _driver;
        private PassthroughController _passthrough;
        private HandTrackingService _hands;
        private StereoRig _rig;
        private ARCameraManager _cameraManager;
        private AROcclusionManager _occlusion;

        private float _nextLookup, _lastSampled = -100f;
        private float _trackingSince = -1f;
        private float _occlusionAddedAt = -1f;
        private float _lastImageAt = -1f;
        private bool _fellBack, _gaveUp, _unsupported;
        private int _handsVersion = -1;
        private float _handsSeenAt = -100f;
        private bool _autoLatched;
        private string _status = "";

        /// <summary>Seconds between depth samples while standing still, or 0 = always the normal rate (ticket 7.2).</summary>
        public float StillInterval { get; set; }
        /// <summary>True = no depth samples (idle saving, only once depth has delivered images).</summary>
        public bool Paused { get; set; }

        /// <summary>The slow rate is used only when nothing at all is near: any candidate or warning restores the normal rate.</summary>
        public static float Interval(float stillInterval, bool warning, int candidateCells)
        {
            return stillInterval > SampleInterval && !warning && candidateCells == 0 ? stillInterval : SampleInterval;
        }

        public DepthHazardLogic Logic { get { return _logic; } }
        public PeekLogic Peek { get { return _peek; } }

        private void OnEnable()
        {
            _logic = new DepthHazardLogic(GridCols, GridRows);
            _peek = new PeekLogic(_peekTarget);
            CameraPeek.Logic = _peek;
            _visuals = new DepthWarningVisuals();
            SetStatus("Depth warnings: starting");
        }

        private void OnDisable()
        {
            if (CameraPeek.Logic == _peek) CameraPeek.Logic = null;
            if (_peek != null && _peek.IsPeeking) _peek.Toggle(Time.unscaledTimeAsDouble);
            DepthWarnings.Publish(false, Vector3.zero, 0f);
            if (_visuals != null) _visuals.Destroy();
            _visuals = null;
            if (_occlusion != null) Destroy(_occlusion);
            _occlusion = null;
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            Lookup(now);
            _peek.Tick(Time.unscaledTimeAsDouble);
            NoteHands(now);

            if (!DepthWarnings.IsOn)
            {
                if (_occlusion != null && _occlusion.enabled) _occlusion.enabled = false;
                _logic.Reset();
                _trackingSince = -1f;
                SetStatus("Depth warnings: off");
                Publish();
                return;
            }
            if (_unsupported || _gaveUp) { Publish(); return; }

            if (_driver == null || _driver.ArCamera == null || !_driver.IsTracking)
            {
                _trackingSince = -1f;
                if (_logic.Active) _logic.Reset();
                SetStatus("Depth warnings: waiting for tracking");
                Publish();
                return;
            }
            if (_trackingSince < 0f) _trackingSince = now;
            if (now - _trackingSince < StartDelay)
            {
                SetStatus("Depth warnings: waiting for tracking");
                Publish();
                return;
            }

            EnsureOcclusion(now);
            if (Paused && _lastImageAt >= 0f)
            {
                _logic.Reset();
                _lastSampled = -100f; // sample at once on waking
            }
            else if (_occlusion != null && now >= _lastSampled + Interval(StillInterval, _logic.Active, _logic.LastCandidateCells))
            {
                // Worked out from the last sample each time, so moving again takes effect at once.
                _lastSampled = now;
                SampleDepth(now);
            }
            Publish();
        }

        private void LateUpdate()
        {
            if (_visuals == null) return;
            if (!_visuals.Built && !_visuals.Build()) return;
            Transform head = _rig != null ? _rig.transform : null;
            bool show = DepthWarnings.IsOn && _logic.Active;
            _visuals.Update(show, _logic.Direction, _logic.Distance, head, Time.unscaledDeltaTime, Time.unscaledTime);
        }

        private void Lookup(float now)
        {
            if (now < _nextLookup) return;
            if (_driver != null && _passthrough != null && _rig != null && _hands != null) { _nextLookup = now + 2f; return; }
            _nextLookup = now + 0.5f;
            if (_driver == null) _driver = FindFirstObjectByType<HeadPoseDriver>();
            if (_rig == null) _rig = FindFirstObjectByType<StereoRig>();
            if (_hands == null) _hands = FindFirstObjectByType<HandTrackingService>();
            if (_passthrough == null)
            {
                _passthrough = FindFirstObjectByType<PassthroughController>();
                _peekTarget.Controller = _passthrough;
            }
            if (_cameraManager == null && _driver != null && _driver.ArCamera != null)
                _cameraManager = _driver.ArCamera.GetComponent<ARCameraManager>();
        }

        private void EnsureOcclusion(float now)
        {
            if (_occlusion == null)
            {
                GameObject cam = _driver.ArCamera.gameObject;
                _occlusion = cam.GetComponent<AROcclusionManager>();
                if (_occlusion == null) _occlusion = cam.AddComponent<AROcclusionManager>();
                // Cheapest depth, no human segmentation, and no occlusion: the AR camera draws nothing and our own
                // rendering must never be altered by AR Foundation.
                _occlusion.requestedEnvironmentDepthMode = EnvironmentDepthMode.Fastest;
                _occlusion.requestedHumanStencilMode = HumanSegmentationStencilMode.Disabled;
                _occlusion.requestedHumanDepthMode = HumanSegmentationDepthMode.Disabled;
                _occlusion.requestedOcclusionPreferenceMode = OcclusionPreferenceMode.NoOcclusion;
                _occlusionAddedAt = now;
                _lastImageAt = -1f;
                SetStatus("Depth warnings: starting depth");
            }
            else if (!_occlusion.enabled)
            {
                _occlusion.enabled = true;
                _occlusionAddedAt = now;
                _lastImageAt = -1f;
            }

            if (_lastImageAt >= 0f) return;
            float waited = now - _occlusionAddedAt;
            if (_occlusion.subsystem == null && waited > 3f)
            {
                Unsupported("Depth warnings: depth not supported on this phone");
            }
            else if (!_fellBack)
            {
                if (waited > FallbackAfter)
                {
                    _fellBack = true;
                    _occlusion.requestedOcclusionPreferenceMode = OcclusionPreferenceMode.PreferEnvironmentOcclusion;
                }
            }
            else if (waited > FallbackAfter + 3f && _occlusion.currentEnvironmentDepthMode == EnvironmentDepthMode.Disabled)
            {
                // Both preference modes tried and the subsystem still runs no depth: the phone does not support it.
                Unsupported("Depth warnings: depth not supported on this phone");
            }
            else if (waited > FallbackAfter + GiveUpAfter)
            {
                _gaveUp = true;
                SetStatus("Depth warnings: no depth images from ARCore");
            }
        }

        private void Unsupported(string status)
        {
            _unsupported = true;
            SetStatus(status);
            if (_occlusion != null) _occlusion.enabled = false;
        }

        private void SampleDepth(float now)
        {
            XRCpuImage depthImage;
            if (!_occlusion.TryAcquireEnvironmentDepthCpuImage(out depthImage)) return;
            bool haveConf = false, useConf = false;
            XRCpuImage confImage = default(XRCpuImage);
            DepthCameraModel model;
            try
            {
                if (depthImage.planeCount < 1) return;
                XRCpuImage.Plane plane = depthImage.GetPlane(0);
                if (!_depthSource.Set(plane.data, plane.rowStride, plane.pixelStride, depthImage.width, depthImage.height, depthImage.format)) return;

                if (_occlusion.TryAcquireEnvironmentDepthConfidenceCpuImage(out confImage))
                {
                    if (confImage.planeCount > 0 && confImage.format == XRCpuImage.Format.OneComponent8)
                    {
                        XRCpuImage.Plane cp = confImage.GetPlane(0);
                        haveConf = _confSource.Set(cp.data, cp.rowStride, cp.pixelStride, confImage.width, confImage.height, confImage.format);
                    }
                }
                model = CameraModel(depthImage.width, depthImage.height);
                useConf = haveConf && confImage.width == depthImage.width && confImage.height == depthImage.height;
                _depthSource.Confidence = useConf ? _confSource : null;
                _sampler.Fill(_depthSource, GridCols, GridRows, _depthGrid, _confGrid);
                _depthSource.Clear();
                _confSource.Clear();
            }
            finally
            {
                depthImage.Dispose();
                if (confImage.valid) confImage.Dispose();
            }

            _lastImageAt = now;
            Transform cam = _driver.ArCamera.transform; // pose of the AR camera, not the predicted head
            _scan.Refresh();
            FillHands(now);
            _logic.Process(_depthGrid, useConf ? _confGrid : null, model, cam.position, cam.rotation, _scan, _handSet);
            DepthTap.Publish(_depthGrid, useConf ? _confGrid : null, model, cam.position, cam.rotation);
            SetStatus(_scan.HasScan ? "Depth warnings: on" : "Depth warnings: on (no room scan, close range only)");
            AutoPeek();
        }

        private DepthCameraModel CameraModel(int depthW, int depthH)
        {
            XRCameraIntrinsics k;
            if (_cameraManager != null && _cameraManager.TryGetIntrinsics(out k)
                && k.resolution.x > 0 && k.resolution.y > 0 && k.focalLength.x > 0f && k.focalLength.y > 0f)
                return DepthCameraCrop.ForDepthImage(new DepthCameraModel(k.focalLength.x, k.focalLength.y, k.principalPoint.x, k.principalPoint.y, k.resolution.x, k.resolution.y), depthW, depthH);
            float f = depthW * 0.5f / Mathf.Tan(35f * Mathf.Deg2Rad);
            return new DepthCameraModel(f, f, depthW * 0.5f, depthH * 0.5f, depthW, depthH);
        }

        // Tracked hands, as a few world points each, from the newest hand result (only if it is fresh).
        private void NoteHands(float now)
        {
            if (_hands == null) return;
            int v = _hands.ResultVersion;
            if (v != _handsVersion) { _handsVersion = v; _handsSeenAt = now; }
        }

        private void FillHands(float now)
        {
            _handSet.Clear();
            if (_hands == null || now - _handsSeenAt > 0.5f) return;
            var list = _hands.LatestHands;
            HandFrameInfo frame = _hands.LatestFrame;
            if (list == null || !frame.Intrinsics.IsValid) return;
            HandIntrinsics k = frame.Intrinsics;
            for (int h = 0; h < list.Count; h++)
            {
                HandPose pose = list[h];
                if (pose == null || pose.Landmarks == null || pose.Landmarks.Length < HandPose.LandmarkCount) continue;
                float depth = HandProjection.EstimateDepth(pose.Landmarks, k);
                for (int i = 0; i < HandLandmarks.Length; i++)
                {
                    Vector3 lm = pose.Landmarks[HandLandmarks[i]];
                    Vector3 world = frame.ToWorld(HandProjection.Direction(lm.x * k.Width, lm.y * k.Height, k) * depth);
                    _handSet.AddPoint(world);
                    if (HandLandmarks[i] == HandProjection.Wrist) _handSet.AddWrist(world);
                }
            }
        }

        private void AutoPeek()
        {
            bool near = DepthWarnings.IsOn && _logic.Active && !_logic.Remembered && _logic.Distance < (_peek.IsPeeking ? AutoPeekKeepDistance : AutoPeekDistance);
            if (_peek.ConsumeUserCancelled()) _autoLatched = true;
            if (!near) _autoLatched = false;
            if (near && DepthWarnings.AutoPeek && !_autoLatched) _peek.Peek(AutoPeekHold, Time.unscaledTimeAsDouble);
        }

        private void Publish()
        {
            if (DepthWarnings.IsOn && _logic.Active) DepthWarnings.Publish(true, _logic.Direction, _logic.Distance);
            else DepthWarnings.Publish(false, Vector3.zero, 0f);
        }

        private void SetStatus(string s)
        {
            if (s == _status) return;
            _status = s;
            DepthWarnings.SetStatus(s);
        }

        // ---- adapters ----

        private sealed class PassthroughPeekTarget : IPeekTarget
        {
            public PassthroughController Controller;
            public bool ManualOn { get { return Controller != null && Controller.Mode == PassthroughMode.ManualOn; } }
            public void SetManual(bool on) { if (Controller != null) Controller.SetManual(on); }
        }

        private sealed class RoomScanProbe : IScanProbe
        {
            private bool _hasScan, _hasFloor;
            private float _floor;
            public bool HasScan { get { return _hasScan; } }
            public bool HasFloor { get { return _hasFloor; } }
            public float FloorY { get { return _floor; } }

            public void Refresh()
            {
                _hasScan = RoomBoundary.CollidersReady;
                _hasFloor = RoomBoundary.IsReady;
                _floor = RoomBoundary.FloorY;
            }

            public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out float distance)
            {
                RaycastHit hit;
                if (RoomBoundary.Raycast(new Ray(origin, direction), out hit, maxDistance)) { distance = hit.distance; return true; }
                distance = 0f;
                return false;
            }
        }

        /// <summary>A CPU depth or confidence image as an <see cref="IDepthSource"/>. Valid only while the XRCpuImage lives.</summary>
        private sealed class CpuImageDepthSource : IDepthSource
        {
            private NativeArray<byte> _data;
            private int _rowStride, _pixelStride, _w, _h;
            private XRCpuImage.Format _format;
            private bool _ok;

            public CpuImageDepthSource Confidence;

            public int Width { get { return _w; } }
            public int Height { get { return _h; } }
            public bool HasConfidence { get { return Confidence != null && Confidence._ok; } }

            public bool Set(NativeArray<byte> data, int rowStride, int pixelStride, int w, int h, XRCpuImage.Format format)
            {
                _data = data; _rowStride = rowStride; _pixelStride = pixelStride; _w = w; _h = h; _format = format;
                _ok = data.IsCreated && w > 0 && h > 0
                    && (format == XRCpuImage.Format.DepthUint16 || format == XRCpuImage.Format.DepthFloat32 || format == XRCpuImage.Format.OneComponent8);
                return _ok;
            }

            public void Clear() { _ok = false; _data = default(NativeArray<byte>); }

            public float GetMetres(int x, int y)
            {
                if (!_ok) return 0f;
                int i = y * _rowStride + x * _pixelStride;
                if (_format == XRCpuImage.Format.DepthUint16)
                {
                    int mm = _data[i] | (_data[i + 1] << 8);
                    return mm > 0 && mm < 8000 ? mm * 0.001f : 0f;
                }
                if (_format == XRCpuImage.Format.DepthFloat32)
                {
                    int bits = _data[i] | (_data[i + 1] << 8) | (_data[i + 2] << 16) | (_data[i + 3] << 24);
                    float m = System.BitConverter.Int32BitsToSingle(bits);
                    return m > 0f && m < 8f ? m : 0f;
                }
                return 0f;
            }

            public float GetConfidence(int x, int y)
            {
                if (Confidence == null || !Confidence._ok) return 1f;
                return Confidence._data[y * Confidence._rowStride + x * Confidence._pixelStride] / 255f;
            }
        }
    }
}
