using System;
using DiyVr.Interaction;
using UnityEngine;

namespace DiyVr.Ui
{
    /// <summary>
    /// Base of everything that can be looked at and selected: a flat face, a bright outline while gazed at, one main text, a
    /// box collider and a <see cref="Gazeable"/> (so the existing gaze pointer targets it). Selecting works through
    /// <see cref="Activate"/>, called by <see cref="UiInput"/> for controller A or a pinch. Subclasses override <see cref="OnActivate"/>.
    /// </summary>
    public abstract class UiElement : MonoBehaviour
    {
        private const float FlashSeconds = 0.18f;

        public Vector2 Size { get; private set; }
        public UiPanel Owner { get; internal set; }
        /// <summary>The list this element is a row of, or null.</summary>
        public UiList List { get; internal set; }
        public Gazeable Gaze { get; private set; }
        public bool IsGazed { get; private set; }
        /// <summary>True when a pinch drag on this element should be forwarded to <see cref="Drag"/> (sliders; list rows use their list).</summary>
        public virtual bool CanDrag { get { return false; } }

        /// <summary>Raised after every selection (A or pinch), after <see cref="OnActivate"/>.</summary>
        public event Action<UiElement> Activated;

        private bool _interactable = true;
        private float _flashUntil;
        private MeshRenderer _face;
        private MeshRenderer _outline;
        private BoxCollider _collider;
        private TextMesh _text;
        private string _shown;
        private string _full = string.Empty;
        private float _em = UiTheme.BodyEm;
        private float _textInset = UiTheme.Padding;

        public string Text
        {
            get { return _full; }
            set { _full = value ?? string.Empty; RefitText(); }
        }

        public bool Interactable
        {
            get { return _interactable; }
            set { if (_interactable == value) return; _interactable = value; ApplyState(); }
        }

        /// <summary>The main text object (tests and subclasses).</summary>
        public TextMesh MainText { get { return _text; } }
        public MeshRenderer Face { get { return _face; } }
        public MeshRenderer Outline { get { return _outline; } }
        public BoxCollider Collider { get { return _collider; } }

        /// <summary>Builds the visuals. Call once, right after AddComponent.</summary>
        protected void Build(Vector2 size, TextAnchor anchor, float em)
        {
            Size = size;
            _em = em;
            enabled = false; // Update only runs while the press flash is showing

            var t = transform;
            _outline = UiVisuals.MakeQuad("Outline", t, size + Vector2.one * (UiTheme.OutlineThickness * 2f), new Vector3(0f, 0f, UiTheme.OutlineZ), UiTheme.OutlineColor);
            _outline.gameObject.SetActive(false);
            _face = UiVisuals.MakeQuad("Face", t, size, new Vector3(0f, 0f, UiTheme.FaceZ), UiTheme.FaceColor);

            float x = 0f;
            if (anchor == TextAnchor.MiddleLeft) x = -size.x * 0.5f + _textInset;
            else if (anchor == TextAnchor.MiddleRight) x = size.x * 0.5f - _textInset;
            _text = UiVisuals.MakeText("Text", t, new Vector3(x, 0f, UiTheme.TextZ), em, anchor, UiTheme.TextColor);

            _collider = gameObject.AddComponent<BoxCollider>();
            _collider.size = new Vector3(size.x, size.y, UiTheme.ColliderDepth);
            _collider.center = new Vector3(0f, 0f, UiTheme.FaceZ);

            gameObject.AddComponent<GazeUi>();
            Gaze = gameObject.AddComponent<Gazeable>();
            Gaze.highlight = false; // this class draws its own feedback (the Gazeable tint would also tint the text)
            Gaze.GazeEntered += OnGazeEntered;
            Gaze.GazeExited += OnGazeExited;
            ApplyState();
        }

        /// <summary>The element was selected (controller A, or a pinch released on it). <paramref name="worldHit"/> is where the gaze ray hit.</summary>
        public void Activate(Vector3 worldHit)
        {
            if (!_interactable || !gameObject.activeInHierarchy) return;
            Flash();
            OnActivate(worldHit);
            if (Activated != null) Activated(this);
        }

        /// <summary>A pinch is being dragged on this element (only when <see cref="CanDrag"/>).</summary>
        public virtual void Drag(Vector3 worldHit, float deltaMetres) { }

        protected virtual void OnActivate(Vector3 worldHit) { }

        /// <summary>Colour of the face when nothing special is going on. Subclasses may change it (a toggle that is on).</summary>
        protected virtual Color RestFace { get { return UiTheme.FaceColor; } }
        protected virtual Color DisabledFace { get { return UiTheme.FaceDisabled; } }
        protected virtual Color TextFor(bool interactable) { return interactable ? UiTheme.TextColor : UiTheme.TextDisabled; }

        /// <summary>Redraws colours after a subclass changed its own state.</summary>
        protected void ApplyState()
        {
            if (_face == null) return;
            Color face;
            if (!_interactable) face = DisabledFace;
            else if (Time.unscaledTime < _flashUntil) face = UiTheme.FacePressed;
            else if (IsGazed) face = UiTheme.FaceGazed;
            else face = RestFace;
            UiVisuals.SetColor(_face, face);
            bool outline = _interactable && IsGazed;
            if (_outline.gameObject.activeSelf != outline) _outline.gameObject.SetActive(outline);
            if (_text != null) _text.color = (Time.unscaledTime < _flashUntil && _interactable) ? Color.black : TextFor(_interactable);
            if (_collider != null) _collider.enabled = _interactable;
        }

        /// <summary>Space (metres) the text may use.</summary>
        protected virtual float TextWidth { get { return Size.x - _textInset * 2f; } }

        protected void RefitText()
        {
            if (_text == null) return;
            UiVisuals.SetText(_text, ref _shown, UiTextFit.Fit(_full, UiTextFit.MaxChars(TextWidth, _em)));
        }

        /// <summary>Shows the pressed colour briefly.</summary>
        public void Flash()
        {
            _flashUntil = Time.unscaledTime + FlashSeconds;
            enabled = true;
            ApplyState();
        }

        private void Update()
        {
            if (Time.unscaledTime < _flashUntil) return;
            enabled = false;
            ApplyState();
        }

        private void OnGazeEntered(Gazeable g) { IsGazed = true; ApplyState(); }
        private void OnGazeExited(Gazeable g) { IsGazed = false; ApplyState(); }

        private void OnDestroy()
        {
            if (Gaze != null)
            {
                Gaze.GazeEntered -= OnGazeEntered;
                Gaze.GazeExited -= OnGazeExited;
            }
        }
    }
}
