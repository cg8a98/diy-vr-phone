using DiyVr.Hands;
using DiyVr.Home;
using DiyVr.Passthrough;
using DiyVr.Stereo;
using DiyVr.Tracking;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;

namespace DiyVr.PcVr
{
    /// <summary>
    /// Runs the PC streaming connection while the mode is on: starts the ALVR client core, follows its events, and sends the head
    /// pose, and shows the picture that comes back (<see cref="PcVrVideo"/>). Everything stops when the mode is turned off, the app pauses or quits. Only the head pose leaves the phone, and only
    /// to the PC the owner approved in the ALVR window; camera, hand and room data are never sent.
    /// </summary>
    [DefaultExecutionOrder(100)] // after the head pose was applied in LateUpdate
    public sealed class PcVrHost : MonoBehaviour
    {
        private const float ViewParamsResendSeconds = 2f;
        // We ask the PC for 60 pictures a second whatever the screen runs at: less heat, less Wi-Fi.
        private const float StreamRefreshRate = 60f;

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
        private PcVrVideo _video;
        private readonly PcVrOverlayView _overlay = new PcVrOverlayView();
        private bool _cameraViewForced;
        private PassthroughController _cameraView;
        private TextMesh _message;
        private readonly PcVrExitPanel _exit = new PcVrExitPanel();
        private float _hintUntil;
        private const float HintSeconds = 5f;

        public bool HasPicture { get { return _video != null && _video.HasPicture; } }
        /// <summary>Codec, size, frame rate, decode time and delay, or why there is no picture. Empty when not streaming.</summary>
        public string VideoLine
        {
            get
            {
                if (_video == null || State != PcVrState.Streaming) return "";
                return _video.Problem.Length > 0 ? _video.Problem : _video.StatsLine;
            }
        }

        public static PcVrHost Instance { get; private set; }

        public PcVrState State { get { return _machine.State; } }
        public string Status
        {
            get
            {
                string line = VideoLine;
                return line.Length > 0 ? _machine.Status + ". " + line : _machine.Status;
            }
        }
        public event System.Action<PcVrState> StateChanged;
        /// <summary>Raised just before PC VR switches the camera view, hand tracking and plane detection off.</summary>
        public static event System.Action EnteringGameMode;
        public static void AnnounceGameMode() { var h = EnteringGameMode; if (h != null) h(); }
        /// <summary>True while PC VR mode is on (searching, connecting or streaming).</summary>
        public bool IsRunning { get { return _machine.IsActive; } }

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
            _video = new PcVrVideo();
            _machine.Changed += s => { var h = StateChanged; if (h != null) h(s); };
            _machine.Changed += ReportBusy;
            _machine.Changed += ReportPicture;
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
            AnnounceGameMode(); // whoever switched those off must put them back first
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
            if (_rig != null) { Vector2Int s = _rig.UnsharpenedEyeSize; w = (uint)Mathf.Max(64, s.x); h = (uint)Mathf.Max(64, s.y); }
            if (AlvrNative.Start(w, h, StreamRefreshRate))
            {
                _haveOrigin = false;
                _nextViewParams = 0f;
                _video.Register();
                return;
            }
            _gameMode.Exit();
            _machine.Stop();
            _machine.Start(false, Time.realtimeSinceStartup);
        }

