using System.Collections.Generic;
using DiyVr.AppWindows;
using DiyVr.Core;
using DiyVr.Hands;
using DiyVr.Home;
using DiyVr.Interaction;
using DiyVr.Movies;
using DiyVr.Passthrough;
using DiyVr.PcVr;
using DiyVr.Power;
using DiyVr.Stereo;
using DiyVr.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;

namespace DiyVr.BigScreen
{
    /// <summary>
    /// Ticket 6.1: the owner's own streaming app on one big screen in a dark room. Two ways to hold the controller:
    /// "pointer" (gaze + A taps, right stick scrolls, B is Back, START opens the home menu) and "game" (everything goes to
    /// the virtual controller; START held 2 s comes back). Looking down for a second offers to leave in both.
    /// </summary>
    public sealed class BigScreenController : MonoBehaviour
    {
        /// <summary>Holds the controller for the game: nothing else reacts, START does not open the menu.</summary>
        private sealed class GameOwner { }
        /// <summary>Holds A, B and the sticks while the screen is looked at; START still opens the menu.</summary>
        private sealed class PointerOwner : IKeepsHomeMenuReachable { }

        private const string BusyKey = "bigscreen";
        private const float PollSeconds = 0.1f, GateSeconds = 1f, ProbeSeconds = 2.5f, HeartbeatSeconds = 0.5f;
        public const string VirtualPadName = "DiyVR virtual";

        private readonly BigScreenMachine _machine = new BigScreenMachine();
        private readonly StartHold _start = new StartHold();
        private readonly AutoHide _hide = new AutoHide();
        private readonly ScrollGesture _scroll = new ScrollGesture();
        private readonly GameOwner _game = new GameOwner();
        private readonly PointerOwner _pointer = new PointerOwner();
        private readonly PcVrExitPanel _exit = new PcVrExitPanel();
        private readonly DarkRoomApplier _dark = new DarkRoomApplier();
        private PcVrGameMode _quiet;
        private IBigScreenBackend _backend;
        private string _package;

        private GameObject _root;
        private Mesh _mesh;
        private MeshCollider _collider;
        private Gazeable _gazeable;
        private Material _material;
        private UiPanel _status, _settings, _picker;
        private UiLabel _statusLabel;
        private UiList _list;
        private List<AppEntry> _apps = new List<AppEntry>();
        private IWindowPicture _picture;

        private Transform _head;
        private GazePointer _gaze;
        private float _angle, _distance, _lift, _curve;
        private float _nextPoll, _nextGate, _nextProbe, _nextSend, _px, _py;
        private bool _touching, _waitForRest, _asked;
        private PadState _sent;
        private string _shownMessage;

        private int _session;

        /// <summary>Stops PC VR and the film before the big screen takes over. Replaced by tests.</summary>
        public System.Action StopPcVr = () =>
        {
            var pcvr = PcVrHost.Instance;
            if (pcvr != null && pcvr.IsRunning) pcvr.StopMode();
        };
        public System.Action StopFilm = () =>
        {
            if (Cinema.State != CinemaState.Idle || Cinema.SessionActive) Cinema.Stop();
        };

        /// <summary>Test hook: the camera view, hand tracking and plane detection switches.</summary>
        public void UseSwitches(IEnumerable<IGameModeSwitch> switches) { _quiet = new PcVrGameMode(switches); }

        public bool IsOn { get { return _root != null; } }
        public BigScreenMachine Machine { get { return _machine; } }
        public UiPanel Picker { get { return _picker; } }

        public static BigScreenController Create(IBigScreenBackend backend)
        {
            var go = new GameObject("BigScreen");
            var c = go.AddComponent<BigScreenController>();
            c._backend = backend;
            UiInput.EnsureExists();
            // Both take their own snapshot of the camera view and friends, so the big screen must be gone before they do.
            PcVrHost.EnteringGameMode += c.MakeWay;
            Cinema.Starting += c.MakeWay;
            return c;
        }

        private void MakeWay()
        {
            if (this == null) return; // destroyed
            CloseAll();
        }

