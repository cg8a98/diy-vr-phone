using DiyVr.Core;
using DiyVr.Hands;
using DiyVr.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiyVr.Ui
{
    /// <summary>
    /// The one place that turns controller and hand input into UI actions. Created on demand (<see cref="UiPanel.Create"/> calls
    /// <see cref="EnsureExists"/>). Every frame it
    /// <list type="bullet">
    /// <item>takes the UiElement the gaze pointer is on;</item>
    /// <item>controller A selects it (<see cref="UiElement.Activate"/>);</item>
    /// <item>a pinch that starts on it selects it when released, or, if the hand moves, scrolls its list / drags its slider;</item>
    /// <item>the sticks scroll the list under the gaze (or the first open list).</item>
    /// </list>
    /// It leaves everything alone while a <see cref="ControllerModal"/> owns the controller.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed class UiInput : MonoBehaviour
    {
        public const float ScrollRowsPerSecond = 7f;
        public const float StickDeadzone = 0.25f;
        private const float LookupSeconds = 1f;

        public static UiInput Instance { get; private set; }

        /// <summary>True while the gaze is on a UI element (as of the last frame). Other features should not use controller A or a pinch then.</summary>
        public static bool GazeOnUi { get { return Instance != null && Instance._gazeOnUi; } }

        /// <summary>True while the owning hand pinches (as of this frame's update).</summary>
        public bool PinchHeld { get { return _feed.Pinching; } }
        /// <summary>The gaze pointer, or null while the rig is not up yet.</summary>
        public GazePointer Gaze { get { return _gaze; } }

        private readonly PinchFeed _feed = new PinchFeed();
        private readonly UiPressTracker<UiElement> _press = new UiPressTracker<UiElement>();
        private GazePointer _gaze;
        private HandTrackingService _hands;
        private float _nextLookup;
        private bool _gazeOnUi;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; }

        /// <summary>Makes sure the input object exists (safe to call many times).</summary>
        public static UiInput EnsureExists()
        {
            if (Instance != null) return Instance;
            var existing = FindFirstObjectByType<UiInput>();
            if (existing != null) { Instance = existing; return existing; }
            var go = new GameObject("UiInput");
            go.hideFlags = HideFlags.HideInHierarchy;
            if (Application.isPlaying) DontDestroyOnLoad(go);
            Instance = go.AddComponent<UiInput>();
            return Instance;
        }

        private void Awake() { if (Instance == null) Instance = this; }
        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void Update()
        {
            float now = Time.unscaledTime;
            Lookup(now);
            FeedHands(now);

            var pad = ControllerModal.IsOpen ? null : Gamepad.current;
            bool select = pad != null && pad.buttonSouth.wasPressedThisFrame;
            float stick = pad == null ? 0f : Mathf.Clamp(pad.leftStick.ReadValue().y + pad.rightStick.ReadValue().y, -1f, 1f);
            Apply(select, stick, _feed.Started, _feed.Pinching, _feed.Ended);
        }

        /// <summary>
        /// One frame of input on whatever the gaze is on. Update feeds it from the controller and the hands; an EditMode
        /// test feeds it from a pretend controller and pinch.
        /// </summary>
        public void Apply(bool selectPressed, float stick, bool pinchStarted, bool pinching, bool pinchEnded)
        {
            if (_gaze == null) Lookup(Time.unscaledTime);

            UiElement element = null;
            if (_gaze != null && _gaze.isActiveAndEnabled && _gaze.CurrentTarget != null)
                element = _gaze.CurrentTarget.GetComponent<UiElement>();
            _gazeOnUi = element != null;

            Vector3 hit = _gaze != null ? _gaze.HitPoint : Vector3.zero;
            if (selectPressed && element != null) element.Activate(hit);
            if (Mathf.Abs(stick) > StickDeadzone)
            {
                UiList list = element != null ? element.List : null;
                if (list == null) list = FirstOpenList();
                // Stick up = towards the top of the list = a smaller offset.
                if (list != null) list.ScrollBy(-stick * ScrollRowsPerSecond * Time.unscaledDeltaTime);
            }

            UpdatePinch(element, hit, pinchStarted, pinching, pinchEnded);
        }

        private void UpdatePinch(UiElement element, Vector3 hit, bool started, bool pinching, bool ended)
        {
            float y = HandHeight(element);
            if (started) _press.Begin(element, y);
            if (pinching && _press.IsPressing)
            {
                float d = _press.Move(y);
                if (d != 0f && _press.Pressed != null)
                {
                    UiElement p = _press.Pressed;
                    if (p.List != null) p.List.DragBy(d);
                    else if (p.CanDrag) p.Drag(hit, d);
                }
            }
            if (ended)
            {
                UiElement clicked = _press.End(element);
                if (clicked != null) clicked.Activate(hit);
            }
        }

        // Hand height in metres on the panel the gaze is on (2 m when the gaze is on nothing).
        private float HandHeight(UiElement element)
        {
            float distance = UiTheme.PanelDistance;
            if (element != null && _gaze != null) distance = Vector3.Distance(_gaze.transform.position, element.transform.position);
            return _feed.Tan.y * distance;
        }

        private static UiList FirstOpenList()
        {
            var all = UiList.All;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null && all[i].gameObject.activeInHierarchy) return all[i];
            return null;
        }

        private void Lookup(float now)
        {
            if (_gaze != null && _hands != null) return;
            if (now < _nextLookup) return;
            _nextLookup = now + LookupSeconds;
            if (_gaze == null) _gaze = FindFirstObjectByType<GazePointer>();
            if (_hands == null) _hands = FindFirstObjectByType<HandTrackingService>();
        }

        private void FeedHands(float now)
        {
            if (_hands == null)
            {
                if (_feed.Pinching) { _feed.Reset(); _press.Cancel(); }
                return;
            }
            _feed.Update(_hands.ResultVersion, _hands.LatestHands, _hands.LatestSlots, _hands.LatestFrame.Intrinsics, now);
        }
    }
}
