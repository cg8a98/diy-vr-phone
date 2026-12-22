using DiyVr.Hands;
using DiyVr.Home;
using DiyVr.Passthrough;
using DiyVr.Stereo;
using DiyVr.Tracking;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace DiyVr.PcVr
{
    /// <summary>
    /// Runs the PC streaming connection while the mode is on: starts the ALVR client core, follows its events, and sends the head
    /// pose. Everything stops when the mode is turned off, the app pauses or quits. Only the head pose leaves the phone, and only
    /// to the PC the owner approved in the ALVR window; camera, hand and room data are never sent.
    /// </summary>
    public sealed class PcVrHost : MonoBehaviour
    {
        private const float ViewParamsResendSeconds = 2f;

        private readonly PcVrStateMachine _machine = new PcVrStateMachine();
        private readonly AlvrViewParams[] _view = new AlvrViewParams[2];
        private readonly AlvrDeviceMotion[] _motion = new AlvrDeviceMotion[1];
        private PcVrGameMode _gameMode;
        private StereoRig _rig;
        private HeadPoseDriver _head;
        private PcVrPoseMath.Origin _origin;
        private bool _haveOrigin;
        private bool _pendingStart;
        private float _nextViewParams;

        public static PcVrHost Instance { get; private set; }

        public PcVrState State { get { return _machine.State; } }
        public string Status { get { return _machine.Status; } }
        public event System.Action<PcVrState> StateChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (!Application.isPlaying) return;
            Ensure();
            RegisterTile();
        }

        /// <summary>Home menu tile (Apps group). Safe to call twice.</summary>
        public static void RegisterTile()
        {
            HomeMenu.Register("apps.pcvr", "PC games (trial)", HomeMenu.GroupApps, 80,
                () => PcVrMode.ShortStatus, () => PcVrMode.Toggle());
        }

        /// <summary>The host exists from app start but does nothing until <see cref="StartMode"/>: the mode is off by default.</summary>
        public static PcVrHost Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("PC VR");
            DontDestroyOnLoad(go);
            return go.AddComponent<PcVrHost>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            _machine.Changed += s => { var h = StateChanged; if (h != null) h(s); };
            _gameMode = new PcVrGameMode(new IGameModeSwitch[]
            {
                new BehaviourSwitch<PassthroughController>("camera view", () => FindFirstObjectByType<PassthroughController>()),
                new BehaviourSwitch<HandTrackingService>("hand tracking", () => FindFirstObjectByType<HandTrackingService>()),
                new BehaviourSwitch<ARPlaneManager>("plane detection", () => FindFirstObjectByType<ARPlaneManager>())
            });
        }

        public void StartMode()
        {
            if (_machine.IsActive) return;
            bool available = AlvrNative.Probe();
            _machine.Start(available, Time.realtimeSinceStartup);
            if (!available) return;

            _rig = FindFirstObjectByType<StereoRig>();
            _head = FindFirstObjectByType<HeadPoseDriver>();
            _gameMode.Enter();
            _pendingStart = true;
            TryNativeStart();
        }

        // A stop that is still finishing on its worker thread must end before the next start (no double initialise).
        private void TryNativeStart()
        {
            if (AlvrNative.IsBusy) return;
            _pendingStart = false;
            uint w = 1280, h = 1440;
            if (_rig != null) { Vector2Int s = _rig.EyeTextureSize; w = (uint)Mathf.Max(64, s.x); h = (uint)Mathf.Max(64, s.y); }
            float hz = (float)Screen.currentResolution.refreshRateRatio.value;
            if (AlvrNative.Start(w, h, hz > 1f ? hz : 60f))
            {
                _haveOrigin = false;
                _nextViewParams = 0f;
                return;
            }
            _gameMode.Exit();
            _machine.Stop();
            _machine.Start(false, Time.realtimeSinceStartup);
        }

        public void StopMode()
        {
            _pendingStart = false;
            AlvrNative.Stop();
            _gameMode.Exit();
            _machine.Stop();
        }

        private void Update()
        {
            if (_pendingStart && _machine.IsActive) { TryNativeStart(); return; }
            if (!AlvrNative.IsStarted) return;
            _machine.Tick(Time.realtimeSinceStartup);
            int guard = 32;
            AlvrEvent evt;
            while (guard-- > 0 && AlvrNative.PollEvent(out evt))
            {
                switch (evt.tag)
                {
                    case AlvrEvent.HudMessageUpdated: _machine.OnHud(AlvrNative.ReadHud(), Time.realtimeSinceStartup); break;
                    case AlvrEvent.StreamingStarted: _haveOrigin = false; _nextViewParams = 0f; _machine.OnStreamingStarted(Time.realtimeSinceStartup); break;
                    case AlvrEvent.StreamingStopped: _machine.OnStreamingStopped(Time.realtimeSinceStartup); break;
                }
            }
        }

        private void LateUpdate()
        {
            if (!AlvrNative.IsStarted || _machine.State != PcVrState.Streaming || _head == null || !_head.IsTracking) return;
            Transform t = _head.ArCamera.transform;
            if (!_haveOrigin)
            {
                _origin = PcVrPoseMath.Origin.FromHead(t.position, t.rotation, PcVrPoseMath.DefaultEyeHeightMetres);
                _haveOrigin = true;
            }
            if (Time.realtimeSinceStartup >= _nextViewParams)
            {
                SendViewParams();
                _nextViewParams = Time.realtimeSinceStartup + ViewParamsResendSeconds;
            }
            AlvrPoseData p = PcVrPoseMath.HeadToAlvr(t.position, t.rotation, _origin);
            _motion[0].deviceId = AlvrNative.HeadId;
            _motion[0].pose = ToNative(p);
            AlvrNative.SendTracking((ulong)(Time.realtimeSinceStartupAsDouble * 1e9), _motion, 1);
        }

        private void SendViewParams()
        {
            float ipd = 0.0665f;
            if (_rig != null) ipd = _rig.ActiveProfile.ipd;
            for (int i = 0; i < 2; i++)
            {
                EyeSide side = i == 0 ? EyeSide.Left : EyeSide.Right;
                AlvrFovData fov = new AlvrFovData { Left = -0.8f, Right = 0.8f, Up = 0.8f, Down = -0.8f };
                if (_rig != null)
                    fov = PcVrPoseMath.FovFromEye(StereoGeometry.ComputeEye(_rig.ActiveProfile.ToParams(), side));
                _view[i].pose = ToNative(PcVrPoseMath.EyeOffset(side, ipd));
                _view[i].fov = new AlvrFov { left = fov.Left, right = fov.Right, up = fov.Up, down = fov.Down };
            }
            AlvrNative.SendViewParams(_view);
        }

        private static AlvrPose ToNative(AlvrPoseData p)
        {
            return new AlvrPose
            {
                orientation = new AlvrQuat { x = p.Rotation.x, y = p.Rotation.y, z = p.Rotation.z, w = p.Rotation.w },
                px = p.Position.x, py = p.Position.y, pz = p.Position.z
            };
        }

        private void OnApplicationPause(bool paused) { if (paused) StopMode(); }
        private void OnApplicationQuit() { StopMode(); }
        private void OnDestroy() { if (Instance == this) { StopMode(); Instance = null; } }
    }
}
