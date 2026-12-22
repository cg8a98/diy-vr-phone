using UnityEngine;
using UnityEngine.Rendering;

namespace DiyVr.Movies
{
    /// <summary>
    /// The virtual cinema screen: one curved or flat mesh in front of the viewer, a subtitle line at the screen plane, and
    /// the hook that tells the shader which eye is being drawn. Each eye camera of <see cref="DiyVr.Stereo.StereoRig"/>
    /// renders the mesh once; just before each one a shader global says "left" or "right" and the shader picks that
    /// eye's part of the video frame.
    /// </summary>
    public sealed class CinemaScreen : MonoBehaviour
    {
        public const string ShaderName = "DiyVr/CinemaScreen";
        public const string EyeGlobal = "_DiyVrCinemaEye";
        private static readonly int EyeId = Shader.PropertyToID(EyeGlobal);
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int UvLeftId = Shader.PropertyToID("_UvLeft");
        private static readonly int UvRightId = Shader.PropertyToID("_UvRight");

        private const int SubtitleFontSize = 64;

        private Mesh _mesh;
        private Material _material;
        private MeshFilter _filter;
        private MeshRenderer _renderer;
        private Transform _subtitleRoot;
        private TextMesh _subtitle;
        private MeshRenderer _subtitleRenderer;
        private Transform _subtitleBack;
        private Material _backMaterial;
        private DiyVr.Stereo.StereoRig _rig;
        private string _shownSubtitle = string.Empty;
        private float _naturalLine;     // height of one text line in the subtitle's own units
        private bool _calibrated;
        private float _subDistance = ScreenSettings.DefaultDistance, _subScale = 1f;

        // What the mesh was last built for.
        private float _bw = -1f, _bh, _bd, _bc;

        public Material ScreenMaterial { get { return _material; } }
        public Mesh ScreenMesh { get { return _mesh; } }
        public TextMesh SubtitleText { get { return _subtitle; } }
        public float BuiltWidth { get { return _bw; } }
        public float BuiltHeight { get { return _bh; } }

        /// <summary>Makes the screen. Returns null (and logs nothing) when the shader is missing from the build.</summary>
        public static CinemaScreen Create(Transform parent)
        {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null) return null;
            var go = new GameObject("CinemaScreen");
            if (parent != null) go.transform.SetParent(parent, false);
            var screen = go.AddComponent<CinemaScreen>();
            screen.Build(shader);
            return screen;
        }

        private void Build(Shader shader)
        {
            _mesh = new Mesh { name = "CinemaScreenMesh" };
            _mesh.MarkDynamic();
            _material = new Material(shader) { name = "CinemaScreenMaterial" };
            _filter = gameObject.AddComponent<MeshFilter>();
            _filter.sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            BuildSubtitle();
            gameObject.SetActive(false);
        }

        private void BuildSubtitle()
        {
            var root = new GameObject("Subtitle");
            root.transform.SetParent(transform, false);
            _subtitleRoot = root.transform;

            var textGo = new GameObject("SubtitleText");
            textGo.transform.SetParent(_subtitleRoot, false);
            _subtitle = textGo.AddComponent<TextMesh>();
            _subtitleRenderer = textGo.GetComponent<MeshRenderer>(); // TextMesh adds its own renderer
            _subtitle.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_subtitle.font != null) _subtitleRenderer.sharedMaterial = _subtitle.font.material;
            _subtitle.fontSize = SubtitleFontSize;
            _subtitle.characterSize = 0.1f;
            _subtitle.anchor = TextAnchor.LowerCenter; // the last line stays put when a second line appears
            _subtitle.alignment = TextAlignment.Center;
            _subtitle.color = Color.white;
            _subtitle.text = string.Empty;
            _naturalLine = SubtitleFontSize * _subtitle.characterSize * 0.1f; // estimate; measured on first use
            textGo.transform.localPosition = new Vector3(0f, 0f, -0.005f); // just in front of the backing