        // ---- opening and closing ----------------------------------------------------------------------------------
        public void Open()
        {
            StopPcVr();
            _apps = StreamApps.Order(AppList.Parse(_backend.ListApps()));
            string saved = PlayerPrefs.GetString(BigScreen.AppKey, string.Empty);
            if (InputRules.IsPackageName(saved) && (_apps.Count == 0 || _apps.Exists(a => a.Package == saved))) Begin(saved);
            else ShowPicker(saved.Length > 0 ? "The app you chose is no longer installed" : "Choose your streaming app");
        }

        public void ShowPicker(string title)
        {
            EndSession();
            if (_picker != null) Kill(_picker.gameObject);
            _picker = UiPanel.Create("Big screen apps", 0.9f);
            _picker.transform.SetParent(transform, false);
            _picker.AddTitle(title);
            _list = _picker.AddList(6, (i, row) => row.SetContent(_apps[i].Label, StreamApps.LooksLikeStreaming(_apps[i]) ? "streaming" : "", false, true), Choose);
            _picker.AddButton("Cancel", () => CloseAll());
            _picker.Finish();
            _list.SetCount(_apps.Count);
            FindHead();
            _picker.PlaceInFront(HeadPosition, HeadForward, 1.7f);
            _picker.Show();
        }

        private void Choose(int index)
        {
            if (index < 0 || index >= _apps.Count) return;
            string package = _apps[index].Package;
            PlayerPrefs.SetString(BigScreen.AppKey, package);
            HidePicker();
            Begin(package);
        }

        private void Begin(string package)
        {
            EndSession();
            HidePicker();
            _package = package;
            _angle = BigScreenGeometry.ClampAngle(PlayerPrefs.GetFloat("bigscreen.angle", BigScreenGeometry.DefaultAngle));
            _distance = BigScreenGeometry.ClampDistance(PlayerPrefs.GetFloat("bigscreen.distance", BigScreenGeometry.DefaultDistance));
            _lift = BigScreenGeometry.ClampLift(PlayerPrefs.GetFloat("bigscreen.lift", 0f));
            _curve = PlayerPrefs.GetInt("bigscreen.curve", 0) == 1 ? BigScreenGeometry.GentleCurve : 0f;
            FindHead();
            BuildScene();
            Recentre();

            _backend.SetSession(++_session);
            _machine.Open();
            _asked = false;
            _nextGate = 0f;
            _shownMessage = null;
            StopFilm(); // before the room is darkened, or two snapshots undo each other
            _dark.Enter();
            Quiet().Enter();
            PcPicture.Shown = true; // app windows, keyboard and film panels pause, as during a PC game
            BusyRegistry.Set(BusyKey, true);
        }

        private PcVrGameMode Quiet()
        {
            if (_quiet == null)
                _quiet = new PcVrGameMode(new IGameModeSwitch[]
                {
                    new BehaviourSwitch<PassthroughController>("camera view", () => FindFirstObjectByType<PassthroughController>()),
                    new BehaviourSwitch<HandTrackingService>("hand tracking", () => FindFirstObjectByType<HandTrackingService>()),
                    new BehaviourSwitch<ARPlaneManager>("plane detection", () => FindFirstObjectByType<ARPlaneManager>())
                });
            return _quiet;
        }

        public void CloseAll()
        {
            EndSession();
            HidePicker();
        }

        private void HidePicker()
        {
            if (_picker == null) return;
            Kill(_picker.gameObject);
            _picker = null;
        }

        private void EndSession()
        {
            if (_root == null) return;
            LeaveGame(string.Empty);
            EndTouch();
            _machine.Close();
            _backend.Close(); // gamepad, screen and the app on it
            if (_picture != null) { _picture.Release(); _picture = null; }
            _exit.Close();
            ControllerModal.Release(_game);
            ControllerModal.Release(_pointer);
            _waitForRest = false;
            _start.Reset();
            Kill(_root);
            Kill(_mesh);
            Kill(_material);
            _root = null;
            Quiet().Exit();
            _dark.Exit();
            PcPicture.Shown = false;
            BusyRegistry.Set(BusyKey, false);
        }

