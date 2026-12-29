using DiyVr.Keyboard;
using DiyVr.Home;
using DiyVr.Core;
using DiyVr.Hands;
using DiyVr.Interaction;
using DiyVr.Ui;
using DiyVr.Stereo;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiyVr.AppWindows
{
    /// <summary>
    /// The trial scene: one window (1.6 m wide, 2 m away) showing a phone app on a virtual screen, a step panel, and three
    /// buttons (Back, Ask permission again, Close). Gaze point + controller A taps at that point; the stick scrolls;
    /// B is Back. Built when the owner selects the tile, destroyed on Close. Without Shizuku none of this exists.
    /// </summary>
    public sealed class AppWindowTrial : MonoBehaviour, DiyVr.Core.IKeepsHomeMenuReachable
    {
        private const float PanelGap = 0.1f;
        private const int Rows = StepMachine.StepCount + 2;

        public TrialFlow Flow { get; private set; }
        private IAppWindowHost _host;
        private TrialLog _log;
        private readonly TapGesture _tap = new TapGesture();
        private readonly ScrollGesture _scroll = new ScrollGesture();
        private GazePointer _gaze;
        private Transform _head;
        private Transform _window;
        private Renderer _windowRenderer;
        private Material _material;
        private TextMesh _steps;
        private Gazeable _windowGaze, _backGaze, _askGaze, _closeGaze;
        private string _shown = string.Empty;
        private float _nextLookup;
        private readonly PinchFeed _pinch = new PinchFeed();
        private readonly ShortPinch _tapPinch = new ShortPinch(float.MaxValue);
        private HandTrackingService _hands;

        public static AppWindowTrial Create(IAppWindowHost host, TrialLog log)
        {
            var go = new GameObject("AppWindowTrial");
            var t = go.AddComponent<AppWindowTrial>();
            t._host = host;
            t._log = log;
            t.Flow = new TrialFlow(host, log);
            t.Build();
            t.Flow.Start(Time.unscaledTime);
            return t;
        }

        private void Build()
        {
            Transform head = FindHead();
            Vector3 fwd = head != null ? head.forward : Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 origin = head != null ? head.position : Vector3.zero;
            transform.SetPositionAndRotation(origin + fwd * WindowSpec.DistanceMetres, Quaternion.LookRotation(fwd, Vector3.up));

            gameObject.AddComponent<GazeUi>();
            _window = SimpleMesh.Create(PrimitiveType.Quad, "Window").transform;
            AddQuadCollider(_window.gameObject);
            _window.SetParent(transform, false);
            _window.localScale = new Vector3(WindowSpec.PanelWidthMetres, WindowSpec.PanelHeightMetres, 1f);
            // A Unity quad faces -z, and the viewer stands on the -z side of this object, so no turn is needed.
            _windowRenderer = _window.GetComponent<Renderer>();
            Shader shader = Shader.Find("DiyVr/StereoUnlit");
            _material = new Material(shader != null ? shader : Shader.Find("Sprites/Default"));
            _material.color = new Color(0.08f, 0.08f, 0.1f, 1f);
            _windowRenderer.sharedMaterial = _material;
            _windowGaze = _window.gameObject.AddComponent<Gazeable>();
            _windowGaze.highlight = false;

            float y = -WindowSpec.PanelHeightMetres * 0.5f - 0.12f;
            _backGaze = MakeButton("Back", new Vector3(-0.5f, y, 0f));
            _askGaze = MakeButton("Ask permission", new Vector3(0f, y, 0f));
            _closeGaze = MakeButton("Close", new Vector3(0.5f, y, 0f));

            _steps = MakeText("Steps", new Vector3(WindowSpec.PanelWidthMetres * 0.5f + PanelGap, WindowSpec.PanelHeightMetres * 0.5f, 0f), 0.012f, TextAnchor.UpperLeft);
        }

        private static void AddQuadCollider(GameObject quad)
        {
            quad.AddComponent<MeshCollider>().sharedMesh = quad.GetComponent<MeshFilter>().sharedMesh;
        }

        private Gazeable MakeButton(string label, Vector3 localPos)
        {
            var quad = SimpleMesh.Create(PrimitiveType.Quad, label);
            AddQuadCollider(quad);
            quad.transform.SetParent(transform, false);
            quad.transform.localPosition = localPos;
            quad.transform.localScale = new Vector3(0.42f, 0.12f, 1f);
            Shader shader = Shader.Find("DiyVr/StereoUnlit");
            var mat = new Material(shader != null ? shader : Shader.Find("Sprites/Default"));
            mat.color = new Color(0.2f, 0.3f, 0.5f, 1f);
            quad.GetComponent<Renderer>().sharedMaterial = mat;
            var g = quad.AddComponent<Gazeable>();
            g.highlight = true;
            var text = MakeText(label + "Text", localPos + new Vector3(0f, 0f, -0.01f), 0.0085f, TextAnchor.MiddleCenter);
            text.text = label;
            return g;
        }

        private TextMesh MakeText(string name, Vector3 localPos, float characterSize, TextAnchor anchor)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            var text = go.AddComponent<TextMesh>();
            var renderer = go.GetComponent<MeshRenderer>(); // TextMesh adds its own MeshRenderer
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.font = font;
            text.fontSize = 64;
            text.characterSize = characterSize;
            text.anchor = anchor;
            text.color = Color.white;
            if (renderer != null) renderer.sharedMaterial = font.material;
            return text;
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            Lookup(now);
            Flow.Tick(now);
            if (_host.Picture != null && _material.mainTexture != _host.Picture)
            {
                _material.mainTexture = _host.Picture;
                _material.color = Color.white;
            }
            RefreshPanel();

            // The window and the buttons own controller A, B and the stick only while the gaze is on them.
            Gazeable target = _gaze != null && _gaze.isActiveAndEnabled ? _gaze.CurrentTarget : null;
            bool onWindow = target != null && target == _windowGaze;
            bool onThis = onWindow || (target != null && (target == _backGaze || target == _askGaze || target == _closeGaze));
            // The VR keyboard takes all input while it is open, and nothing here reacts behind the home menu.
            bool typing = VrKeyboard.IsOpen;
            if (typing || HomeMenu.IsOpen) { onWindow = onThis = false; }
            if (onThis) ControllerModal.Take(this); else ControllerModal.Release(this);

            var pad = ControllerModal.IsOwnedByOther(this) ? null : Gamepad.current;
            bool stepsDone = Flow.Steps.StateOf(5) == StepState.Ok;
            float px = 0f, py = 0f;
            bool mapped = onWindow && Map(out px, out py);

            if (_tap.Active)
            {
                TouchOp up;
                if (_tap.Poll(now, out up)) _host.BeginTouch(up.Action, up.X, up.Y);
            }
            // A pinch released on the window is a tap (same pinch feed the UI kit uses).
            if (_hands != null) _pinch.Update(_hands.ResultVersion, _hands.LatestHands, _hands.LatestSlots, _hands.LatestFrame.Intrinsics, now);
            else if (_pinch.Pinching) _pinch.Reset();
            // A pinch that began under the keyboard or the home menu is not a tap, even if they are gone when it ends.
            bool tapped = _tapPinch.Update(_pinch.Pinching, typing || HomeMenu.IsOpen || ControllerModal.IsOwnedByOther(this), Time.unscaledDeltaTime);
            if (tapped && mapped && stepsDone && !_tap.Active)
            {
                TouchOp pdown = _tap.Begin(px, py, now);
                _host.BeginTouch(pdown.Action, pdown.X, pdown.Y);
            }
            if (pad != null && onThis)
            {
                if (pad.buttonSouth.wasPressedThisFrame)
                {
                    if (target == _closeGaze) { Close(); return; }
                    if (target == _backGaze) Back();
                    else if (target == _askGaze) Flow.AskAgain();
                    else if (mapped && stepsDone && !_tap.Active)
                    {
                        TouchOp down = _tap.Begin(px, py, now);
                        _host.BeginTouch(down.Action, down.X, down.Y);
                    }
                }
                if (pad.buttonEast.wasPressedThisFrame) Back();
            }
            if (stepsDone && onWindow && pad != null)
            {
                _scroll.Feed(pad.leftStick.ReadValue().y + pad.rightStick.ReadValue().y, Time.unscaledDeltaTime, WindowSpec.Width, WindowSpec.Height);
            }
            else if (_scroll.Dragging) _scroll.Cancel(WindowSpec.Width, WindowSpec.Height);
            for (int i = 0; i < _scroll.Count; i++) _host.BeginTouch(_scroll[i].Action, _scroll[i].X, _scroll[i].Y);
        }

        /// <summary>The gaze hit point as a pixel of the phone app's screen.</summary>
        private bool Map(out float px, out float py)
        {
            px = py = 0f;
            if (_gaze == null || !_gaze.HasHit) return false;
            Vector3 local = transform.InverseTransformPoint(_gaze.HitPoint);
            return TouchMath.PanelToDisplay(local.x, local.y, WindowSpec.PanelWidthMetres, WindowSpec.PanelHeightMetres, WindowSpec.Width, WindowSpec.Height, out px, out py);
        }

        public void Back() { if (Flow.Steps.StateOf(5) == StepState.Ok) _host.BeginKey(4); }

        public void Close()
        {
            ControllerModal.Release(this);
            AppWindowsApi.OnClosed(this);
            Destroy(gameObject);
        }

        private void OnDisable() { ControllerModal.Release(this); }

        private void OnDestroy()
        {
            if (Flow != null) Flow.Stop();
            if (_material != null) Destroy(_material);
        }

        private void RefreshPanel()
        {
            var sb = new System.Text.StringBuilder(256);
            for (int s = 1; s <= StepMachine.StepCount; s++)
            {
                StepState st = Flow.Steps.StateOf(s);
                string mark = st == StepState.Ok ? "[OK] " : st == StepState.Fail ? "[X]  " : st == StepState.Wait ? "[..] " : "[ ]  ";
                sb.Append(mark).Append(s).Append(' ').Append(StepMachine.Names[s - 1]);
                string text = Flow.Steps.TextOf(s);
                if (st != StepState.Pending && text.Length > 0) sb.Append('\n').Append("      ").Append(Wrap(text, 46));
                sb.Append('\n');
            }
            string result = sb.ToString();
            if (result == _shown) return;
            _shown = result;
            _steps.text = result;
        }

        private static string Wrap(string s, int width)
        {
            if (s.Length <= width) return s;
            return s.Substring(0, width - 1) + "...";
        }

        private void Lookup(float now)
        {
            if ((_gaze != null && _hands != null) || now < _nextLookup) return;
            _nextLookup = now + 1f;
            if (_gaze == null) _gaze = FindFirstObjectByType<GazePointer>();
            if (_hands == null) _hands = FindFirstObjectByType<HandTrackingService>();
        }

        private Transform FindHead()
        {
            if (_head == null)
            {
                var rig = FindFirstObjectByType<StereoRig>();
                if (rig != null) _head = rig.transform;
                else if (Camera.main != null) _head = Camera.main.transform;
            }
            return _head;
        }
    }
}
