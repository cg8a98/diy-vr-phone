using DiyVr.Core;
using DiyVr.Home;
using DiyVr.Ui;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiyVr.PcVr
{
    public enum PcVrExitChoice { None, Leave, Stay }

    /// <summary>
    /// Leaving a game without a controller, as pure logic: look steeply down for a moment to bring up the panel, then keep
    /// looking at a button to choose it. A quick glance down does nothing; looking up again closes the panel.
    /// </summary>
    public sealed class PcVrExitGesture
    {
        public const float OpenPitchDegrees = 50f;
        public const float ClosePitchDegrees = 35f;
        public const float OpenSeconds = 1f;
        public const float DwellSeconds = 1.5f;
        private const float MaxStep = 0.1f; // a hitch must not count as holding still

        private float _down, _dwell;
        private PcVrExitChoice _gazed;
        private bool _waitForLookUp;

        public bool IsOpen { get; private set; }
        /// <summary>How far the gazed button is filled, 0 to 1.</summary>
        public float Progress { get { return Mathf.Clamp01(_dwell / DwellSeconds); } }

        /// <summary>Degrees below the horizon (negative when looking up).</summary>
        public static float PitchDown(Vector3 headForward)
        {
            return Mathf.Asin(Mathf.Clamp(-headForward.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        /// <summary>Returns the choice on the frame it is made (then the panel is closed).</summary>
        public PcVrExitChoice Update(float pitchDown, PcVrExitChoice gazed, bool press, float dt)
        {
            dt = Mathf.Min(dt, MaxStep);
            if (!IsOpen)
            {
                if (pitchDown < ClosePitchDegrees) _waitForLookUp = false;
                _down = !_waitForLookUp && pitchDown > OpenPitchDegrees ? _down + dt : 0f;
                if (_down >= OpenSeconds) { IsOpen = true; _dwell = 0f; _gazed = PcVrExitChoice.None; }
                return PcVrExitChoice.None;
            }
            if (pitchDown < ClosePitchDegrees) { Reset(); return PcVrExitChoice.None; }
            if (gazed != _gazed) { _gazed = gazed; _dwell = 0f; }
            if (gazed == PcVrExitChoice.None) return PcVrExitChoice.None;
            _dwell += dt;
            if (!press && _dwell < DwellSeconds) return PcVrExitChoice.None;
            Reset();
            _waitForLookUp = true; // "Keep playing" must not reopen at once
            return gazed;
        }

        public void Reset()
        {
            IsOpen = false;
            _down = _dwell = 0f;
            _gazed = PcVrExitChoice.None;
            _waitForLookUp = false;
        }
    }

    /// <summary>The panel for <see cref="PcVrExitGesture"/>: fixed in the room towards the feet, on the overlay layer.</summary>
    public sealed class PcVrExitPanel
    {
        private const float Distance = 1.2f, PlacePitchDegrees = 60f, BarHeight = 0.014f;

        private readonly PcVrExitGesture _gesture = new PcVrExitGesture();
        private UiPanel _panel;
        private UiButton _leave, _stay;
        private Transform _bar;
        private Material _barMaterial;

        public UiPanel Panel { get { return _panel; } }

        /// <summary>Call every frame while playing. Returns Leave when the player wants out.</summary>
        public PcVrExitChoice Tick(Transform head, float dt)
        {
            Pad(out bool a, out bool start);
            PcVrExitChoice gazed = _gesture.IsOpen ? Gazed(head) : PcVrExitChoice.None;
            if (_gesture.IsOpen && start) { Close(); return PcVrExitChoice.Leave; }
            PcVrExitChoice choice = _gesture.Update(PcVrExitGesture.PitchDown(head.forward), gazed, a, dt);
            // While the panel is up A is its button (no test cube, no update install). This runs in LateUpdate, after
            // every Update reader, so the press that chooses is still claimed when they look at it.
            if (_gesture.IsOpen) ActionClaim.Claim(this);
            else ActionClaim.Release(this);
            if (_gesture.IsOpen && (_panel == null || !_panel.IsShown)) Open(head);
            else if (!_gesture.IsOpen && _panel != null && _panel.IsShown) _panel.Hide();
            if (_gesture.IsOpen) Fill(gazed == PcVrExitChoice.Stay ? _stay : _leave, gazed == PcVrExitChoice.None ? 0f : _gesture.Progress);
            return choice;
        }

        private static void Pad(out bool a, out bool start)
        {
            Gamepad pad = Gamepad.current;
            // Not while somebody else has the press (keyboard, home menu, a dimmed screen being woken).
            a = pad != null && pad.buttonSouth.wasPressedThisFrame && !ControllerModal.IsOpen && !HomeMenu.IsOpen;
            start = pad != null && pad.startButton.wasPressedThisFrame && !ControllerModal.BlocksHomeMenu;
        }

        // Tested against the buttons' own colliders only: hidden things in the room must not block the gaze.
        private PcVrExitChoice Gazed(Transform head)
        {
            var ray = new Ray(head.position, head.forward);
            if (_leave.Collider.Raycast(ray, out _, 5f)) return PcVrExitChoice.Leave;
            if (_stay.Collider.Raycast(ray, out _, 5f)) return PcVrExitChoice.Stay;
            return PcVrExitChoice.None;
        }

        private void Open(Transform head)
        {
            if (_panel == null) Build();
            Vector3 flat = UiPlacement.FlatForward(head.forward);
            float rad = PlacePitchDegrees * Mathf.Deg2Rad;
            Vector3 toPanel = flat * Mathf.Cos(rad) + Vector3.down * Mathf.Sin(rad);
            Quaternion rotation = Quaternion.LookRotation(toPanel, flat * Mathf.Sin(rad) + Vector3.up * Mathf.Cos(rad));
            _panel.transform.SetPositionAndRotation(head.position + toPanel * Distance + rotation * Vector3.up * (_panel.Height * 0.5f), rotation);
            _panel.Show();
        }

        private void Build()
        {
            _panel = UiPanel.Create("PC exit", 0.8f);
            _panel.AddTitle("Leave the game?");
            _leave = _panel.AddButton("Back to VR Home", null, 2, 0);
            _stay = _panel.AddButton("Keep playing", null, 2, 1);
            _panel.Finish();
            var bar = GameObject.CreatePrimitive(PrimitiveType.Quad);
            bar.name = "Dwell bar";
            Kill(bar.GetComponent<Collider>());
            Shader shader = Shader.Find("DiyVr/StereoUnlit");
            _barMaterial = new Material(shader) { color = new Color(0.35f, 0.9f, 1f) };
            bar.GetComponent<MeshRenderer>().sharedMaterial = _barMaterial;
            _bar = bar.transform;
            _bar.SetParent(_leave.transform, false);
            foreach (Transform t in _panel.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = PcVrOverlayView.OverlayLayer;
        }

        private void Fill(UiButton button, float progress)
        {
            if (_bar.parent != button.transform) _bar.SetParent(button.transform, false);
            float width = button.Size.x * progress;
            _bar.localPosition = new Vector3((width - button.Size.x) * 0.5f, (BarHeight - button.Size.y) * 0.5f, -0.006f);
            _bar.localScale = new Vector3(width, BarHeight, 1f);
        }

        public void Close()
        {
            ActionClaim.Release(this);
            _gesture.Reset();
            if (_panel != null) Kill(_panel.gameObject);
            Kill(_barMaterial);
            _panel = null;
            _barMaterial = null;
        }

        private static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