        // ---- the scene ---------------------------------------------------------------------------------------------
        private void BuildScene()
        {
            _root = new GameObject("Big screen");
            _root.transform.SetParent(transform, false);
            var screen = new GameObject("Picture");
            screen.transform.SetParent(_root.transform, false);
            screen.AddComponent<MeshFilter>().sharedMesh = _mesh = new Mesh { name = "Big screen" };
            _material = new Material(Shader.Find("DiyVr/StereoUnlit")) { color = Color.black };
            screen.AddComponent<MeshRenderer>().sharedMaterial = _material;
            _collider = screen.AddComponent<MeshCollider>();
            _gazeable = screen.AddComponent<Gazeable>();
            _gazeable.highlight = false;

            _status = UiPanel.Create("Big screen status", 1.6f);
            _status.transform.SetParent(_root.transform, false);
            _statusLabel = _status.AddLabel(" ");
            _status.Finish();

            _settings = UiPanel.Create("Big screen settings", 0.9f);
            _settings.transform.SetParent(_root.transform, false);
            _settings.AddButton("Play with controller (START 2 s returns)", GiveToGame);
            _settings.AddButton("Smaller", () => Adjust(-5f, 0f, 0f), 2, 0);
            _settings.AddButton("Bigger", () => Adjust(5f, 0f, 0f), 2, 1);
            _settings.AddButton("Nearer", () => Adjust(0f, -0.25f, 0f), 2, 0);
            _settings.AddButton("Farther", () => Adjust(0f, 0.25f, 0f), 2, 1);
            _settings.AddButton("Lower", () => Adjust(0f, 0f, -0.1f), 2, 0);
            _settings.AddButton("Higher", () => Adjust(0f, 0f, 0.1f), 2, 1);
            _settings.AddButton("Flat / curved", ToggleCurve, 2, 0);
            _settings.AddButton("Recentre", Recentre, 2, 1);
            _settings.AddButton("Restart", () => Begin(_package), 3, 0);
            _settings.AddButton("Change app", () => ShowPicker("Choose your streaming app"), 3, 1);
            _settings.AddButton("Close", () => CloseAll(), 3, 2);
            _settings.Finish();
            _hide.Show(Time.unscaledTime);
        }

        private void Adjust(float angle, float distance, float lift)
        {
            _angle = BigScreenGeometry.ClampAngle(_angle + angle);
            _distance = BigScreenGeometry.ClampDistance(_distance + distance);
            _lift = BigScreenGeometry.ClampLift(_lift + lift);
            PlayerPrefs.SetFloat("bigscreen.angle", _angle);
            PlayerPrefs.SetFloat("bigscreen.distance", _distance);
            PlayerPrefs.SetFloat("bigscreen.lift", _lift);
            Shape();
        }

        private void ToggleCurve()
        {
            _curve = _curve > 0f ? 0f : BigScreenGeometry.GentleCurve;
            PlayerPrefs.SetInt("bigscreen.curve", _curve > 0f ? 1 : 0);
            Shape();
        }

        /// <summary>Puts the screen straight ahead of where the head looks now (level).</summary>
        public void Recentre()
        {
            if (_root == null) return;
            _root.transform.SetPositionAndRotation(HeadPosition, Quaternion.LookRotation(UiPlacement.FlatForward(HeadForward), Vector3.up));
            Shape();
        }

        private void Shape()
        {
            float width = BigScreenGeometry.Width(_angle, _distance), height = BigScreenGeometry.Height(width);
            Vector3[] vertices;
            Vector2[] uvs;
            int[] triangles;
            ScreenGeometry.Build(width, height, _distance, _curve, out vertices, out uvs, out triangles);
            _mesh.Clear();
            _mesh.vertices = vertices;
            _mesh.uv = uvs;
            _mesh.triangles = triangles;
            _mesh.RecalculateBounds();
            _collider.sharedMesh = null;
            _collider.sharedMesh = _mesh;
            _collider.transform.localPosition = new Vector3(0f, _lift, 0f);
            float below = _lift - height * 0.5f;
            Place(_status.transform, new Vector3(0f, below - 0.12f, _distance - 0.05f));
            float near = _distance * 0.75f;
            Place(_settings.transform, new Vector3(0f, (below - 0.45f) * 0.75f, near));
        }

