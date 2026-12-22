using System.Collections.Generic;
using DiyVr.Core;
using DiyVr.Hands;
using DiyVr.Home;
using DiyVr.Interaction;
using DiyVr.Keyboard;
using DiyVr.Stereo;
using DiyVr.Thermal;
using DiyVr.Ui;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiyVr.AppWindows
{
    /// <summary>
    /// Runs the launcher and up to three windows. Only the window looked at gets input: A or pinch = tap, stick or
    /// pinch-drag = scroll, B = Back. Holding A or a pinch on a window's Move button drags the window with the head
    /// (stick = nearer / farther). No controller button is claimed.
    /// </summary>
    public sealed class WindowManager : MonoBehaviour, IKeepsHomeMenuReachable
    {
        private const string RecentKey = "appwindows.recent";
        private const float PollSeconds = 0.1f, ProbeSeconds = 2.5f, MoveSpeed = 1.2f;

        private readonly List<AppWindowView> _windows = new List<AppWindowView>();
        private readonly TapGesture _tap = new TapGesture();
        private readonly ScrollGesture _scroll = new ScrollGesture();
        private readonly PinchTouch _pinchTouch = new PinchTouch();
        private readonly PinchFeed _pinch = new PinchFeed();
        private IWindowBackend _backend;
        private GazePointer _gaze;
        private HandTrackingService _hands;
        private Transform _head;
        private AppWindowView _focused, _touching, _moving;
        private Vector2 _pinchStart;
        private float _moveDistance, _nextPoll, _nextProbe, _nextLookup;
        private bool _wasMoveHeld, _paused, _launcherPaused;
        private AppWindowView _typingInto; // the window whose Keyboard button opened the keyboard
        private List<AppEntry> _apps;
        private string _notice = string.Empty;

        public LauncherPanel Launcher { get; private set; }
        public int Count { get { return _windows.Count; } }
        public AppWindowView Focused { get { return _focused; } }
        public IReadOnlyList<AppWindowView> Views { get { return _windows; } }

        public static WindowManager Create(IWindowBackend backend)
        {
            var go = new GameObject("AppWindows");
            var m = go.AddComponent<WindowManager>();
            m._backend = backend;
            UiInput.EnsureExists();
            return m;
        }

        // ---- the launcher ---------------------------------------------------------------------------------------
        public void ShowLauncher()
        {
            if (Launcher == null)
            {
                Launcher = LauncherPanel.Create(_backend, p => { if (!VrKeyboard.IsOpen) Open(p); }, () => { if (!VrKeyboard.IsOpen) CloseAll(); });
                Launcher.transform.SetParent(transform, false);
            }
            Launcher.Panel.Show();
            Vector3 position, forward;
            HeadPose(out position, out forward);
            Launcher.Panel.PlaceInFront(position, forward, 1.7f);

            string gate = AppWindows.Gate(_backend.ShizukuState());
            if (gate == "needs permission") _backend.RequestPermission();
            if (gate == "ready") Connect();
            _notice = gate == "ready" ? string.Empty
                : gate == "needs permission" ? "Allow DiyVR in the Shizuku question on the phone."
                : gate == "start Shizuku" ? "Start Shizuku on the phone (after each restart)."
                : "Install and start the Shizuku app first.";
            LoadAppNames();
            Launcher.SetApps(AppList.Order(_apps, AppList.ReadRecent(PlayerPrefs.GetString(RecentKey, string.Empty))));
            Launcher.StatusText = _notice.Length > 0 ? _notice : _apps.Count == 0 ? "The app list could not be read." : "Look at an app and press A";
        }

        internal void LoadAppNames()
        {
            if (_apps == null || _apps.Count == 0) _apps = AppList.Parse(_backend.ListApps());
        }

        private void Connect()
        {
            string state = _backend.ServiceState();
            if (state == "lost") { _backend.UnbindService(); state = "none"; }
            if (state == "none") _backend.BindService();
        }

        // ---- windows --------------------------------------------------------------------------------------------
        /// <summary>Returns the window number, or -1. With all three taken the one used longest ago is replaced.</summary>
        public int Open(string package)
        {
            if (!InputRules.IsPackageName(package)) return -1;
            float now = Time.unscaledTime;
            if (Launcher != null) Launcher.Panel.Hide();
            Vector3 head, forward;
            HeadPose(out head, out forward);

            var existing = _windows.Find(w => w.Package == package && w.Session.State != WindowState.Failed);
            if (existing != null)
            {
                Vector3 p; Quaternion r;
                WindowMath.MovePose(head, forward, WindowMath.DefaultDistance, out p, out r);
                existing.transform.SetPositionAndRotation(p, r);
                existing.LastUsed = now;
                _focused = existing;
                return existing.Id;
            }
            if (_windows.Count >= WindowMath.MaxWindows)
            {
                var used = new List<float>();
                foreach (var w in _windows) used.Add(w.LastUsed);
                Close(_windows[WindowMath.Oldest(used)]);
            }
            int id = 0;
            while (_windows.Exists(w => w.Id == id)) id++;

            var view = AppWindowView.Create(id, package, LabelOf(package), now);
            view.transform.SetParent(transform, false);
            Vector3 pos; Quaternion rot;
            WindowMath.SlotPose(id, head, forward, out pos, out rot);
            view.transform.SetPositionAndRotation(pos, rot);
            _windows.Add(view);
            _focused = view;
            PlayerPrefs.SetString(RecentKey, AppList.AddRecent(PlayerPrefs.GetString(RecentKey, string.Empty), package));

            string gate = AppWindows.Gate(_backend.ShizukuState());
            if (gate != "ready") view.Session.Fail("Cannot open: " + gate + ". Then close this window and try again.");
            else
            {
                Connect();
                view.Source = _backend.CreatePicture();
                if (view.Source == null) view.Session.Fail("App windows only work on the phone.");
            }
            view.Refresh();
            return id;
        }

        private string LabelOf(string package)
        {
            if (_apps != null)
                foreach (var a in _apps) if (a.Package == package) return a.Label;
            return "Phone app";
        }

        public void Close(AppWindowView view) { Close(view, false); }

        private void Close(AppWindowView view, bool all)
        {
            if (view == null || !_windows.Remove(view)) return;
            if (_typingInto == view) CloseKeyboard();
            if (_touching == view) EndTouch();
            if (_moving == view) _moving = null;
            if (_focused == view) _focused = null;
            _backend.Close(view.Id); // releases the virtual screen; the app on it closes with it
            view.ReleasePicture();
            view.gameObject.SetActive(false);
            Kill(view.gameObject);
            AppWindows.RaiseClosed(view.Package, all);
        }

        public void CloseAll()
        {
            for (int i = _windows.Count - 1; i >= 0; i--) Close(_windows[i], true);
        }

        public List<AppWindowInfo> Snapshot()
        {
            var list = new List<AppWindowInfo>();
            foreach (var w in _windows)
                list.Add(new AppWindowInfo
                {
                    Id = w.Id, Package = w.Package, Position = w.transform.position, Rotation = w.transform.rotation,
                    Width = w.WindowWidth, Height = WindowMath.Height(w.WindowWidth),
                });
            return list;
        }

        public bool SetPose(int id, Vector3 position, Quaternion rotation, float width)
        {
            var w = _windows.Find(v => v.Id == id);
            if (w == null) return false;
            Vector3 head, forward;
            HeadPose(out head, out forward);
            Vector3 offset = position - head;
            if (offset.sqrMagnitude > 1e-4f) position = head + offset.normalized * WindowMath.ClampDistance(offset.magnitude);
            w.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, rotation.eulerAngles.y, 0f));
            w.SetWidth(width);
            return true;
        }

        public bool SendText(string text) { return SendText(_focused, text); }

        public bool SendText(int id, string text) { return SendText(Find(id), text); }

        public bool SendKey(int keyCode) { return SendKey(_focused, keyCode); }

        public bool SendKey(int id, int keyCode) { return SendKey(Find(id), keyCode); }

        private AppWindowView Find(int id) { return _windows.Find(v => v.Id == id); }

        private bool SendText(AppWindowView view, string text)
        {
            if (!InputRules.IsTypeable(text) || !CanInput(view)) return false;
            _backend.Text(view.Id, text);
            return true;
        }

        private bool SendKey(AppWindowView view, int keyCode)
        {
            if (!InputRules.IsAllowedKey(keyCode) || !CanInput(view)) return false;
            _backend.Key(view.Id, keyCode);
            return true;
        }

        private static bool CanInput(AppWindowView w) { return w != null && w.Session.State == WindowState.Live; }

        // ---- typing with the VR keyboard --------------------------------------------------------------------------
        /// <summary>
        /// Opens the VR keyboard and types live into this window (not whichever is looked at later). Done sends Enter and
        /// closes; Cancel just closes. Nothing typed is logged or kept.
        /// </summary>
        public bool OpenKeyboard(int id)
        {
            var view = Find(id);
            if (!CanInput(view)) return false;
            EndTouch();
            _moving = null;
            Own(false);
            // By view, not by number: a number is reused once its window is closed.
            VrKeyboard.Open("Type into the app", string.Empty, new VrKeyboardOptions { RemoteTarget = true },
                done => { SendKey(view, InputRules.KeyEnter); if (_typingInto == view) _typingInto = null; },
                () => { if (_typingInto == view) _typingInto = null; },
                press => TypeInto(view, press));
            _typingInto = view;
            return true;
        }

        private void TypeInto(AppWindowView view, VrKeyPress press)
        {
            if (!_windows.Contains(view)) return;
            switch (press.Kind)
            {
                case VrKeyKind.Text:
                    if (!SendText(view, press.Text)) view.ShowNotice("That could not be typed", Time.unscaledTime);
                    break;
                case VrKeyKind.Backspace: SendKey(view, InputRules.KeyBackspace); break;
                case VrKeyKind.Left: SendKey(view, InputRules.KeyLeft); break;
                case VrKeyKind.Right: SendKey(view, InputRules.KeyRight); break;
            }
        }

        private void CloseKeyboard()
        {
            if (_typingInto == null) return;
            _typingInto = null;
            VrKeyboard.Close();
        }

        // ---- every frame ----------------------------------------------------------------------------------------
        private void Update() { RunUpdate(Time.unscaledTime); }

        /// <summary>One frame. Public so an EditMode test can drive it.</summary>
        public void RunUpdate(float now)
        {
            Lookup(now);
            if (PcPicture.Shown) { Pause(now); return; }
            if (_paused) Resume();
            if (_windows.Count == 0 && (Launcher == null || !Launcher.Panel.IsShown)) { Own(false); return; }
            if (now >= _nextPoll) { _nextPoll = now + PollSeconds; Poll(now); }
            UpdateWindows(now);
            UpdateInput(now);
        }

        // A PC game is on screen: nothing is drawn, gazed at or typed. The windows stay open and their sessions keep
        // being followed; only their pictures stop updating. Runs every frame, so anything opened meanwhile hides too.
        private void Pause(float now)
        {
            _paused = true;
            EndTouch();
            _moving = null;
            _focused = null;
            _wasMoveHeld = true;
            _pinch.Reset();
            Own(false);
            for (int i = 0; i < _windows.Count; i++)
                if (_windows[i].gameObject.activeSelf) _windows[i].gameObject.SetActive(false);
            if (Launcher != null && Launcher.Panel.IsShown) { _launcherPaused = true; Launcher.Panel.Hide(); }
            if (_windows.Count > 0 && now >= _nextPoll) { _nextPoll = now + PollSeconds; Poll(now); }
        }

        private void Resume()
        {
            _paused = false;
            for (int i = 0; i < _windows.Count; i++) _windows[i].gameObject.SetActive(true);
            if (_launcherPaused) Launcher.Panel.Show();
            _launcherPaused = false;
        }

        private void Poll(float now)
        {
            string service = _backend.ServiceState();
            for (int n = 0; n < 8; n++)
            {
                string result = _backend.PollResult();
                if (string.IsNullOrEmpty(result)) break;
                string[] parts = result.Split(new[] { '|' }, 3);
                int id;
                if (parts.Length != 3 || !int.TryParse(parts[0], out id)) continue;
                var w = _windows.Find(v => v.Id == id);
                if (w == null) continue;
                if (parts[1] == "input") w.ShowNotice(WindowSession.Text(parts[2]), now);
                else if (parts[1] == "open") { if (w.Session.Opened(parts[2])) _backend.StartApp(id, w.Package); }
                else if (parts[1] == "start") w.Session.Started(parts[2], now);
                else if (parts[1] == "probe") w.Session.Probed(parts[2], now);
            }
            bool probe = now >= _nextProbe;
            if (probe) _nextProbe = now + ProbeSeconds;
            foreach (var w in _windows)
            {
                var s = w.Session;
                if (s.State == WindowState.Failed) continue;
                if (service == "lost") { s.Fail(WindowSession.LostText); continue; }
                if (s.State == WindowState.Connecting && service == "connected" && w.Source != null)
                {
                    if (w.Source.Ready) { s.Opening(now); _backend.Open(w.Id, w.Source); }
                    else if (!string.IsNullOrEmpty(w.Source.Error)) s.Fail("The picture could not be set up: " + w.Source.Error);
                }
                s.Tick(now, w.Source != null ? w.Source.Frames : 0);
                if (probe && s.State == WindowState.Live) _backend.Probe(w.Id);
            }
        }

        private void UpdateWindows(float now)
        {
            Vector3 head, forward;
            HeadPose(out head, out forward);
            int heat = ThermalGovernor.Level;
            for (int i = _windows.Count - 1; i >= 0; i--)
            {
                var w = _windows[i];
                if (w.CloseRequested) { Close(w); continue; }
                if (w.KeyboardRequested) { w.KeyboardRequested = false; OpenKeyboard(w.Id); }
                int interval = WindowMath.UpdateInterval(w == _focused, Vector3.Angle(forward, w.transform.position - head), heat);
                if (w.Source != null && (Time.frameCount + w.Id) % interval == 0) w.Source.Update();
                w.Refresh(now);
            }
        }

        private void UpdateInput(float now)
        {
            Gazeable target = _gaze != null && _gaze.isActiveAndEnabled ? _gaze.CurrentTarget : null;
            Vector3 hit = _gaze != null ? _gaze.HitPoint : Vector3.zero;
            if (_hands != null) _pinch.Update(_hands.ResultVersion, _hands.LatestHands, _hands.LatestSlots, _hands.LatestFrame.Intrinsics, now);
            else if (_pinch.Pinching) _pinch.Reset();

            AppWindowView onPicture = null, onMove = null, onBar = null;
            if (!HomeMenu.IsOpen && target != null)
            {
                foreach (var w in _windows)
                {
                    if (target == w.PictureGaze) onPicture = w;
                    else if (target.transform.IsChildOf(w.Bar.transform)) { onBar = w; if (target == w.MoveButton.Gaze) onMove = w; }
                }
            }
            var looked = onPicture != null ? onPicture : onBar;
            if (looked != null) { _focused = looked; looked.LastUsed = now; }

            // The VR keyboard takes the controller and pinches: nothing acts on a window behind it.
            if (VrKeyboard.IsOpen)
            {
                EndTouch();
                _moving = null;
                _wasMoveHeld = true;
                Own(false);
                return;
            }

            // Another feature owns the controller (scan align, cinema, a closing keyboard): leave everything to it.
            var pad = ControllerModal.IsOwnedByOther(this) ? null : Gamepad.current;
            bool a = pad != null && pad.buttonSouth.isPressed;
            bool aDown = pad != null && pad.buttonSouth.wasPressedThisFrame;

            // Moving a window.
            bool held = a || _pinch.Pinching;
            Vector3 head, forward;
            HeadPose(out head, out forward);
            if (_moving == null && onMove != null && (aDown || (_pinch.Started && !_wasMoveHeld)))
            {
                _moving = onMove;
                _moveDistance = WindowMath.ClampDistance(Vector3.Distance(head, onMove.transform.position));
            }
            _wasMoveHeld = held;
            if (_moving != null)
            {
                if (!held) _moving = null;
                else
                {
                    float stick = pad != null ? pad.leftStick.ReadValue().y + pad.rightStick.ReadValue().y : 0f;
                    if (Mathf.Abs(stick) > UiInput.StickDeadzone) _moveDistance = WindowMath.ClampDistance(_moveDistance + Mathf.Clamp(stick, -1f, 1f) * MoveSpeed * Time.unscaledDeltaTime);
                    Vector3 p; Quaternion r;
                    WindowMath.MovePose(head, forward, _moveDistance, out p, out r);
                    _moving.transform.SetPositionAndRotation(p, r);
                }
            }

            // The picture owns A, B and the sticks while looked at. A running pinch drag keeps it.
            Own(onPicture != null || _moving != null || _pinchTouch.Active);
            if (_touching != null && _touching != onPicture && !_pinchTouch.Active) EndTouch();

            if (_tap.Active)
            {
                TouchOp up;
                if (_tap.Poll(now, out up) && _touching != null) { Send(_touching, up); _touching = null; }
            }

            float px = 0f, py = 0f;
            bool mapped = _moving == null && CanInput(onPicture) && onPicture.MapHit(hit, out px, out py);

            if (_pinch.Started && mapped && !_tap.Active && !_scroll.Dragging)
            {
                _pinchTouch.Begin(px, py);
                _pinchStart = _pinch.Tan;
                _touching = onPicture;
            }
            if (_pinchTouch.Active)
            {
                if (_pinch.Pinching)
                {
                    float distance = Vector3.Distance(head, _touching.transform.position);
                    float scale = distance * WindowMath.PixelWidth / _touching.WindowWidth;
                    TouchOp first, second;
                    int n = _pinchTouch.Move((_pinch.Tan.x - _pinchStart.x) * scale, -(_pinch.Tan.y - _pinchStart.y) * scale, out first, out second);
                    if (n > 0) Send(_touching, first);
                    if (n > 1) Send(_touching, second);
                }
                else
                {
                    TouchOp up; bool hasUp;
                    float ax = _pinchTouch.AnchorX, ay = _pinchTouch.AnchorY;
                    if (_pinchTouch.End(out up, out hasUp)) Send(_touching, _tap.Begin(ax, ay, now));
                    else { if (hasUp) Send(_touching, up); _touching = null; }
                }
            }

            if (mapped && aDown && !_tap.Active && !_pinchTouch.Active && !_scroll.Dragging)
            {
                _touching = onPicture;
                Send(onPicture, _tap.Begin(px, py, now));
            }

            var back = onPicture != null ? onPicture : onBar;
            if (pad != null && back != null && CanInput(back) && pad.buttonEast.wasPressedThisFrame) _backend.Key(back.Id, InputRules.KeyBack);
            else if (!HomeMenu.IsOpen && pad != null && back == null && Launcher != null && Launcher.Panel.IsShown && target != null
                     && target.transform.IsChildOf(Launcher.transform) && pad.buttonEast.wasPressedThisFrame) Launcher.Panel.Hide();

            if (mapped && pad != null && !_pinchTouch.Active && !_tap.Active)
            {
                _touching = onPicture;
                _scroll.Feed(pad.leftStick.ReadValue().y + pad.rightStick.ReadValue().y, Time.unscaledDeltaTime, WindowMath.PixelWidth, WindowMath.PixelHeight);
                for (int i = 0; i < _scroll.Count; i++) Send(_touching, _scroll[i]);
            }
        }

        private void Send(AppWindowView w, TouchOp op) { _backend.Touch(w.Id, op.Action, op.X, op.Y); }

        /// <summary>Lifts any finger still down on the current window.</summary>
        private void EndTouch()
        {
            if (_touching != null)
            {
                TouchOp up; bool hasUp;
                if (_pinchTouch.Active) { _pinchTouch.End(out up, out hasUp); if (hasUp) Send(_touching, up); }
                if (_tap.Active && _tap.Poll(float.MaxValue, out up)) Send(_touching, up);
                if (_scroll.Dragging)
                {
                    _scroll.Cancel(WindowMath.PixelWidth, WindowMath.PixelHeight);
                    for (int i = 0; i < _scroll.Count; i++) Send(_touching, _scroll[i]);
                }
            }
            _touching = null;
        }

        private void Own(bool want)
        {
            if (!want) ControllerModal.Release(this);
            else if (!ControllerModal.IsOpen) ControllerModal.Take(this);
        }

        private void HeadPose(out Vector3 position, out Vector3 forward)
        {
            if (_head == null)
            {
                var rig = FindFirstObjectByType<StereoRig>();
                if (rig != null) _head = rig.transform;
                else if (Camera.main != null) _head = Camera.main.transform;
            }
            position = _head != null ? _head.position : Vector3.zero;
            forward = _head != null ? _head.forward : Vector3.forward;
        }

        private void Lookup(float now)
        {
            if ((_gaze != null && _hands != null) || now < _nextLookup) return;
            _nextLookup = now + 1f;
            if (_gaze == null) _gaze = FindFirstObjectByType<GazePointer>();
            if (_hands == null) _hands = FindFirstObjectByType<HandTrackingService>();
        }

        private static void Kill(GameObject go)
        {
            if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            EndTouch();
            _moving = null;
            Own(false);
            _pinch.Reset();
        }

        private void OnDisable() { Own(false); CloseKeyboard(); }

        private void OnDestroy()
        {
            Own(false);
            CloseKeyboard();
            if (_backend == null) return;
            foreach (var w in _windows) { _backend.Close(w.Id); w.ReleasePicture(); }
            _windows.Clear();
            _backend.UnbindService();
        }
    }
}
