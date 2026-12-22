using UnityEngine;
using UnityEngine.InputSystem;

namespace DiyVr.Movies
{
    public enum ChordCommand
    {
        None, PickFile, PlayPause, Stop, SeekBack, SeekForward, Closer, Farther, Bigger, Smaller, CycleStereo, SwapEyes
    }

    /// <summary>One frame of the controller, reduced to what the chord needs.</summary>
    public struct PadSnapshot
    {
        public bool LeftShoulder, RightShoulder, LeftTrigger, RightTrigger;
        public bool A, B, X, Y, DpadLeft, DpadRight, DpadUp, DpadDown;
    }

    /// <summary>
    /// TEMPORARY test controls (no free button exists, so none is claimed): hold BOTH shoulder buttons, then press
    /// Y pick a file, A play/pause, B stop, D-pad left/right seek 10 s, up/down distance 0.5 m (with the left trigger
    /// held: screen size 0.5 m), X change 2D/3D mode, right trigger swap eyes. The home menu replaces this later by
    /// calling the Cinema API. Pure edge logic so it can be tested.
    /// </summary>
    public sealed class CinemaChord
    {
        private PadSnapshot _prev;

        /// <summary>True while both shoulder buttons are held.</summary>
        public bool ModifierHeld { get; private set; }

        /// <summary>True while any button the chord uses is still down (as of the last <see cref="Update"/>).</summary>
        public bool CommandHeld
        {
            get { return _prev.A || _prev.B || _prev.X || _prev.Y || _prev.DpadLeft || _prev.DpadRight || _prev.DpadUp || _prev.DpadDown; }
        }

        public ChordCommand Update(PadSnapshot now)
        {
            ModifierHeld = now.LeftShoulder && now.RightShoulder;
            ChordCommand cmd = ChordCommand.None;
            if (ModifierHeld)
            {
                if (Pressed(now.Y, _prev.Y)) cmd = ChordCommand.PickFile;
                else if (Pressed(now.A, _prev.A)) cmd = ChordCommand.PlayPause;
                else if (Pressed(now.B, _prev.B)) cmd = ChordCommand.Stop;
                else if (Pressed(now.DpadLeft, _prev.DpadLeft)) cmd = ChordCommand.SeekBack;
                else if (Pressed(now.DpadRight, _prev.DpadRight)) cmd = ChordCommand.SeekForward;
                else if (Pressed(now.DpadUp, _prev.DpadUp)) cmd = now.LeftTrigger ? ChordCommand.Bigger : ChordCommand.Farther;
                else if (Pressed(now.DpadDown, _prev.DpadDown)) cmd = now.LeftTrigger ? ChordCommand.Smaller : ChordCommand.Closer;
                else if (Pressed(now.X, _prev.X)) cmd = ChordCommand.CycleStereo;
                else if (Pressed(now.RightTrigger, _prev.RightTrigger)) cmd = ChordCommand.SwapEyes;
            }
            _prev = now;
            return cmd;
        }

        private static bool Pressed(bool now, bool before) { return now && !before; }

        public static PadSnapshot Read(Gamepad pad)
        {
            if (pad == null) return default(PadSnapshot);
            return new PadSnapshot
            {
                LeftShoulder = pad.leftShoulder.isPressed,
                RightShoulder = pad.rightShoulder.isPressed,
                LeftTrigger = pad.leftTrigger.isPressed,
                RightTrigger = pad.rightTrigger.isPressed,
                A = pad.buttonSouth.isPressed,
                B = pad.buttonEast.isPressed,
                X = pad.buttonWest.isPressed,
                Y = pad.buttonNorth.isPressed,
                DpadLeft = pad.dpad.left.isPressed,
                DpadRight = pad.dpad.right.isPressed,
                DpadUp = pad.dpad.up.isPressed,
                DpadDown = pad.dpad.down.isPressed
            };
        }
    }
}