        private static void Place(Transform panel, Vector3 local)
        {
            panel.localPosition = local;
            panel.localRotation = Quaternion.LookRotation(local.normalized, Vector3.up);
        }

        // ---- controller ownership ------------------------------------------------------------------------------------
        public void GiveToGame()
        {
            if (!_machine.GiveToGame()) return;
            EndTouch();
            ControllerModal.Release(_pointer);
            ControllerModal.Take(_game);
            _waitForRest = false;
            _start.Reset();
            _sent = new PadState();
            _waitForPress = true; // the A that chose the button must not reach the game
            _backend.PadOpen();
            _settings.Hide();
            SetPointerVisible(false);
        }

        private bool _waitForPress;

        private void LeaveGame(string why)
        {
            if (_waitForRest || !ControllerModal.IsOwnedBy(_game)) return;
            _machine.TakeBack(why);
            _backend.PadClose();
            _waitForRest = true; // keep the controller until every button is up, so the release does nothing else
            SetPointerVisible(true);
            _hide.Show(Time.unscaledTime);
        }

        private void SetPointerVisible(bool visible)
        {
            if (_gaze != null) _gaze.enabled = visible;
        }

        /// <summary>The real controller, never our own virtual one.</summary>
        private static Gamepad RealPad()
        {
            Gamepad best = null;
            var all = Gamepad.all;
            for (int i = 0; i < all.Count; i++)
            {
                string product = all[i].description.product;
                if (product != null && product.StartsWith(VirtualPadName)) continue;
                if (best == null || all[i].lastUpdateTime > best.lastUpdateTime) best = all[i];
            }
            return best;
        }

        private static PadState Read(Gamepad pad)
        {
            var s = new PadState();
            if (pad == null) return s;
            if (pad.buttonSouth.isPressed) s.Buttons |= PadState.A;
            if (pad.buttonEast.isPressed) s.Buttons |= PadState.B;
            if (pad.buttonWest.isPressed) s.Buttons |= PadState.X;
            if (pad.buttonNorth.isPressed) s.Buttons |= PadState.Y;
            if (pad.leftShoulder.isPressed) s.Buttons |= PadState.LeftShoulder;
            if (pad.rightShoulder.isPressed) s.Buttons |= PadState.RightShoulder;
            if (pad.selectButton.isPressed) s.Buttons |= PadState.Select;
            if (pad.leftStickButton.isPressed) s.Buttons |= PadState.LeftStick;
            if (pad.rightStickButton.isPressed) s.Buttons |= PadState.RightStick;
            s.Hat = PadState.HatValue(pad.dpad.up.isPressed, pad.dpad.down.isPressed, pad.dpad.left.isPressed, pad.dpad.right.isPressed);
            // Unprocessed: the streaming app and the PC apply their own dead zones.
            s.SetSticks(pad.leftStick.ReadUnprocessedValue(), pad.rightStick.ReadUnprocessedValue());
            s.SetTriggers(pad.leftTrigger.ReadUnprocessedValue(), pad.rightTrigger.ReadUnprocessedValue());
            return s;
        }

        // ---- every frame -------------------------------------------------------------------------------------------
        private void Update() { RunUpdate(Time.unscaledTime, Time.unscaledDeltaTime); }

        /// <summary>One frame. Public so an EditMode test can drive it.</summary>
        public void RunUpdate(float now, float dt)
        {
            if (_root == null) return;
            _dark.Refresh();
            if (now >= _nextGate) { _nextGate = now + GateSeconds; CheckGate(); }
            if (now >= _nextPoll) { _nextPoll = now + PollSeconds; Poll(now); }
            _machine.Tick(now);
            if (_picture != null)
            {
                _picture.Update();
                _machine.Frames(_picture.Frames, now);
                Texture texture = _machine.State == BigScreenState.Live ? _picture.Picture : null;
                if (_material.mainTexture != texture)
                {
                    _material.mainTexture = texture;
                    _material.color = texture != null ? Color.white : Color.black;
                }
            }
            if (!ControllerModal.IsOwnedBy(_game)) Pointer(now, dt);
            else Game(now, dt);
            ShowStatus();
        }

