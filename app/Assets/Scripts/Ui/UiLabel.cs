using UnityEngine;

namespace DiyVr.Ui
{
    /// <summary>Plain text in a panel. Not selectable.</summary>
    public sealed class UiLabel : MonoBehaviour
    {
        private TextMesh _text;
        private string _shown;
        private string _full = string.Empty;
        private float _width;
        private float _em;

        public TextMesh MainText { get { return _text; } }

        public string Text
        {
            get { return _full; }
            set { _full = value ?? string.Empty; UiVisuals.SetText(_text, ref _shown, UiTextFit.Fit(_full, UiTextFit.MaxChars(_width, _em))); }
        }

        public Color Color { get { return _text.color; } set { _text.color = value; } }

        internal void Build(float width, float em, TextAnchor anchor, Color color)
        {
            _width = width;
            _em = em;
            float x = anchor == TextAnchor.MiddleLeft ? -width * 0.5f : anchor == TextAnchor.MiddleRight ? width * 0.5f : 0f;
            _text = UiVisuals.MakeText("Text", transform, new Vector3(x, 0f, UiTheme.TextZ), em, anchor, color);
        }
    }
}
