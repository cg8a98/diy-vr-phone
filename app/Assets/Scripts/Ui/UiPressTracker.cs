using UnityEngine;

namespace DiyVr.Ui
{
    /// <summary>
    /// Pinch press logic, pure and generic so it can be tested without Unity objects. A pinch "presses" whatever the gaze is
    /// on at the moment the pinch STARTS. If the hand then moves further than <see cref="DragThreshold"/> the press becomes a
    /// drag (it scrolls a list or moves a slider) and never clicks. If the pinch ends without a drag it clicks the pressed
    /// target, but only when the gaze is still on it (looking away before releasing cancels).
    /// </summary>
    public sealed class UiPressTracker<T> where T : class
    {
        /// <summary>Hand travel (metres at the panel) before a press counts as a drag.</summary>
        public const float DragThreshold = 0.04f;

        public T Pressed { get; private set; }
        public bool Dragging { get; private set; }
        public bool IsPressing { get { return _active; } }

        private bool _active;
        private float _startY;
        private float _lastY;

        /// <summary>The pinch started while the gaze was on <paramref name="target"/> (null = on nothing; then the press does nothing).</summary>
        public void Begin(T target, float handY)
        {
            _active = true;
            Pressed = target;
            Dragging = false;
            _startY = handY;
            _lastY = handY;
        }

        /// <summary>
        /// The pinch is held and the hand is at <paramref name="handY"/> (metres at the panel, up positive). Returns how far the
        /// hand moved since the last call once the press is a drag, else 0.
        /// </summary>
        public float Move(float handY)
        {
            if (!_active || Pressed == null) return 0f;
            if (!Dragging)
            {
                if (Mathf.Abs(handY - _startY) < DragThreshold) { _lastY = handY; return 0f; }
                Dragging = true;
                _lastY = _startY; // the first drag step includes the distance already travelled
            }
            float d = handY - _lastY;
            _lastY = handY;
            return d;
        }

        /// <summary>The pinch ended. Returns the target to click (see class comment), or null.</summary>
        public T End(T gazeTarget)
        {
            T result = null;
            if (_active && !Dragging && Pressed != null && ReferenceEquals(Pressed, gazeTarget)) result = Pressed;
            Cancel();
            return result;
        }

        /// <summary>Forget the press (hand lost, panel closed).</summary>
        public void Cancel()
        {
            _active = false;
            Pressed = null;
            Dragging = false;
        }
    }
}