        private void CheckGate()
        {
            string gate = AppWindows.AppWindows.Readiness;
            if (_machine.State == BigScreenState.Waiting)
            {
                _machine.Gate(gate);
                if (gate == "needs permission" && !_asked) { _asked = true; _backend.RequestPermission(); }
                if (gate != "ready") return;
                _backend.BindService();
                _picture = _backend.CreatePicture();
                if (_picture == null) { _machine.Fail("The big screen only works on the phone."); return; }
                _machine.Opening();
                _openSent = false;
            }
            else if (gate != "ready" && _machine.State != BigScreenState.Problem)
                Fail("Shizuku stopped. Start it again, then choose Restart.");
        }

        private bool _openSent;

        private void Poll(float now)
        {
            if (_machine.State == BigScreenState.Opening && !_openSent)
            {
                if (!string.IsNullOrEmpty(_picture.Error)) Fail("The picture could not be set up: " + _picture.Error);
                else if (_picture.Ready && _backend.ServiceState() == "connected") { _openSent = true; _backend.Open(_picture); }
            }
            if (_machine.State > BigScreenState.Opening && _machine.State != BigScreenState.Problem && _backend.ServiceState() == "lost")
                Fail("The helper stopped. Choose Restart.");
            for (int n = 0; n < 8; n++)
            {
                string result = _backend.PollResult();
                if (string.IsNullOrEmpty(result)) break;
                string[] parts = result.Split(new[] { '|' }, 3);
                int session;
                if (parts.Length != 3 || !int.TryParse(parts[0], out session) || session != _session) continue; // an older one
                string op = parts[1], wire = parts[2];
                if (op == "open") { if (_machine.Opened(wire)) _backend.StartApp(_package); }
                else if (op == "start") _machine.Started(wire, now);
                else if (op == "probe") _machine.Probed(wire, now);
                else if (op == "pad") _machine.PadAnswer(wire);
                else if (op == "input") _machine.PadAnswer(wire);
            }
            if (_machine.State == BigScreenState.Live && now >= _nextProbe) { _nextProbe = now + ProbeSeconds; _backend.Probe(); }
            if (!_machine.GameHasController) LeaveGame(_machine.Message); // the probe or the helper took it back
        }

        private void Fail(string message)
        {
            _machine.Fail(message);
            LeaveGame(message);
        }

        private void Game(float now, float dt)
        {
            var pad = RealPad();
            PadState state = Read(pad);
            if (_waitForRest)
            {
                if (!state.AtRest || (pad != null && pad.startButton.isPressed)) return;
                _waitForRest = false;
                ControllerModal.Release(_game);
                return;
            }
            if (_waitForPress)
            {
                if (!state.AtRest) return;
                _waitForPress = false;
            }
            _start.Update(pad != null && pad.startButton.isPressed, dt);
            if (_start.Fired) { LeaveGame("Pointer. Look below the screen for the settings."); return; }
            if (_start.SendStart) state.Buttons |= PadState.Start;
            // A heartbeat too: the helper removes the controller when we fall silent.
            if (state.Equals(_sent) && now < _nextSend) return;
            _sent = state;
            _nextSend = now + HeartbeatSeconds;
            _backend.Pad(state);
        }

