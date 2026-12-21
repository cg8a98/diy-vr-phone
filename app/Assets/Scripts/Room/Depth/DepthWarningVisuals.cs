using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiyVr.Room
{
    /// <summary>
    /// The warning marker: a soft amber glow in the hazard's direction with the distance under it, or an arrow at the
    /// edge of the view when the hazard is outside it. Plain world objects on the default layer (both eye cameras
    /// draw them), re-placed in front of the head every frame. Unlit "Sprites/Default" material, textures generated
    /// in code. Fades in and out; never allocates after Build.
    /// </summary>
    public sealed class DepthWarningVisuals
    {
        public const string ObjectName = "Depth Warning";
        public const float FadeSeconds = 0.3f;
        private static readonly Color Amber = new Color(1f, 0.62f, 0.1f, 1f);

        private readonly string[] _labels = new string[21];
        private GameObject _root;
        private GameObject _glow, _arrow, _labelObject;
        private Material _glowMat, _arrowMat;
                private TextMesh _label;
        private Mesh _quad;
        private Texture2D _glowTex, _arrowTex;
        private int _labelShown = -1;
        private float _alpha;

        public bool Built { get { return _root != null; } }
        /// <summary>0 (hidden) to 1 (fully shown).</summary>
        public float Alpha { get { return _alpha; } }
        public bool GlowShown { get { return _glow != null && _glow.activeSelf; } }
        public bool ArrowShown { get { return _arrow != null && _arrow.activeSelf; } }
        public GameObject Root { get { return _root; } }

        public bool Build()
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) return false;
            for (int i = 0; i < _labels.Length; i++)
                _labels[i] = (i / 10f).ToString("0.0", CultureInfo.InvariantCulture) + " m";

            _root = new GameObject(ObjectName);
            _quad = MakeQuad();
            _glowTex = MakeGlowTexture();
            _arrowTex = MakeArrowTexture();
            _glowMat = MakeMaterial(shader, _glowTex, "DepthWarningGlow", (int)RenderQueue.Transparent - 1);
            _arrowMat = MakeMaterial(shader, _arrowTex, "DepthWarningArrow", (int)RenderQueue.Transparent - 1);
            _glow = MakeQuadObject("Glow", _glowMat);
            _arrow = MakeQuadObject("Arrow", _arrowMat);

            _labelObject = new GameObject("Distance");
            _labelObject.transform.SetParent(_root.transform, false);
            _label = _labelObject.AddComponent<TextMesh>();
            // TextMesh requires a MeshRenderer and adds one itself; AddComponent<MeshRenderer>() would return null.
            MeshRenderer labelRenderer = _labelObject.GetComponent<MeshRenderer>();
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _label.font = font;
            _label.fontSize = 64;
            _label.characterSize = 0.006f;
            _label.anchor = TextAnchor.MiddleCenter;
            _label.alignment = TextAlignment.Center;
            _label.text = _labels[10];
            labelRenderer.sharedMaterial = font.material;
            labelRenderer.shadowCastingMode = ShadowCastingMode.Off;
            labelRenderer.receiveShadows = false;
            SetShown(false, false, false);
            return true;
        }

        /// <summary>
        /// Call every frame (after the head pose is applied). <paramref name="headWorldDirection"/> is the hazard's world
        /// direction and is only read while <paramref name="active"/>.
        /// </summary>
        public void Update(bool active, Vector3 headWorldDirection, float distance, Transform head, float dt, float time)
        {
            if (_root == null) return;
            _alpha = Mathf.MoveTowards(_alpha, active ? 1f : 0f, dt / FadeSeconds);
            if (_alpha <= 0.001f || head == null) { SetShown(false, false, false); return; }

            // Between samples the direction is fixed in the world; once cleared it fades where it was.
            Vector3 local = Quaternion.Inverse(head.rotation) * headWorldDirection;
            bool inView = DepthWarningLayout.InView(local);
            float pulse = 0.85f + 0.15f * Mathf.Sin(time * 5f);
            float a = _alpha * pulse;

            if (inView)
            {
                float d = DepthWarningLayout.GlowDistance(distance);
                float size = d * DepthWarningLayout.GlowWidthPerMetre;
                Transform t = _glow.transform;
                t.SetPositionAndRotation(head.position + headWorldDirection * d, head.rotation);
                t.localScale = new Vector3(size, size, 1f);
                _glowMat.color = new Color(Amber.r, Amber.g, Amber.b, 0.85f * a);
                PlaceLabel(head, t.position + head.up * (-size * 0.62f), head.rotation, d, distance);
                SetShown(true, false, true);
            }
            else
            {
                float rot;
                Vector3 offset = DepthWarningLayout.ArrowPosition(local, out rot);
                Transform t = _arrow.transform;
                t.SetPositionAndRotation(head.TransformPoint(offset), head.rotation * Quaternion.Euler(0f, 0f, rot));
                float size = 0.09f;
                t.localScale = new Vector3(size, size, 1f);
                _arrowMat.color = new Color(Amber.r, Amber.g, Amber.b, 0.95f * a);
                Vector3 inward = new Vector3(-offset.x, -offset.y, 0f).normalized;
                PlaceLabel(head, head.TransformPoint(offset + inward * 0.08f), head.rotation, DepthWarningLayout.ArrowDepth, distance);
                SetShown(false, true, true);
            }
            _label.color = new Color(1f, 0.85f, 0.45f, a);
        }

        private void PlaceLabel(Transform head, Vector3 position, Quaternion rotation, float viewDistance, float hazardDistance)
        {
            int idx = DepthWarningLayout.LabelIndex(hazardDistance);
            if (idx != _labelShown) { _labelShown = idx; _label.text = _labels[idx]; }
            Transform t = _labelObject.transform;
            t.SetPositionAndRotation(position, rotation);
            float s = Mathf.Max(0.3f, viewDistance);
            t.localScale = new Vector3(s, s, s);
        }

        private void SetShown(bool glow, bool arrow, bool label)
        {
            if (_glow != null && _glow.activeSelf != glow) _glow.SetActive(glow);
            if (_arrow != null && _arrow.activeSelf != arrow) _arrow.SetActive(arrow);
            if (_labelObject != null && _labelObject.activeSelf != label) _labelObject.SetActive(label);
        }

        public void Destroy()
        {
            Kill(_root); Kill(_quad); Kill(_glowMat); Kill(_arrowMat); Kill(_glowTex); Kill(_arrowTex);
            _root = null; _glow = _arrow = _labelObject = null;
        }

        private GameObject MakeQuadObject(string name, Material mat)
        {
            var go = new GameObject(name) { layer = 0 };
            go.transform.SetParent(_root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = _quad;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        private static Material MakeMaterial(Shader shader, Texture2D tex, string name, int queue)
        {
            var m = new Material(shader) { name = name, mainTexture = tex };
            m.renderQueue = queue;
            return m;
        }

        private static Mesh MakeQuad()
        {
            var m = new Mesh { name = "DepthWarningQuad" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 }; // faces -z, towards a viewer looking along +z
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Soft round glow, white, alpha fading out to the edge.</summary>
        public static Texture2D MakeGlowTexture()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "DepthGlow", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * (3f - 2f * a);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        /// <summary>A soft-edged arrow pointing up (+y), white.</summary>
        public static Texture2D MakeArrowTexture()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "DepthArrow", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f; // -1..1
                    float v = (y + 0.5f) / n;           // 0 bottom .. 1 top
                    // Triangle head on the upper 55 %, short stem below.
                    float half = v > 0.45f ? (1f - v) / 0.55f * 0.9f : 0.22f;
                    bool inside = v > 0.1f && v < 0.97f && Mathf.Abs(u) < half;
                    float edge = inside ? Mathf.Clamp01((half - Mathf.Abs(u)) * 12f) : 0f;
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(edge * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        private static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }
    }
}
