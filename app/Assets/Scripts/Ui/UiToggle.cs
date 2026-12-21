using System;
using UnityEngine;

namespace DiyVr.Ui
{
    /// <summary>A switch: label on the left, "ON" / "OFF" on the right, green when on. Selecting it flips <see cref="Value"/>.</summary>
    public sealed class UiToggle : UiElement
    {
        public event Action<bool> Changed;

        private bool _value;
        private TextMesh _state;
        private string _stateShown;

        public bool Value
        {
            get { return _value; }
            set { SetValue(value, false); }
        }

        /// <summary>Sets the value; <paramref name="notify"/> also raises <see cref="Changed"/>.</summary>
        public void SetValue(bool value, bool notify)
        {
            if (_value == value) { return; }
            _value = value;
            Redraw();
            if (notify && Changed != null) Changed(_value);
        }

        protected override float TextWidth { get { return Size.x - UiTheme.Padding * 2f - UiTheme.BodyEm * 3f; } }

        internal static UiToggle Create(Transform parent, string name, string text, bool value, Vector2 size, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var t = go.AddComponent<UiToggle>();
            t.Build(size, TextAnchor.MiddleLeft, UiTheme.BodyEm);
            t._state = UiVisuals.MakeText("State", go.transform, new Vector3(size.x * 0.5f - UiTheme.Padding, 0f, UiTheme.TextZ), UiTheme.BodyEm, TextAnchor.MiddleRight, UiTheme.OffColor);
            t._value = value;
            t.Text = text;
            t.Redraw();
            return t;
        }

        private void Redraw()
        {
            if (_state == null) return;
            UiVisuals.SetText(_state, ref _stateShown, _value ? "ON" : "OFF");
            _state.color = _value ? UiTheme.OnColor : UiTheme.OffColor;
            ApplyState();
        }

        protected override void OnActivate(Vector3 worldHit)
        {
            SetValue(!_value, true);
        }
    }
}
