using System;
using DiyVr.Core;
using DiyVr.Interaction;
using DiyVr.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
// Inside DiyVr.*, the bare name "Keyboard" means this namespace.
using InputKeyboard = UnityEngine.InputSystem.Keyboard;

namespace DiyVr.Keyboard
{
    /// <summary>
    /// Runs the open keyboard: gaze + pinch or A, the controller shortcuts (while open the controller is taken through
    /// <see cref="ControllerModal"/>) and a real Bluetooth keyboard. Made by <see cref="VrKeyboard.Open"/>.
    /// </summary>
    [DefaultExecutionOrder(60)] // after UiInput, which reads the hands
    public sealed class VrKeyboardController : MonoBehaviour
    {
        private const float FlashSeconds = 0.15f;

        public KeyboardSession Session { get; private set; }
        public VrKeyboardView View { get; private set; }
        /// <summary>The key A would press (and that is highlighted), or -1.</summary>
        public int Selected { get; private set; } = -1;

        private Action<string> _onDone;
        private Action _onCancel;
        private GazePointer _gaze;
        private float _nextLookup;
        private int _lastGazed = -1;
        private bool _selectedByPad;
        private readonly KeyNavigator _navigator = new KeyNavigator();

        private int _flashing = -1;
        private float _flashUntil;
        private bool _armed;             // false until the buttons that opened the keyboard are let go
        private bool _pinchWas;
        private int _pinchKey = -1;
        private int _heldKey = -1;       // a repeating key held with A or a pinch
        private bool _heldByPinch;
        private KeyRepeat _heldRepeat, _xRepeat, _backRepeat, _dpadRepeat;

        private InputKeyboard _typing;
        private Action<char> _onText;
        private char _highSurrogate;

        public void Open(KeyboardSession session, Action<string> onDone, Action onCancel)
        {
            var oldCancel = Session != null ? _onCancel : null;
            Session = session;
            _onDone = onDone;
            _onCancel = onCancel;
            if (View == null)
            {
                var go = new GameObject("KeyboardView");
                go.transform.SetParent(transform, false);
                View = go.AddComponent<VrKeyboardView>();
                View.Build();
            }
            View.gameObject.SetActive(true);
            View.Show(session);
            Place();

            Selected = _lastGazed = _flashing = _pinchKey = _heldKey = -1;
            _selectedByPad = false;
            _armed = false;
            _pinchWas = true;
            _highSurrogate = '\0';
            _navigator.Reset();
            View.Paint(session, -1, -1);
            UiInput.EnsureExists(); // reads the pinch
            TakeController();
            Listen();
            Run(oldCancel);
        }

        public void Cancel()
        {
            if (Session == null) return;
            var cancel = _onCancel;
            Shut();
            Run(cancel);
        }

        private void Done()
        {
            var done = _onDone;
            string text = Session.Buffer.Text;
            Shut();
            if (done != null) Run(() => done(text));
        }

        private static void Run(Action a)
        {
            if (a == null) return;
            try { a(); }
            catch (Exception e) { Debug.LogWarning("Keyboard callback failed: " + e.GetType().Name); } // never the text
        }

        // The controller stays taken until the buttons are released, see Update.
        private void Shut()
        {
            Session = null;
            _onDone = null;
            _onCancel = null;
            Unlisten();
            if (View != null) View.gameObject.SetActive(false);
        }

        /// <summary>A key was chosen (also the tests' way in).</summary>
        public void PressKey(int index)
        {
            if (Session == null || index < 0 || index >= View.Keys.Count) return;
            KeyDef key = View.Keys[index].Def;
            _flashing = index;
            _flashUntil = Time.unscaledTime + FlashSeconds;
            switch (key.Type)
            {
                case KeyType.Done: Done(); return;
                case KeyType.Cancel: Cancel(); return;
                case KeyType.Paste: Session.Type(GUIUtility.systemCopyBuffer); break;
                default:
                    KeyboardPage page = Session.Page;
                    if (Session.Press(key))
                    {
                        View.Show(Session);
                        if (Session.Page != page) { Selected = -1; _flashing = -1; _navigator.Reset(); _lastGazed = -1; }
                    }
                    break;
            }
            if (Session != null) View.ShowText(Session); // a live-typing callback may have closed the keyboard
        }

        private void Update() { RunUpdate(Time.unscaledTime); }

