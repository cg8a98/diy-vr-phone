using System.Collections.Generic;
using DiyVr.Interaction;
using DiyVr.Ui;
using UnityEngine;

namespace DiyVr.Keyboard
{
    /// <summary>
    /// Draws the keyboard with the pieces of the UI kit. All keys share a handful of materials (one per state) and are
    /// re-used when the page changes; a highlight only swaps a material, so nothing is allocated per frame.
    /// </summary>
    public sealed class VrKeyboardView : MonoBehaviour
    {
        public const float CharEm = 0.055f;
        public const float WordEm = 0.036f;
        private const float FieldEm = 0.05f;

        private sealed class Key
        {
            public GameObject Root;
            public Gazeable Gaze;
            public BoxCollider Collider;
            public Transform Face;
            public MeshRenderer Renderer;
            public TextMesh Text;
            public string Shown;
        }

        private readonly List<Key> _pool = new List<Key>();
        private Material _face, _highlight, _pressed, _active, _panel, _field;
        private TextMesh _title, _text;
        private string _titleShown, _textShown;
        private Transform _fieldQuad;

        public List<PlacedKey> Keys { get; private set; }
        public int MaterialCount { get { return 6; } }
        public TextMesh FieldText { get { return _text; } }

        public void Build()
        {
            Keys = new List<PlacedKey>();
            _panel = NewMaterial(UiTheme.PanelColor);
            _field = NewMaterial(Color.black);
            _face = NewMaterial(UiTheme.FaceColor);
            _highlight = NewMaterial(UiTheme.FaceGazed);
            _pressed = NewMaterial(UiTheme.FacePressed);
            _active = NewMaterial(new Color(0.45f, 0.35f, 0.05f, 1f));

            var size = new Vector2(KeyboardGeometry.Width, KeyboardGeometry.Height);
            Quad("Background", transform, size, Vector3.zero, _panel);
            gameObject.AddComponent<DiyVr.Interaction.GazeUi>();
            var box = gameObject.AddComponent<BoxCollider>(); // nothing behind the keyboard can be targeted through it
            box.size = new Vector3(size.x, size.y, UiTheme.ColliderDepth * 0.5f);

            _title = UiVisuals.MakeText("Title", transform, new Vector3(0f, KeyboardGeometry.TitleY, UiTheme.TextZ), WordEm * 1.2f, TextAnchor.MiddleCenter, UiTheme.HeaderText);
            _fieldQuad = Quad("Field", transform, Vector2.one, Vector3.zero, _field).transform;
            _text = UiVisuals.MakeText("FieldText", transform, Vector3.zero, FieldEm, TextAnchor.MiddleLeft, UiTheme.TextColor);
        }

        /// <summary>Lays out the keys of the session's current page and writes their labels.</summary>
        public void Show(KeyboardSession session)
        {
            Keys = KeyboardGeometry.Place(KeyboardLayouts.Rows(session.Options.Layout, session.Page, session.Options.Password));
            while (_pool.Count < Keys.Count) _pool.Add(NewKey(_pool.Count));
            for (int i = 0; i < _pool.Count; i++)
            {
                Key k = _pool[i];
                bool used = i < Keys.Count;
                k.Root.SetActive(used);
                if (!used) continue;
                Rect r = Keys[i].Rect;
                k.Root.transform.localPosition = new Vector3(r.center.x, r.center.y, UiTheme.FaceZ);
                k.Face.localScale = new Vector3(r.width, r.height, 1f);
                k.Collider.size = new Vector3(r.width, r.height, UiTheme.ColliderDepth);
                string label = Label(session, Keys[i].Def);
                float em = label.Length <= 1 ? CharEm : Mathf.Min(WordEm, (r.width - 0.008f) / (label.Length * UiTheme.GlyphWidthFactor));
                k.Text.characterSize = UiTheme.CharacterSize(em);
                UiVisuals.SetText(k.Text, ref k.Shown, label);
            }

            Rect f = KeyboardGeometry.Field(Keys);
            _fieldQuad.localPosition = new Vector3(f.center.x, f.center.y, UiTheme.FaceZ);
            _fieldQuad.localScale = new Vector3(f.width, f.height, 1f);
            _text.transform.localPosition = new Vector3(f.xMin + 0.015f, f.center.y, UiTheme.TextZ);
            UiVisuals.SetText(_title, ref _titleShown, UiTextFit.Fit(session.Title, UiTextFit.MaxChars(KeyboardGeometry.Width, WordEm * 1.2f)));
            ShowText(session);
        }