        public void StopMode()
        {
            _pendingStart = false;
            EndPicture(); // first: the video code calls into the ALVR client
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
                    case AlvrEvent.StreamingStarted:
                        _haveOrigin = false;
                        _nextViewParams = 0f;
                        _video.Begin(evt.viewWidth, evt.viewHeight, evt.foveated != 0, Time.realtimeSinceStartup);
                        _machine.OnStreamingStarted(Time.realtimeSinceStartup);
                        break;
                    case AlvrEvent.StreamingStopped:
                        EndPicture();
                        _machine.OnStreamingStopped(Time.realtimeSinceStartup);
                        break;
                    case AlvrEvent.DecoderConfig:
                        _video.OnDecoderConfig((PcVrCodec)evt.codec, AlvrNative.ReadDecoderConfig());
                        break;
                }
            }
        }

        private void LateUpdate()
        {
            if (!AlvrNative.IsStarted || _head == null) return;
            if (_machine.State != PcVrState.Streaming)
            {
                // Connection lost or not yet there: the normal view, no leftovers of the picture.
                _overlay.Restore();
                RestoreCameraView();
                _exit.Close();
                Say("");
                return;
            }
            bool tracking = _head.IsTracking;
            if (tracking) SendPose();
            ShowPicture(tracking);
        }

        // The head pose the eye cameras use (the rig's), so the picture is rendered for exactly what is later compared with.
        private void SendPose()
        {
            Transform t = _head.transform;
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
            ulong timestamp = (ulong)(Time.realtimeSinceStartupAsDouble * 1e9);
            _video.RecordPose(timestamp, t.rotation);
            AlvrNative.SendTracking(timestamp, _motion, 1);
        }

        private void ShowPicture(bool tracking)
        {
            if (!tracking && !_cameraViewForced)
            {
                if (_cameraView == null) _cameraView = FindFirstObjectByType<PassthroughController>(FindObjectsInactive.Include);
                if (_cameraView != null && !_cameraView.enabled) { _cameraView.enabled = true; _cameraViewForced = true; }
            }
            else if (tracking) RestoreCameraView();

            bool cameraShown = !tracking && _cameraView != null && _cameraView.enabled && _cameraView.IsVisible;
            float frame = Mathf.Clamp(Time.unscaledDeltaTime, 0.005f, 0.05f);
            _video.Tick(_rig, !cameraShown, Time.realtimeSinceStartup, Time.realtimeSinceStartupAsDouble, frame);
            _overlay.Apply(_rig, Time.realtimeSinceStartup);

            if (!tracking) Say("Tracking lost: PC picture paused.\nHold still, then look around slowly.");
            else if (_video.Problem.Length > 0) Say(_video.Problem);
            else if (!_video.HasPicture) Say("Waiting for the picture from the PC...");
            else
            {
                if (_hintUntil == 0f) _hintUntil = Time.realtimeSinceStartup + HintSeconds;
                Say(Time.realtimeSinceStartup < _hintUntil ? "Look down at your feet for 1 second to leave the game" : "");
            }

            if (!tracking) _exit.Close();
            else if (_exit.Tick(_head.transform, Time.unscaledDeltaTime) == PcVrExitChoice.Leave) LeaveToHome();
        }

        private void LeaveToHome()
        {
            StopMode();
            // START on a pad paired with the phone already opens the menu by itself; asking twice would close it again.
            Gamepad pad = Gamepad.current;
            if (!HomeMenu.IsOpen && (pad == null || !pad.startButton.wasPressedThisFrame)) HomeMenu.RequestToggle();
        }

        private void RestoreCameraView()
        {
            if (!_cameraViewForced) return;
            _cameraViewForced = false;
            if (_cameraView != null) _cameraView.enabled = false;
        }

        private void EndPicture()
        {
            if (_video != null) _video.End();
            _exit.Close();
            _hintUntil = 0f;
            _overlay.Restore();
            RestoreCameraView();
            Say("");
        }

        // A short message fixed in front of the eyes (created on first use, hidden when empty).
        private void Say(string text)
        {
            if (_message == null)
            {
                if (text.Length == 0 || _rig == null) return;
                var go = new GameObject("PcVr Message") { layer = PcVrOverlayView.OverlayLayer };
                go.transform.SetParent(_rig.transform, false);
                go.transform.localPosition = new Vector3(0f, -0.1f, 1.5f);
                _message = go.AddComponent<TextMesh>(); // adds its own MeshRenderer
                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                _message.font = font;
                go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                _message.fontSize = 64;
                _message.characterSize = 0.006f;
                _message.anchor = TextAnchor.MiddleCenter;
                _message.alignment = TextAlignment.Center;
                _message.color = new Color(1f, 0.85f, 0.3f);
            }
            if (_message.text == text) return;
            _message.text = text;
            _message.gameObject.SetActive(text.Length > 0);
        }

        /// <summary>The field of view we report to the PC for one eye; the picture is shown with the same one.</summary>
        public static AlvrFovData EyeFov(StereoRig rig, EyeSide side)
        {
            if (rig == null) return new AlvrFovData { Left = -0.8f, Right = 0.8f, Up = 0.8f, Down = -0.8f };
            return PcVrPoseMath.FovFromEye(StereoGeometry.ComputeEye(rig.ActiveProfile.ToParams(), side));
        }

        private void SendViewParams()
        {
            float ipd = 0.0665f;
            if (_rig != null) ipd = _rig.ActiveProfile.ipd;
            for (int i = 0; i < 2; i++)
            {
                EyeSide side = i == 0 ? EyeSide.Left : EyeSide.Right;
                AlvrFovData fov = EyeFov(_rig, side);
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
        private void OnDestroy()
        {
            if (Instance != this) return;
            StopMode();
            DiyVr.Power.BusyRegistry.Set(BusyKey, false);
            Instance = null;
        }

        public const string BusyKey = "pcvr";

        /// <summary>Other features' panels hide while the game's picture is shown.</summary>
        public static void ReportPicture(PcVrState s) { DiyVr.Core.PcPicture.Shown = s == PcVrState.Streaming; }

        /// <summary>While PC mode is on, heat and idle saving must not dim or halve the picture.</summary>
        public static void ReportBusy(PcVrState s)
        {
            DiyVr.Power.BusyRegistry.Set(BusyKey, s != PcVrState.Off && s != PcVrState.Unavailable);
        }
    }
}
