using System.Collections.Generic;
using DiyVr.Diagnostics;
using DiyVr.Home;
using DiyVr.Passthrough;
using DiyVr.Stereo;
using DiyVr.Stereo.LensTool;
using DiyVr.Tracking;
using DiyVr.Ui;
using DiyVr.Updater;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiyVr.App
{
    /// <summary>
    /// Xbox (or any standard) Bluetooth controller for the lens tool and the toggles. Reads Gamepad.current,
    /// hands the buttons to <see cref="GamepadMapper"/> and runs the actions it returns. A controller is not a
    /// touch gesture, so this does not go through GestureArbiter.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GamepadControls : MonoBehaviour
    {
        public LensToolController lens;
        public PassthroughController passthrough;
        public DebugOverlay overlay;
        public StereoTestContent testContent;

        /// <summary>Calls LensToolController.Adjust this many times for LB/RB.</summary>
        public const int BigStep = 10;

        private PlaneDebugView _planes;
        private GamepadButtons _latched; // buttons pressed while hidden stay hidden until they are let go
        private readonly GamepadMapper _mapper = new GamepadMapper();
        private readonly List<GamepadAction> _actions = new List<GamepadAction>(8);

        private void Update()
        {
            var pad = Gamepad.current;
            if (pad == null) return;

            var b = new GamepadButtons
            {
                Y = pad.buttonNorth.isPressed,
                A = pad.buttonSouth.isPressed,
                B = pad.buttonEast.isPressed,
                X = pad.buttonWest.isPressed,
                View = pad.selectButton.isPressed,
                DpadUp = pad.dpad.up.isPressed,
                DpadDown = pad.dpad.down.isPressed,
                DpadLeft = pad.dpad.left.isPressed,
                DpadRight = pad.dpad.right.isPressed,
                LeftShoulder = pad.leftShoulder.isPressed,
                RightShoulder = pad.rightShoulder.isPressed,
                RightStick = pad.rightStickButton.isPressed,
                Start = pad.startButton.isPressed,
            };

            // The update prompt owns A (install) and B (later) while it is showing; hide them from the mapper.
            // A feature that owns the controller (scan align, keyboard...) hides every button; see MaskOwned.
            bool modal = global::DiyVr.Core.ControllerModal.IsOpen;
            GamepadButtons raw = b;
            b = MaskOwned(b);
            // The home menu owns A (select) and B (back) while it is open, and A also belongs to any UI element the gaze is on
            // (otherwise selecting a button would also place a cube). The head tracking and everything else keep running.
            bool prompt = UpdatePrompt.IsOpen || modal || HomeMenu.IsOpen || UiInput.GazeOnUi
                          || global::DiyVr.Core.ActionClaim.Claimed;
            if (prompt) { b.A = false; b.B = false; }
            if (HomeMenu.IsOpen) b = MaskLensTool(b, lens != null && lens.IsOpen);
            // Closing the prompt, the menu, align mode... must not turn a button that is still down into a new press.
            b = Latch(raw, b, ref _latched);

            _actions.Clear();
            _mapper.Update(b, lens != null && lens.IsOpen, Time.unscaledDeltaTime, _actions);
            for (int i = 0; i < _actions.Count; i++) Run(_actions[i]);
        }

        /// <summary>
        /// Hides the buttons from the app's own actions while another feature owns the controller. START (home menu)
        /// stays when every owner is one that leaves it alone (an app window).
        /// </summary>
        public static GamepadButtons MaskOwned(GamepadButtons b)
        {
            if (!global::DiyVr.Core.ControllerModal.IsOpen) return b;
            var masked = default(GamepadButtons);
            if (!global::DiyVr.Core.ControllerModal.BlocksHomeMenu) masked.Start = b.Start;
            return masked;
        }

        /// <summary>
        /// While the home menu is open: Y does not open the lens tool, and a lens tool that is open (and hidden
        /// behind the menu) gets no D-pad or shoulder presses, so nothing changes that cannot be seen.
        /// </summary>
        public static GamepadButtons MaskLensTool(GamepadButtons b, bool lensOpen)
        {
            b.Y = false;
            if (lensOpen) b.DpadUp = b.DpadDown = b.DpadLeft = b.DpadRight = b.LeftShoulder = b.RightShoulder = false;
            return b;
        }

        /// <summary>
        /// A button that was down while hidden (in <paramref name="raw"/> but not in <paramref name="shown"/>) stays
        /// hidden until it is let go.
        /// </summary>
        public static GamepadButtons Latch(GamepadButtons raw, GamepadButtons shown, ref GamepadButtons latched)
        {
            var o = default(GamepadButtons);
            o.Y = One(raw.Y, shown.Y, ref latched.Y);
            o.A = One(raw.A, shown.A, ref latched.A);
            o.B = One(raw.B, shown.B, ref latched.B);
            o.X = One(raw.X, shown.X, ref latched.X);
            o.View = One(raw.View, shown.View, ref latched.View);
            o.DpadUp = One(raw.DpadUp, shown.DpadUp, ref latched.DpadUp);
            o.DpadDown = One(raw.DpadDown, shown.DpadDown, ref latched.DpadDown);
            o.DpadLeft = One(raw.DpadLeft, shown.DpadLeft, ref latched.DpadLeft);
            o.DpadRight = One(raw.DpadRight, shown.DpadRight, ref latched.DpadRight);
            o.LeftShoulder = One(raw.LeftShoulder, shown.LeftShoulder, ref latched.LeftShoulder);
            o.RightShoulder = One(raw.RightShoulder, shown.RightShoulder, ref latched.RightShoulder);
            o.RightStick = One(raw.RightStick, shown.RightStick, ref latched.RightStick);
            o.Start = One(raw.Start, shown.Start, ref latched.Start);
            return o;
        }

        private static bool One(bool raw, bool shown, ref bool latched)
        {
            latched = raw && (latched || !shown);
            return shown && !latched;
        }

        private void Run(GamepadAction a)
        {
            switch (a)
            {
                case GamepadAction.ToggleLensTool:
                    if (lens != null) { if (lens.IsOpen) lens.Close(); else lens.Open(); }
                    break;
                case GamepadAction.CloseLensTool: if (lens != null) lens.Close(); break;
                case GamepadAction.SelectPrevious: if (lens != null) lens.SelectPrevious(); break;
                case GamepadAction.SelectNext: if (lens != null) lens.SelectNext(); break;
                case GamepadAction.AdjustDown: if (lens != null) lens.Adjust(-1); break;
                case GamepadAction.AdjustUp: if (lens != null) lens.Adjust(1); break;
                case GamepadAction.AdjustDownBig: if (lens != null) for (int i = 0, n = lens.SelectedRow == 0 ? 1 : BigStep; i < n; i++) lens.Adjust(-1); break;
                case GamepadAction.AdjustUpBig: if (lens != null) for (int i = 0, n = lens.SelectedRow == 0 ? 1 : BigStep; i < n; i++) lens.Adjust(1); break;
                case GamepadAction.Save: if (lens != null) lens.Save(); break;
                case GamepadAction.PlaceCube: if (testContent != null) testContent.PlaceCubeInFront(); break;
                case GamepadAction.TogglePassthrough: if (passthrough != null) passthrough.Toggle(); break;
                case GamepadAction.ToggleOverlay: if (overlay != null) overlay.Toggle(); break;
                case GamepadAction.ToggleMenu: HomeMenu.RequestToggle(); break;
                case GamepadAction.TogglePlanes:
                    if (_planes == null) _planes = FindFirstObjectByType<PlaneDebugView>();
                    if (_planes != null) _planes.Toggle();
                    break;
            }
        }
    }
}