        public void ShowText(KeyboardSession session)
        {
            float width = KeyboardGeometry.Field(Keys).width - 0.03f;
            UiVisuals.SetText(_text, ref _textShown, session.Buffer.Display(session.Masked, UiTextFit.MaxChars(width, FieldEm)));
        }

        /// <summary>The key the gaze target belongs to, or -1.</summary>
        public int IndexOf(Gazeable target)
        {
            if (target == null) return -1;
            for (int i = 0; i < Keys.Count; i++)
                if (ReferenceEquals(_pool[i].Gaze, target)) return i;
            return -1;
        }

        public Gazeable GazeOf(int index) { return _pool[index].Gaze; }
        public MeshRenderer RendererOf(int index) { return _pool[index].Renderer; }
        public TextMesh TextOf(int index) { return _pool[index].Text; }

        /// <summary>Colours the keys: selected, just pressed, or switched on (shift, show).</summary>
        public void Paint(KeyboardSession session, int selected, int flashing)
        {
            for (int i = 0; i < Keys.Count; i++)
            {
                KeyType t = Keys[i].Def.Type;
                Material m = i == flashing ? _pressed
                    : i == selected ? _highlight
                    : (t == KeyType.Shift && session.Shift != ShiftState.Off) || (t == KeyType.Show && session.ShowPassword) || t == KeyType.Done ? _active
                    : _face;
                if (_pool[i].Renderer.sharedMaterial != m) _pool[i].Renderer.sharedMaterial = m;
            }
        }

        public static string Label(KeyboardSession session, KeyDef key)
        {
            switch (key.Type)
            {
                case KeyType.Char: return session.CharOf(key);
                case KeyType.Shift: return session.Shift == ShiftState.Off ? "shift" : session.Shift == ShiftState.Once ? "Shift" : "CAPS";
                case KeyType.Backspace: return "del";
                case KeyType.Space: return "space";
                case KeyType.Left: return "<";
                case KeyType.Right: return ">";
                case KeyType.Clear: return "clear";
                case KeyType.Paste: return "paste";
                case KeyType.Show: return session.ShowPassword ? "hide" : "show";
                case KeyType.Done: return "done";
                case KeyType.Cancel: return "cancel";
                case KeyType.Symbols: return "#+=";
                case KeyType.Accents: return "\u00e1\u00f1\u00fc"; // áñü
                default: return "abc";
            }
        }

        private Key NewKey(int index)
        {
            var k = new Key { Root = new GameObject("Key " + index) };
            k.Root.transform.SetParent(transform, false);
            var face = Quad("Face", k.Root.transform, Vector2.one, Vector3.zero, _face);
            k.Face = face.transform;
            k.Renderer = face;
            k.Text = UiVisuals.MakeText("Label", k.Root.transform, new Vector3(0f, 0f, UiTheme.TextZ - UiTheme.FaceZ), CharEm, TextAnchor.MiddleCenter, UiTheme.TextColor);
            k.Collider = k.Root.AddComponent<BoxCollider>();
            k.Gaze = k.Root.AddComponent<Gazeable>();
            k.Gaze.highlight = false;
            return k;
        }

        private static Material NewMaterial(Color color)
        {
            var m = new Material(UiVisuals.QuadMaterial) { name = "KeyboardMat" };
            m.color = color;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            return m;
        }

        private static MeshRenderer Quad(string name, Transform parent, Vector2 size, Vector3 pos, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = UiVisuals.QuadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return mr;
        }

        private void OnDestroy()
        {
            Material[] all = { _face, _highlight, _pressed, _active, _panel, _field };
            foreach (var m in all)
            {
                if (m == null) continue;
                if (Application.isPlaying) Destroy(m); else DestroyImmediate(m);
            }
        }
    }
}