        /// <summary>One frame. Public so an EditMode test can drive it.</summary>
        public void RunUpdate(float now)
        {
            var pad = Gamepad.current;
            if (Session == null)
            {
                if (ControllerModal.IsOwnedBy(this) && !AnyHeld(pad)) ReleaseController();
                return;
            }
            // A PC game is on screen: hide and hand the controller back, keep what was typed.
            if (PcPicture.Shown)
            {
                if (View.gameObject.activeSelf)
                {
                    View.gameObject.SetActive(false);
                    ReleaseController();
                    _heldKey = _pinchKey = -1;
                }
                return;
            }
            if (!View.gameObject.activeSelf)
            {
                View.gameObject.SetActive(true);
                Place();
                TakeController();
                _armed = false;
                _pinchWas = true;
            }
            if (InputKeyboard.current != _typing) Listen();

            if (_gaze == null && now >= _nextLookup)
            {
                _nextLookup = now + 1f;
                _gaze = FindFirstObjectByType<GazePointer>();
            }
            int gazed = _gaze != null && _gaze.isActiveAndEnabled ? View.IndexOf(_gaze.CurrentTarget) : -1;
            // The last thing moved wins: looking at another key takes the selection back from the D-pad.
            if (gazed != _lastGazed)
            {
                _lastGazed = gazed;
                if (gazed >= 0) { Selected = gazed; _selectedByPad = false; _navigator.Reset(); }
                else if (!_selectedByPad) Selected = -1;
            }

            // Somebody else has the controller too (the screen is dimmed and this press only wakes it): arm again after.
            if (ControllerModal.IsOwnedByOther(this)) _armed = false;
            else if (!_armed) _armed = !AnyHeld(pad);
            if (_armed && pad != null) Pad(pad, now);
            if (Session != null) Pinch(gazed, now);
            if (Session != null) Hold(pad, gazed, now);
            if (Session != null) RealKeyboard(pad, now);
            if (Session == null) return;

            if (_flashing >= 0 && now >= _flashUntil) _flashing = -1;
            View.Paint(Session, Selected, _flashing);
        }

        private void Pad(Gamepad pad, float now)
        {
            if (pad.buttonEast.wasPressedThisFrame) { Cancel(); return; }
            if (pad.startButton.wasPressedThisFrame) { Done(); return; }

            if (pad.dpad.left.wasPressedThisFrame) { Move(NavDirection.Left); _dpadRepeat.Start(now); }
            else if (pad.dpad.right.wasPressedThisFrame) { Move(NavDirection.Right); _dpadRepeat.Start(now); }
            else if (pad.dpad.up.wasPressedThisFrame) { Move(NavDirection.Up); _dpadRepeat.Start(now); }
            else if (pad.dpad.down.wasPressedThisFrame) { Move(NavDirection.Down); _dpadRepeat.Start(now); }
            else if (pad.dpad.left.isPressed) { if (_dpadRepeat.Tick(now)) Move(NavDirection.Left); }
            else if (pad.dpad.right.isPressed) { if (_dpadRepeat.Tick(now)) Move(NavDirection.Right); }
            else if (pad.dpad.up.isPressed) { if (_dpadRepeat.Tick(now)) Move(NavDirection.Up); }
            else if (pad.dpad.down.isPressed) { if (_dpadRepeat.Tick(now)) Move(NavDirection.Down); }

            if (pad.buttonWest.wasPressedThisFrame) { _xRepeat.Start(now); Shortcut(true); }
            else if (pad.buttonWest.isPressed && _xRepeat.Tick(now)) Shortcut(true);
            if (Session != null && pad.buttonNorth.wasPressedThisFrame) Shortcut(false);

            if (Session != null && pad.buttonSouth.wasPressedThisFrame && Selected >= 0) Grab(Selected, false, now);
        }

        private void Shortcut(bool backspace)
        {
            if (backspace) Session.Backspace(); else Session.Type(" ");
            if (Session != null) View.ShowText(Session);
        }

        /// <summary>D-pad step.</summary>
        public void Move(NavDirection direction)
        {
            if (Session == null) return;
            Selected = _navigator.Move(View.Keys, Selected, direction);
            _selectedByPad = true;
        }

