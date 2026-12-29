using DiyVr.Core;
using DiyVr.Interaction;
using DiyVr.Keyboard;
using DiyVr.Ui;
using UnityEngine;

namespace DiyVr.AppWindows
{
    /// <summary>
    /// One window in the room: the picture, a message over it, and the bar beneath (Move, Size, Close). The object's
    /// origin is the middle of the picture, its +Z points away from the viewer. The bar also has a Keyboard button.
    /// </summary>
    public sealed class AppWindowView : MonoBehaviour
    {
        private static readonly Color Empty = new Color(0.08f, 0.08f, 0.1f, 1f);

        public int Id { get; private set; }
        public string Package { get; private set; }
        public WindowSession Session { get; private set; }
        public IWindowPicture Source { get; set; }
        public float LastUsed { get; set; }
        public float WindowWidth { get; private set; }
        public int SizeStep { get; private set; }
        public Transform Quad { get; private set; }
        public Gazeable PictureGaze { get; private set; }
        public UiPanel Bar { get; private set; }
        public UiButton MoveButton { get; private set; }
        public UiButton SizeButton { get; private set; }
        public UiButton CloseButton { get; private set; }
        public bool CloseRequested { get; private set; }
        public UiButton KeyboardButton { get; private set; }
        public bool KeyboardRequested { get; set; }
        public const float NoticeSeconds = 4f;
        private string _notice = string.Empty;
        private float _noticeUntil;
        private Material _material;
        private TextMesh _message;
        private string _shown = string.Empty;
        private string _raw;

        public static AppWindowView Create(int id, string package, string title, float now)
        {
            var go = new GameObject("AppWindow " + id);
            var v = go.AddComponent<AppWindowView>();
            v.Id = id;
            v.Package = package;
            v.Session = new WindowSession(now);
            v.LastUsed = now;
            v.Build(title);
            return v;
        }

        private void Build(string title)
        {
            gameObject.AddComponent<GazeUi>(); // a window is UI: nearest wins between windows and panels
            var quad = SimpleMesh.Create(PrimitiveType.Quad, "Picture"); // faces -Z, towards the viewer
            quad.AddComponent<MeshCollider>().sharedMesh = quad.GetComponent<MeshFilter>().sharedMesh;
            quad.transform.SetParent(transform, false);
            Quad = quad.transform;
            Shader shader = Shader.Find("DiyVr/StereoUnlit");
            _material = new Material(shader != null ? shader : Shader.Find("Sprites/Default"));
            _material.color = Empty;
            quad.GetComponent<Renderer>().sharedMaterial = _material;
            PictureGaze = quad.AddComponent<Gazeable>();
            PictureGaze.highlight = false;

            _message = UiVisuals.MakeText("Message", transform, new Vector3(0f, 0f, -0.02f), UiTheme.BodyEm, TextAnchor.MiddleCenter, Color.white);

            Bar = UiPanel.Create("WindowBar", 0.9f);
            Bar.transform.SetParent(transform, false);
            Bar.AddLabel(title, true);
            // Bar buttons are pressed by pinch through UiInput too, so they check for the keyboard themselves.
            MoveButton = Bar.AddButton("Move", null, 4, 0);
            SizeButton = Bar.AddButton("Size", () => { if (!VrKeyboard.IsOpen) CycleSize(); }, 4, 1);
            KeyboardButton = Bar.AddButton("Keyboard", () => { if (!VrKeyboard.IsOpen) KeyboardRequested = true; }, 4, 2);
            CloseButton = Bar.AddButton("Close", () => { if (!VrKeyboard.IsOpen) CloseRequested = true; }, 4, 3);
            Bar.Finish();
            SizeStep = WindowMath.DefaultSize;
            SetWidth(WindowMath.Width(SizeStep));
        }

        public void CycleSize()
        {
            SizeStep = WindowMath.NextSize(SizeStep);
            SetWidth(WindowMath.Width(SizeStep));
        }

        public void SetWidth(float width)
        {
            WindowWidth = Mathf.Clamp(width, WindowMath.Widths[0], WindowMath.Widths[WindowMath.Widths.Length - 1]);
            float h = WindowMath.Height(WindowWidth);
            Quad.localScale = new Vector3(WindowWidth, h, 1f);
            Bar.transform.localPosition = new Vector3(0f, -h * 0.5f - 0.03f, 0f);
        }

        /// <summary>A world point on the picture as a pixel of the app's screen.</summary>
        public bool MapHit(Vector3 world, out float px, out float py)
        {
            Vector3 local = transform.InverseTransformPoint(world);
            return TouchMath.PanelToDisplay(local.x, local.y, WindowWidth, WindowMath.Height(WindowWidth),
                WindowMath.PixelWidth, WindowMath.PixelHeight, out px, out py);
        }

        /// <summary>Shows a short message over the picture for a few seconds.</summary>
        public void ShowNotice(string text, float now)
        {
            _notice = text ?? string.Empty;
            _noticeUntil = now + NoticeSeconds;
        }

        public void Refresh() { Refresh(Time.unscaledTime); }

        public void Refresh(float now)
        {
            Texture picture = Source != null && Session.State == WindowState.Live ? Source.Picture : null;
            if (_material.mainTexture != picture)
            {
                _material.mainTexture = picture;
                _material.color = picture != null ? Color.white : Empty;
            }
            string message = Session.Message;
            if (message.Length == 0 && now < _noticeUntil) message = _notice;
            if (message == _raw) return;
            _raw = message;
            UiVisuals.SetText(_message, ref _shown, Wrap(message, 44));
        }

        public static string Wrap(string s, int width)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= width) return s ?? string.Empty;
            var sb = new System.Text.StringBuilder(s.Length + 8);
            int line = 0;
            foreach (string word in s.Split(' '))
            {
                if (line > 0 && line + 1 + word.Length > width) { sb.Append('\n'); line = 0; }
                else if (line > 0) { sb.Append(' '); line++; }
                sb.Append(word);
                line += word.Length;
            }
            return sb.ToString();
        }

        /// <summary>Frees the picture. Called by the manager before the object is destroyed.</summary>
        public void ReleasePicture()
        {
            if (Source != null) { Source.Release(); Source = null; }
        }

        private void OnDestroy()
        {
            ReleasePicture();
            if (_material != null) { if (Application.isPlaying) Destroy(_material); else DestroyImmediate(_material); }
        }
    }
}
