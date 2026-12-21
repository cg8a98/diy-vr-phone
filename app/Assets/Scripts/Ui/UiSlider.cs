using System;
using UnityEngine;

namespace DiyVr.Ui
{
    /// <summary>
    /// A value between <see cref="Min"/> and <see cref="Max"/> in steps of <see cref="Step"/>: a label, a [-] button, a track
    /// and a [+] button. Look at the track and select to jump there, pinch and drag along it to slide, or use [-] / [+].
    /// </summary>
    public sealed class UiSlider : MonoBehaviour
    {
        public event Action<float> Changed;

        public float Min { get; private set; }
        public float Max { get; private set; }
        public float Step { get; private set; }
        public UiLabel Label { get; private set; }
        public UiButton Minus { get; private set; }
        public UiButton Plus { get; private set; }
        public UiSliderTrack Track { get; private set; }

        private float _value;

        public float Value
        {
            get { return _value; }
            set { SetValue(value, false); }
        }

        /// <summary>Pure: clamps to the range and snaps to the step grid. A NaN returns <paramref name="min"/>.</summary>
        public static float Snap(float value, float min, float max, float step)
        {
            if (float.IsNaN(value) || max <= min) return min;
            float v = Mathf.Clamp(value, min, max);
            if (step > 0f) v = min + Mathf.Round((v - min) / step) * step;
            return Mathf.Clamp(v, min, max);
        }

        /// <summary>Position along the track (0 left .. 1 right) as a value.</summary>
        public static float FromFraction(float fraction, float min, float max, float step)
        {
            return Snap(min + Mathf.Clamp01(fraction) * (max - min), min, max, step);
        }

        public float Fraction { get { return Max > Min ? Mathf.Clamp01((_value - Min) / (Max - Min)) : 0f; } }

        public void SetValue(float value, bool notify)
        {
            float v = Snap(value, Min, Max, Step);
            if (Mathf.Approximately(v, _value)) return;
            _value = v;
            Track.Redraw();
            if (notify && Changed != null) Changed(_value);
        }

        internal static UiSlider Create(Transform parent, float width, string text, float min, float max, float step, float value, Vector3 localPos)
        {
            var go = new GameObject("Slider " + text);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var s = go.AddComponent<UiSlider>();
            s.Min = min; s.Max = max; s.Step = step;
            float h = UiTheme.RowHeight;
            float labelW = width * 0.30f;
            float btnW = h; // square
            float trackW = width - labelW - btnW * 2f - UiTheme.Gap * 3f;

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(go.transform, false);
            // The label's text is anchored at its left edge; the object sits in the middle of the label area.
            labelGo.transform.localPosition = new Vector3(-width * 0.5f + UiTheme.Padding * 0.5f + (labelW - UiTheme.Padding) * 0.5f, 0f, 0f);
            s.Label = labelGo.AddComponent<UiLabel>();
            s.Label.Build(labelW - UiTheme.Padding, UiTheme.BodyEm, TextAnchor.MiddleLeft, UiTheme.TextColor);
            s.Label.Text = text;

            float x = -width * 0.5f + labelW + UiTheme.Gap + btnW * 0.5f;
            s.Minus = UiButton.Create(go.transform, "Minus", "-", new Vector2(btnW, h), new Vector3(x, 0f, 0f));
            x += btnW * 0.5f + UiTheme.Gap + trackW * 0.5f;
            s.Track = UiSliderTrack.Create(go.transform, s, new Vector2(trackW, h), new Vector3(x, 0f, 0f));
            x += trackW * 0.5f + UiTheme.Gap + btnW * 0.5f;
            s.Plus = UiButton.Create(go.transform, "Plus", "+", new Vector2(btnW, h), new Vector3(x, 0f, 0f));

            s.Minus.Clicked += () => s.SetValue(s._value - s.Step, true);
            s.Plus.Clicked += () => s.SetValue(s._value + s.Step, true);
            s._value = Snap(value, min, max, step);
            s.Track.Redraw();
            return s;
        }
    }

    /// <summary>The bar of a <see cref="UiSlider"/>: shows the fill and the value, and sets the value from where you look.</summary>
    public sealed class UiSliderTrack : UiElement
    {
        private UiSlider _slider;
        private MeshRenderer _fill;
        private string _valueShown;

        public override bool CanDrag { get { return true; } }
        protected override Color RestFace { get { return UiTheme.TrackColor; } }

        internal static UiSliderTrack Create(Transform parent, UiSlider slider, Vector2 size, Vector3 localPos)
        {
            var go = new GameObject("Track");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var t = go.AddComponent<UiSliderTrack>();
            t._slider = slider;
            t.Build(size, TextAnchor.MiddleCenter, UiTheme.BodyEm);
            t._fill = UiVisuals.MakeQuad("Fill", go.transform, new Vector2(size.x, size.y * 0.5f), new Vector3(0f, 0f, UiTheme.FaceZ + (UiTheme.TextZ - UiTheme.FaceZ) * 0.5f), UiTheme.FillColor);
            return t;
        }

        /// <summary>Moves the fill and rewrites the number.</summary>
        public void Redraw()
        {
            if (_fill == null) return;
            float w = Size.x * _slider.Fraction;
            var tr = _fill.transform;
            tr.localScale = new Vector3(Mathf.Max(w, 0.0001f), Size.y * 0.5f, 1f);
            tr.localPosition = new Vector3(-Size.x * 0.5f + w * 0.5f, 0f, tr.localPosition.z);
            string s = _slider.Step >= 1f ? _slider.Value.ToString("0") : _slider.Value.ToString(_slider.Step >= 0.1f ? "0.0" : "0.00");
            UiVisuals.SetText(MainText, ref _valueShown, s);
        }

        protected override void OnActivate(Vector3 worldHit) { SetFromWorld(worldHit); }
        public override void Drag(Vector3 worldHit, float deltaMetres) { SetFromWorld(worldHit); }

        private void SetFromWorld(Vector3 worldHit)
        {
            float x = transform.InverseTransformPoint(worldHit).x;
            _slider.SetValue(UiSlider.FromFraction(x / Size.x + 0.5f, _slider.Min, _slider.Max, _slider.Step), true);
        }
    }
}