            var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
            back.name = "SubtitleBack";
            var collider = back.GetComponent<Collider>();
            if (collider != null) DestroyObject(collider);
            back.transform.SetParent(_subtitleRoot, false);
            _subtitleBack = back.transform;
            var shader = Shader.Find("Sprites/Default");
            _backMaterial = new Material(shader != null ? shader : Shader.Find(ShaderName));
            _backMaterial.color = new Color(0f, 0f, 0f, 0.55f);
            back.GetComponent<MeshRenderer>().sharedMaterial = _backMaterial;
            _subtitleRoot.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        }

        private float _nextRigLookup;

        private void OnBeginCamera(ScriptableRenderContext context, Camera cam)
        {
            if (_rig == null && Time.unscaledTime >= _nextRigLookup)
            {
                _nextRigLookup = Time.unscaledTime + 1f;
                _rig = FindFirstObjectByType<DiyVr.Stereo.StereoRig>();
            }
            Shader.SetGlobalFloat(EyeId, EyeIndexFor(cam, _rig != null ? _rig.LeftEye : null, _rig != null ? _rig.RightEye : null));
        }

        /// <summary>1 for the right eye camera, 0 for everything else (left eye, or no rig).</summary>
        public static float EyeIndexFor(Camera cam, Camera left, Camera right)
        {
            return cam != null && cam == right && cam != left ? 1f : 0f;
        }

        public void SetVisible(bool visible)
        {
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
        }

        /// <summary>Puts the screen straight ahead of the head, level with the horizon, and keeps it there (it does not follow later head moves).</summary>
        public void PlaceInFront(Transform head)
        {
            if (head == null) return;
            Vector3 forward = head.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward; // looking straight up or down
            forward.Normalize();
            transform.SetPositionAndRotation(head.position, Quaternion.LookRotation(forward, Vector3.up));
        }

        /// <summary>Rebuilds the shape when size, distance or curve changed, and updates the per-eye rectangles.</summary>
        public void Apply(ScreenSettings s, float videoAspect, int frameWidth, int frameHeight, Texture texture)
        {
            float aspect = StereoLayout.DisplayAspect(s.Stereo, frameWidth, frameHeight);
            if (frameWidth <= 0 || frameHeight <= 0) aspect = videoAspect;
            else if (Mathf.Abs(videoAspect - frameWidth / (float)frameHeight) > 0.01f && s.Stereo == StereoMode.Mono2D)
                aspect = videoAspect; // non-square pixels in a flat video
            float height = ScreenGeometry.Height(s.Width, aspect);
            if (!Mathf.Approximately(_bw, s.Width) || !Mathf.Approximately(_bh, height)
                || !Mathf.Approximately(_bd, s.Distance) || !Mathf.Approximately(_bc, s.Curvature))
            {
                Vector3[] v; Vector2[] uv; int[] t;
                ScreenGeometry.Build(s.Width, height, s.Distance, s.Curvature, out v, out uv, out t);
                _mesh.Clear();
                _mesh.vertices = v;
                _mesh.uv = uv;
                _mesh.triangles = t;
                _mesh.RecalculateBounds();
                _bw = s.Width; _bh = height; _bd = s.Distance; _bc = s.Curvature;
                PlaceSubtitle(height, s);
            }
            else if (!Mathf.Approximately(_subScale, s.SubtitleScale)) PlaceSubtitle(height, s);

            Vector2 inset = Vector2.zero;
            if (texture != null && StereoLayout.IsStereo(s.Stereo)) inset = new Vector2(0.5f / texture.width, 0.5f / texture.height);
            Rect l = StereoLayout.EyeRect(s.Stereo, false, s.SwapEyes, inset);
            Rect r = StereoLayout.EyeRect(s.Stereo, true, s.SwapEyes, inset);
            _material.SetVector(UvLeftId, new Vector4(l.x, l.y, l.width, l.height));
            _material.SetVector(UvRightId, new Vector4(r.x, r.y, r.width, r.height));
            _material.SetTexture(MainTexId, texture);
        }

        private void PlaceSubtitle(float screenHeight, ScreenSettings s)
        {
            _subtitleRoot.localPosition = ScreenGeometry.SubtitlePosition(screenHeight, s.Distance);
            _subDistance = s.Distance;
            _subScale = s.SubtitleScale;
            ApplySubtitleScale();
        }

        private void ApplySubtitleScale()
        {
            float line = ScreenGeometry.SubtitleLineHeight(_subDistance, _subScale);
            _subtitleRoot.localScale = Vector3.one * (line / _naturalLine);
            RefreshBacking();
        }

        // The size of a TextMesh line is only a rule of thumb, so measure it once with a reference text.
        private void CalibrateOnce()
        {
            if (_calibrated || _subtitleRenderer == null) return;
            string keep = _subtitle.text;
            _subtitle.text = "Hxg";
            float s = _subtitleRoot.lossyScale.y;
            float h = _subtitleRenderer.bounds.size.y;
            _subtitle.text = keep;
            if (h > 1e-5f && s > 1e-5f)
            {
                _naturalLine = h / s;
                _calibrated = true;
                ApplySubtitleScale();
            }
        }

        public void SetSubtitle(string text)
        {
            text = text ?? string.Empty;
            if (text == _shownSubtitle) return;
            _shownSubtitle = text;
            string wrapped = SubtitleLayout.Wrap(text, SubtitleLayout.MaxCharsPerLine);
            _subtitle.text = wrapped;
            _subtitleRoot.gameObject.SetActive(wrapped.Length > 0);
            if (wrapped.Length > 0 && Application.isPlaying) CalibrateOnce();
            RefreshBacking();
        }

        private void RefreshBacking()
        {
            string t = _subtitle.text;
            int lines = SubtitleLayout.LineCount(t);
            if (lines == 0) return;
            int longest = 0, run = 0;
            foreach (char c in t) { if (c == '\n') run = 0; else run++; if (run > longest) longest = run; }
            float natural = _naturalLine; // one line, local units
            float w = Mathf.Max(0.3f, longest * natural * 0.55f) + natural * 0.6f;
            float h = lines * natural * 1.1f + natural * 0.3f;
            _subtitleBack.localScale = new Vector3(w, h, 1f);
            _subtitleBack.localPosition = new Vector3(0f, h * 0.5f - natural * 0.15f, 0f);
        }

        private static void DestroyObject(Object o)
        {
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        private void OnDestroy()
        {
            if (_mesh != null) DestroyObject(_mesh);
            if (_material != null) DestroyObject(_material);
            if (_backMaterial != null) DestroyObject(_backMaterial);
        }
    }
}