        private void Pointer(float now, float dt)
        {
            Gazeable target = _gaze != null && _gaze.isActiveAndEnabled ? _gaze.CurrentTarget : null;
            bool onScreen = !HomeMenu.IsOpen && target == _gazeable;
            bool onSettings = target != null && target.transform.IsChildOf(_settings.transform);
            // The settings come back by looking below the screen's lower edge.
            float lower = _lift - BigScreenGeometry.Height(BigScreenGeometry.Width(_angle, _distance)) * 0.5f;
            Vector3 local = _root.transform.InverseTransformDirection(HeadForward);
            bool below = local.z > 0.5f && local.y * _distance < lower * local.z;
            bool show = _hide.Visible(onSettings || below || _machine.State == BigScreenState.Problem, now);
            if (show != _settings.IsShown) { if (show) _settings.Show(); else _settings.Hide(); }

            if (onScreen && !ControllerModal.IsOpen) ControllerModal.Take(_pointer);
            else if (!onScreen && !_touching) ControllerModal.Release(_pointer);
            var pad = ControllerModal.IsOwnedByOther(_pointer) ? null : RealPad();

            float px = 0f, py = 0f;
            bool mapped = false;
            if (onScreen && _machine.State == BigScreenState.Live)
            {
                Vector3 p = _collider.transform.InverseTransformPoint(_gaze.HitPoint);
                mapped = BigScreenGeometry.ToPixel(p, BigScreenGeometry.Width(_angle, _distance), _distance, _curve, out px, out py);
            }
            if (pad == null || !ControllerModal.IsOwnedBy(_pointer)) { EndTouch(); return; }

            if (mapped && pad.buttonSouth.wasPressedThisFrame && !_scroll.Dragging) { _touching = true; _px = px; _py = py; _backend.Touch(0, px, py); }
            else if (_touching && !pad.buttonSouth.isPressed) EndTouch();
            else if (_touching && mapped && (Mathf.Abs(px - _px) > 12f || Mathf.Abs(py - _py) > 12f)) { _px = px; _py = py; _backend.Touch(2, px, py); }

            if (mapped && !_touching)
            {
                _scroll.Feed(pad.rightStick.ReadValue().y + pad.leftStick.ReadValue().y, dt, BigScreenGeometry.PixelWidth, BigScreenGeometry.PixelHeight);
                for (int i = 0; i < _scroll.Count; i++) _backend.Touch(_scroll[i].Action, _scroll[i].X, _scroll[i].Y);
            }
            if (mapped && pad.buttonEast.wasPressedThisFrame) _backend.Back();
        }

        private void EndTouch()
        {
            if (_touching) { _touching = false; _backend.Touch(1, _px, _py); }
            if (_scroll.Dragging)
            {
                _scroll.Cancel(BigScreenGeometry.PixelWidth, BigScreenGeometry.PixelHeight);
                for (int i = 0; i < _scroll.Count; i++) _backend.Touch(_scroll[i].Action, _scroll[i].X, _scroll[i].Y);
            }
        }

        private void ShowStatus()
        {
            string message = _machine.Message;
            if (ReferenceEquals(message, _shownMessage)) return;
            _shownMessage = message;
            if (message.Length == 0) { _status.Hide(); return; }
            _statusLabel.Text = AppWindowView.Wrap(message, 52);
            _status.Show();
        }

        private void LateUpdate()
        {
            if (_root == null || _head == null) return;
            if (_exit.Tick(_head, Time.unscaledDeltaTime) == PcVrExitChoice.Leave) CloseAll();
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused || _root == null) return;
            EndTouch();
            LeaveGame(string.Empty);
        }

        private void OnDestroy()
        {
            PcVrHost.EnteringGameMode -= MakeWay;
            Cinema.Starting -= MakeWay;
            CloseAll();
        }

        // ---- helpers -----------------------------------------------------------------------------------------------
        private void FindHead()
        {
            if (_head == null)
            {
                var rig = FindFirstObjectByType<StereoRig>();
                if (rig != null) _head = rig.transform;
                else if (Camera.main != null) _head = Camera.main.transform;
            }
            if (_gaze == null) _gaze = FindFirstObjectByType<GazePointer>();
        }

        private Vector3 HeadPosition { get { return _head != null ? _head.position : Vector3.zero; } }
        private Vector3 HeadForward { get { return _head != null ? _head.forward : Vector3.forward; } }

        private static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }
    }
}
