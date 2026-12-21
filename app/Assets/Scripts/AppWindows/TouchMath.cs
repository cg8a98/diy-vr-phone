using UnityEngine;

namespace DiyVr.AppWindows
{
    /// <summary>Where on the phone app's screen (pixels) a spot on the VR panel lands. Pure maths.</summary>
    public static class TouchMath
    {
        /// <summary>
        /// <paramref name="localX"/>, <paramref name="localY"/>: the hit point in the panel's own space, metres, (0,0) at the
        /// panel centre, +x right, +y up. Returns false when the point is off the panel. Pixel (0,0) is the top-left corner.
        /// </summary>
        public static bool PanelToDisplay(float localX, float localY, float panelWidth, float panelHeight, int displayW, int displayH,
            out float px, out float py)
        {
            px = py = 0f;
            if (panelWidth <= 0f || panelHeight <= 0f || displayW <= 0 || displayH <= 0) return false;
            float u = localX / panelWidth + 0.5f;
            float v = 0.5f - localY / panelHeight;
            if (u < 0f || u > 1f || v < 0f || v > 1f) return false;
            px = Mathf.Min(u * displayW, displayW - 1f);
            py = Mathf.Min(v * displayH, displayH - 1f);
            return true;
        }
    }

    /// <summary>One touch event for the shell side: action 0 down, 1 up, 2 move.</summary>
    public struct TouchOp
    {
        public int Action;
        public float X, Y;
        public TouchOp(int action, float x, float y) { Action = action; X = x; Y = y; }
    }

    /// <summary>A tap: finger down now, up after a short hold. Call <see cref="Poll"/> every frame.</summary>
    public sealed class TapGesture
    {
        public const float HoldSeconds = 0.06f;
        private bool _down;
        private float _upAt, _x, _y;

        public bool Active { get { return _down; } }

        /// <summary>Starts a tap. Returns the down event. A tap already running is finished first by the caller.</summary>
        public TouchOp Begin(float x, float y, float now)
        {
            _down = true; _x = x; _y = y; _upAt = now + HoldSeconds;
            return new TouchOp(0, x, y);
        }

        /// <summary>True (and the up event) once the hold time has passed.</summary>
        public bool Poll(float now, out TouchOp up)
        {
            up = default(TouchOp);
            if (!_down || now < _upAt) return false;
            _down = false;
            up = new TouchOp(1, _x, _y);
            return true;
        }
    }

    /// <summary>
    /// Turns the stick into a finger drag on the phone screen. Stick up scrolls up (the finger moves down, like on a phone).
    /// The finger starts at the middle of the screen, moves while the stick is held, lifts when it is released, and
    /// starts again from the middle when it would leave the screen, so scrolling can go on for ever. No allocation.
    /// </summary>
    public sealed class ScrollGesture
    {
        public const float Deadzone = 0.25f;
        public const float PixelsPerSecond = 900f;
        public const float EdgeMargin = 0.12f; // fraction of the screen height kept free at top and bottom

        private readonly TouchOp[] _ops = new TouchOp[3];
        private bool _down;
        private float _x, _y;
        private int _count;

        public bool Dragging { get { return _down; } }
        public int Count { get { return _count; } }
        public TouchOp this[int i] { get { return _ops[i]; } }

        /// <summary>Feeds one frame. Afterwards <see cref="Count"/> events (0 to 3) are ready to send, in order.</summary>
        public void Feed(float stickY, float dt, int displayW, int displayH)
        {
            _count = 0;
            if (displayW <= 0 || displayH <= 0) return;
            bool want = Mathf.Abs(stickY) > Deadzone;
            float top = displayH * EdgeMargin, bottom = displayH * (1f - EdgeMargin);
            if (!want)
            {
                if (_down) { _ops[_count++] = new TouchOp(1, _x, _y); _down = false; }
                return;
            }
            if (!_down)
            {
                _x = displayW * 0.5f; _y = displayH * 0.5f;
                _ops[_count++] = new TouchOp(0, _x, _y);
                _down = true;
                return;
            }
            float ny = _y + stickY * PixelsPerSecond * dt;
            if (ny < top || ny > bottom)
            {
                // Lift here, put the finger back in the middle for the next frame.
                _ops[_count++] = new TouchOp(1, _x, _y);
                _down = false;
                return;
            }
            _y = ny;
            _ops[_count++] = new TouchOp(2, _x, _y);
        }

        public void Cancel(int displayW, int displayH)
        {
            _count = 0;
            if (_down) { _ops[_count++] = new TouchOp(1, _x, _y); _down = false; }
        }
    }
}