        private void Grab(int index, bool byPinch, float now)
        {
            bool repeats = View.Keys[index].Def.Repeats;
            PressKey(index);
            if (!repeats) return;
            _heldKey = index;
            _heldByPinch = byPinch;
            _heldRepeat.Start(now);
        }

        // A pinch clicks the key it started on when released there; repeating keys act at once and go on while held.
        private void Pinch(int gazed, float now)
        {
            bool pinch = UiInput.Instance != null && UiInput.Instance.PinchHeld;
            if (pinch && !_pinchWas)
            {
                _pinchKey = gazed;
                if (gazed >= 0 && View.Keys[gazed].Def.Repeats) { Grab(gazed, true, now); _pinchKey = -1; }
            }
            else if (!pinch && _pinchWas)
            {
                int key = _pinchKey;
                _pinchKey = -1;
                if (key >= 0 && key == gazed) PressKey(key);
            }
            _pinchWas = pinch;
        }

        private void Hold(Gamepad pad, int gazed, float now)
        {
            if (_heldKey < 0) return;
            bool held = _heldByPinch
                ? _pinchWas && gazed == _heldKey
                : pad != null && pad.buttonSouth.isPressed && Selected == _heldKey;
            if (!held) _heldKey = -1;
            else if (_heldRepeat.Tick(now)) PressKey(_heldKey);
        }

        // Typing on a real keyboard arrives through onTextInput; these are the keys that carry no text. Android can report
        // controller buttons as keys too, so they are ignored while the matching button is down.
        private void RealKeyboard(Gamepad pad, float now)
        {
            var k = _typing;
            if (k == null) return;
            bool confirmOnPad = pad != null && (pad.buttonSouth.isPressed || pad.startButton.isPressed);
            bool arrowsOnPad = pad != null && pad.dpad.IsActuated();

            if (k.escapeKey.wasPressedThisFrame) { Cancel(); return; }
            if (!confirmOnPad && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) { Done(); return; }

            bool changed = false;
            if (k.backspaceKey.wasPressedThisFrame) { _backRepeat.Start(now); Session.Backspace(); changed = true; }
            else if (k.backspaceKey.isPressed && _backRepeat.Tick(now)) { Session.Backspace(); changed = true; }
            if (!arrowsOnPad && k.leftArrowKey.wasPressedThisFrame) { Session.Press(new KeyDef(KeyType.Left)); changed = true; }
            if (!arrowsOnPad && k.rightArrowKey.wasPressedThisFrame) { Session.Press(new KeyDef(KeyType.Right)); changed = true; }
            if (changed && Session != null) View.ShowText(Session);
        }

        /// <summary>One character from a real keyboard.</summary>
        public void TextInput(char c)
        {
            if (Session == null || PcPicture.Shown || char.IsControl(c)) return;
            if (char.IsHighSurrogate(c)) { _highSurrogate = c; return; }
            string s = char.IsLowSurrogate(c) ? new string(new[] { _highSurrogate, c }) : c.ToString();
            _highSurrogate = '\0';
            Session.Type(s);
            if (Session != null) View.ShowText(Session);
        }

        private void Listen()
        {
            Unlisten();
            _typing = InputKeyboard.current;
            if (_typing == null) return;
            if (_onText == null) _onText = TextInput;
            _typing.onTextInput += _onText;
        }

        private void Unlisten()
        {
            if (_typing != null && _onText != null) _typing.onTextInput -= _onText;
            _typing = null;
        }

        private void Place()
        {
            if (_gaze == null) _gaze = FindFirstObjectByType<GazePointer>();
            Transform head = _gaze != null ? _gaze.transform : Camera.main != null ? Camera.main.transform : null;
            Vector3 position; Quaternion rotation;
            KeyboardGeometry.Pose(head != null ? head.position : Vector3.zero, head != null ? head.forward : Vector3.forward, out position, out rotation);
            View.transform.SetPositionAndRotation(position, rotation);
        }

        private void TakeController() { ControllerModal.Take(this); }

        private void ReleaseController() { ControllerModal.Release(this); }

        private static bool AnyHeld(Gamepad pad)
        {
            return pad != null && (pad.buttonSouth.isPressed || pad.buttonEast.isPressed || pad.buttonWest.isPressed ||
                                   pad.buttonNorth.isPressed || pad.startButton.isPressed || pad.dpad.IsActuated());
        }

        private void OnDestroy()
        {
            Unlisten();
            ReleaseController();
        }
    }
}
